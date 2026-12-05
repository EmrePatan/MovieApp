using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Contracts.Movies;
using MovieApp.Contracts.TvShows;
using MovieApp.Contracts.Watchlists;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Users;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.FavoritesWatchlists;

[Collection("FavoritesWatchlistsApi")]
public sealed class SharedWatchlistsApiTests(FavoritesWatchlistsApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private sealed record TestUser(Guid Id, string Token);

    [Fact]
    public async Task SingleUserListKeepsItsResponseShapeAndValues()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("solo");
        var movieId = await SeedMovieAsync();
        var watchlistId = await CreateWatchlistAsync(owner, "Solo");
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", owner)).StatusCode);

        await using (var context = CreateContext())
        {
            var stored = await context.WatchlistItems.SingleAsync(row => row.WatchlistId == watchlistId);
            Assert.Equal(owner.Id, stored.AddedByUserId);
            Assert.Equal(0, await context.SocialNotifications.CountAsync());
        }

        using var lists = await GetJsonAsync("/api/watchlists", owner);
        var list = Assert.Single(lists.RootElement.EnumerateArray());
        AssertHasOldSummaryFields(list);
        Assert.Equal("owner", list.GetProperty("role").GetString());
        Assert.Equal(0, list.GetProperty("memberCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, list.GetProperty("owner").ValueKind);

        using var detail = await GetJsonAsync($"/api/watchlists/{watchlistId}", owner);
        var movie = Assert.Single(detail.RootElement.GetProperty("movies").EnumerateArray());
        Assert.Equal(movieId, movie.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, movie.GetProperty("addedBy").ValueKind);

        using var items = await GetJsonAsync($"/api/watchlists/{watchlistId}/items", owner);
        var item = Assert.Single(items.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("addedBy").ValueKind);

        // includeShared on a user with no shared lists returns the same lists.
        using var withShared = await GetJsonAsync("/api/watchlists?includeShared=true", owner);
        Assert.Single(withShared.RootElement.EnumerateArray());

        // The owner still manages the list exactly as before.
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync($"/api/watchlists/{watchlistId}", owner, new UpdateWatchlistRequest("Solo 2"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", owner)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}", owner)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", owner)).StatusCode);
    }

    [Fact]
    public async Task InviteAcceptAddLeaveFollowsThePermissionTable()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("owner");
        var member = await RegisterAsync("member");
        var outsider = await RegisterAsync("outsider");
        var movieId = await SeedMovieAsync();
        var tvShowId = await SeedTvShowAsync();
        var watchlistId = await CreateWatchlistAsync(owner, "Couple");
        await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", owner);

        await FollowAsync(member, owner);
        Assert.Equal(HttpStatusCode.NoContent, (await InviteAsync(owner, watchlistId, member.Id)).StatusCode);

        // Pending invitee: sees the invitation, not the list.
        using (var invitations = await GetJsonAsync("/api/watchlists/invitations", member))
        {
            var invitation = Assert.Single(invitations.RootElement.EnumerateArray());
            Assert.Equal(watchlistId, invitation.GetProperty("watchlistId").GetGuid());
            Assert.Equal(1, invitation.GetProperty("itemCount").GetInt32());
            Assert.Equal(owner.Id, invitation.GetProperty("owner").GetProperty("userId").GetGuid());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/watchlists/{watchlistId}/tvshows/{tvShowId}", member)).StatusCode);
        Assert.Equal(1, await CountNotificationsAsync(member.Id, "WatchlistInvite"));

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/accept", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/accept", member)).StatusCode);
        Assert.Equal(1, await CountNotificationsAsync(owner.Id, "WatchlistInviteAccepted"));

        // Default list endpoint is unchanged for the member; includeShared adds the shared list.
        using (var ownLists = await GetJsonAsync("/api/watchlists", member))
        {
            Assert.Empty(ownLists.RootElement.EnumerateArray());
        }

        using (var allLists = await GetJsonAsync("/api/watchlists?includeShared=true", member))
        {
            var shared = Assert.Single(allLists.RootElement.EnumerateArray());
            Assert.Equal("member", shared.GetProperty("role").GetString());
            Assert.Equal(1, shared.GetProperty("memberCount").GetInt32());
            Assert.Equal(owner.Id, shared.GetProperty("owner").GetProperty("userId").GetGuid());
        }

        // Member can read and add; the owner sees who added what.
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/tvshows/{tvShowId}", member)).StatusCode);
        using (var detail = await GetJsonAsync($"/api/watchlists/{watchlistId}", owner))
        {
            Assert.Equal("owner", detail.RootElement.GetProperty("role").GetString());
            var show = Assert.Single(detail.RootElement.GetProperty("tvShows").EnumerateArray());
            Assert.Equal(member.Id, show.GetProperty("addedBy").GetProperty("userId").GetGuid());
            var film = Assert.Single(detail.RootElement.GetProperty("movies").EnumerateArray());
            Assert.Equal(owner.Id, film.GetProperty("addedBy").GetProperty("userId").GetGuid());
        }

        using (var membership = await GetJsonAsync($"/api/watchlists/membership?mediaType=tv&contentId={tvShowId}", member))
        {
            Assert.False(membership.RootElement.GetProperty("isInWatchlist").GetBoolean());
        }

        using (var membership = await GetJsonAsync($"/api/watchlists/membership?mediaType=tv&contentId={tvShowId}&includeShared=true", member))
        {
            Assert.True(membership.RootElement.GetProperty("isInWatchlist").GetBoolean());
        }

        // Owner-only actions: 403 for the member, 404 for an outsider.
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync($"/api/watchlists/{watchlistId}", member, new UpdateWatchlistRequest("Mine now"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync($"/api/watchlists/{watchlistId}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync($"/api/watchlists/{watchlistId}/share", member)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await InviteAsync(member, watchlistId, outsider.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync($"/api/watchlists/{watchlistId}/members/{owner.Id}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}/members", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchAsync($"/api/watchlists/{watchlistId}", outsider, new UpdateWatchlistRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", outsider)).StatusCode);

        // Members may remove any item, including the owner's.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", member)).StatusCode);

        // Leaving makes the list invisible again; leaving twice is a no-op.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}/members/{member.Id}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}/members/{member.Id}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", member)).StatusCode);

        // The owner cannot leave their own list; the list and the member's item remain.
        Assert.Equal(HttpStatusCode.BadRequest, (await DeleteAsync($"/api/watchlists/{watchlistId}/members/{owner.Id}", owner)).StatusCode);
        using (var afterLeave = await GetJsonAsync($"/api/watchlists/{watchlistId}", owner))
        {
            Assert.Single(afterLeave.RootElement.GetProperty("tvShows").EnumerateArray());
            Assert.Equal(0, afterLeave.RootElement.GetProperty("memberCount").GetInt32());
        }
    }

    [Fact]
    public async Task ItemAddedNotifiesOthersOncePerQuietWindow()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("notify-owner");
        var member = await RegisterAsync("notify-member");
        var movieId = await SeedMovieAsync();
        var tvShowId = await SeedTvShowAsync();
        var watchlistId = await CreateSharedListAsync(owner, member);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/tvshows/{tvShowId}", member)).StatusCode);
        Assert.Equal(1, await CountNotificationsAsync(owner.Id, "WatchlistItemAdded"));
        Assert.Equal(0, await CountNotificationsAsync(member.Id, "WatchlistItemAdded"));

        // A duplicate add creates nothing.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", member)).StatusCode);
        Assert.Equal(1, await CountNotificationsAsync(owner.Id, "WatchlistItemAdded"));

        // Owner adding to a shared list tells the member.
        await DeleteAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", owner);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", owner)).StatusCode);
        Assert.Equal(1, await CountNotificationsAsync(member.Id, "WatchlistItemAdded"));

        // Once read, the next add notifies again.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Patch, "/api/social/notifications/read-all", owner)).StatusCode);
        await DeleteAsync($"/api/watchlists/{watchlistId}/tvshows/{tvShowId}", member);
        await PostAsync($"/api/watchlists/{watchlistId}/tvshows/{tvShowId}", member);
        Assert.Equal(2, await CountNotificationsAsync(owner.Id, "WatchlistItemAdded"));

        using var feed = await GetJsonAsync("/api/social/notifications?page=1&pageSize=20", owner);
        var added = feed.RootElement.GetProperty("items").EnumerateArray()
            .First(item => item.GetProperty("notificationType").GetString() == "WatchlistItemAdded");
        Assert.Equal(watchlistId, added.GetProperty("watchlistId").GetGuid());
        Assert.Equal("Shared", added.GetProperty("watchlistName").GetString());
    }

    [Fact]
    public async Task InviteRequiresAFollowerAndIsIdempotent()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("rules-owner");
        var stranger = await RegisterAsync("rules-stranger");
        var watchlistId = await CreateWatchlistAsync(owner, "Rules");

        Assert.Equal(HttpStatusCode.Conflict, (await InviteAsync(owner, watchlistId, stranger.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await InviteAsync(owner, watchlistId, owner.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InviteAsync(owner, watchlistId, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InviteAsync(owner, Guid.NewGuid(), stranger.Id)).StatusCode);

        await FollowAsync(stranger, owner);
        Assert.Equal(HttpStatusCode.NoContent, (await InviteAsync(owner, watchlistId, stranger.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await InviteAsync(owner, watchlistId, stranger.Id)).StatusCode);

        await using (var context = CreateContext())
        {
            Assert.Equal(1, await context.WatchlistMembers.CountAsync(row => row.WatchlistId == watchlistId));
        }

        Assert.Equal(1, await CountNotificationsAsync(stranger.Id, "WatchlistInvite"));

        // Declining removes the invite and its notification; declining again is a no-op.
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/decline", stranger)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/decline", stranger)).StatusCode);
        Assert.Equal(0, await CountNotificationsAsync(stranger.Id, "WatchlistInvite"));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/accept", stranger)).StatusCode);

        // Owner cancelling a pending invite works the same way.
        await InviteAsync(owner, watchlistId, stranger.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}/members/{stranger.Id}", owner)).StatusCode);
        using var invitations = await GetJsonAsync("/api/watchlists/invitations", stranger);
        Assert.Empty(invitations.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task PeopleCapHoldsUnderConcurrentInvites()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("cap-owner");
        var watchlistId = await CreateWatchlistAsync(owner, "Cap");

        // Owner + 8 invites = 9 people: one seat left for two racing invites.
        var followers = new List<TestUser>();
        for (var index = 0; index < WatchlistMember.MaxPeoplePerList; index++)
        {
            var follower = await RegisterAsync($"cap-{index}");
            await FollowAsync(follower, owner);
            followers.Add(follower);
        }

        foreach (var follower in followers.Take(WatchlistMember.MaxPeoplePerList - 2))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await InviteAsync(owner, watchlistId, follower.Id)).StatusCode);
        }

        var racing = followers.Skip(WatchlistMember.MaxPeoplePerList - 2).ToArray();
        var responses = await Task.WhenAll(racing.Select(follower => InviteAsync(owner, watchlistId, follower.Id)));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));

        await using var context = CreateContext();
        Assert.Equal(
            WatchlistMember.MaxPeoplePerList - 1,
            await context.WatchlistMembers.CountAsync(row => row.WatchlistId == watchlistId));
    }

    [Fact]
    public async Task BlockingTheOwnerEndsMembershipEitherWay()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("block-owner");
        var member = await RegisterAsync("block-member");
        var pending = await RegisterAsync("block-pending");
        var watchlistId = await CreateSharedListAsync(owner, member);
        await FollowAsync(pending, owner);
        await InviteAsync(owner, watchlistId, pending.Id);

        // Member blocks owner: membership gone, list invisible.
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/social/blocks/{owner.Id}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", member)).StatusCode);

        // Owner blocks a pending invitee: the invite disappears.
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/social/blocks/{pending.Id}", owner)).StatusCode);
        using (var invitations = await GetJsonAsync("/api/watchlists/invitations", pending))
        {
            Assert.Empty(invitations.RootElement.EnumerateArray());
        }

        await using (var context = CreateContext())
        {
            Assert.Equal(0, await context.WatchlistMembers.CountAsync(row => row.WatchlistId == watchlistId));
        }

        // Unblocking does not restore the invite; a still-blocked pair cannot be re-invited.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/social/blocks/{pending.Id}", owner)).StatusCode);
        using (var invitations = await GetJsonAsync("/api/watchlists/invitations", pending))
        {
            Assert.Empty(invitations.RootElement.EnumerateArray());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"/api/watchlists/{watchlistId}", member)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InviteAsync(owner, watchlistId, member.Id)).StatusCode);
    }

    [Fact]
    public async Task BlockBetweenMembersMasksNamesAndStopsNewInvites()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("mask-owner");
        var first = await RegisterAsync("mask-first");
        var second = await RegisterAsync("mask-second");
        var latecomer = await RegisterAsync("mask-late");
        var movieId = await SeedMovieAsync();
        var watchlistId = await CreateSharedListAsync(owner, first);
        await FollowAsync(second, owner);
        await InviteAsync(owner, watchlistId, second.Id);
        await PostAsync($"/api/watchlists/invitations/{watchlistId}/accept", second);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", first)).StatusCode);

        // Second blocks first: both stay, but neither sees the other's name.
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/social/blocks/{first.Id}", second)).StatusCode);
        using (var detail = await GetJsonAsync($"/api/watchlists/{watchlistId}", second))
        {
            var addedBy = Assert.Single(detail.RootElement.GetProperty("movies").EnumerateArray()).GetProperty("addedBy");
            Assert.True(addedBy.GetProperty("isHidden").GetBoolean());
            Assert.Equal(JsonValueKind.Null, addedBy.GetProperty("userId").ValueKind);
        }

        using (var members = await GetJsonAsync($"/api/watchlists/{watchlistId}/members", first))
        {
            var rows = members.RootElement.GetProperty("members").EnumerateArray().ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, row => row.GetProperty("isHidden").GetBoolean());
            Assert.DoesNotContain(rows, row => row.GetProperty("userId").ValueKind != JsonValueKind.Null
                && row.GetProperty("userId").GetGuid() == second.Id);
        }

        // The owner still sees everyone by name.
        using (var ownerView = await GetJsonAsync($"/api/watchlists/{watchlistId}", owner))
        {
            var addedBy = Assert.Single(ownerView.RootElement.GetProperty("movies").EnumerateArray()).GetProperty("addedBy");
            Assert.Equal(first.Id, addedBy.GetProperty("userId").GetGuid());
        }

        // Nobody new joins when they have a block with a current member.
        await FollowAsync(latecomer, owner);
        await PostAsync($"/api/social/blocks/{latecomer.Id}", first);
        Assert.Equal(HttpStatusCode.NotFound, (await InviteAsync(owner, watchlistId, latecomer.Id)).StatusCode);

        // The blocked pair also get no item-added notifications from each other. The one notification
        // second already has predates the block. Reading everything lifts the quiet window, so the owner
        // getting a second notification proves a new one was sent, and second still has only the old one.
        Assert.Equal(1, await CountNotificationsAsync(second.Id, "WatchlistItemAdded", fromUserId: first.Id));
        await SendAsync(HttpMethod.Patch, "/api/social/notifications/read-all", owner);
        await SendAsync(HttpMethod.Patch, "/api/social/notifications/read-all", second);
        await DeleteAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", first);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync($"/api/watchlists/{watchlistId}/movies/{movieId}", first)).StatusCode);
        Assert.Equal(2, await CountNotificationsAsync(owner.Id, "WatchlistItemAdded", fromUserId: first.Id));
        Assert.Equal(1, await CountNotificationsAsync(second.Id, "WatchlistItemAdded", fromUserId: first.Id));
    }

    [Fact]
    public async Task DeletingASharedListRemovesMembersAndTheirNotifications()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync("delete-owner");
        var member = await RegisterAsync("delete-member");
        var watchlistId = await CreateSharedListAsync(owner, member);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync($"/api/watchlists/{watchlistId}", owner)).StatusCode);

        await using var context = CreateContext();
        Assert.Equal(0, await context.WatchlistMembers.CountAsync(row => row.WatchlistId == watchlistId));
        Assert.Equal(0, await context.SocialNotifications.CountAsync(row => row.WatchlistId == watchlistId));
        using var lists = await GetJsonAsync("/api/watchlists?includeShared=true", member);
        Assert.Empty(lists.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task OwnerOnlyAndConflictErrorsAreProblemDetailsWithCodes()
    {
        // These are mapped inside MVC (MapExpectedApiExceptionsFilter, registered globally) so the request log shows the real 4xx;
        // the body must stay what the global handler used to write.
        await fixture.ResetAsync();
        var owner = await RegisterAsync("problem-owner");
        var member = await RegisterAsync("problem-member");
        var stranger = await RegisterAsync("problem-stranger");
        var watchlistId = await CreateSharedListAsync(owner, member);

        var responses = new (HttpResponseMessage Response, HttpStatusCode Status, string Code)[]
        {
            (await DeleteAsync($"/api/watchlists/{watchlistId}", member), HttpStatusCode.Forbidden, "FORBIDDEN"),
            (await InviteAsync(member, watchlistId, stranger.Id), HttpStatusCode.Forbidden, "FORBIDDEN"),
            (await PostAsync($"/api/watchlists/{watchlistId}/share", member), HttpStatusCode.Forbidden, "FORBIDDEN"),
            (await InviteAsync(owner, watchlistId, stranger.Id), HttpStatusCode.Conflict, "WatchlistInviteRequiresFollower"),
            (await GetAsync($"/api/watchlists/{watchlistId}/members", stranger), HttpStatusCode.NotFound, "NOT_FOUND"),
        };

        foreach (var (response, status, code) in responses)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
            Assert.Equal(code, body.RootElement.GetProperty("code").GetString(), ignoreCase: true);
        }
    }

    private static void AssertHasOldSummaryFields(JsonElement list)
    {
        foreach (var name in new[] { "id", "name", "createdAt", "updatedAt", "itemCount", "coverPosterPaths", "description" })
        {
            Assert.True(list.TryGetProperty(name, out _), $"missing {name}");
        }
    }

    private async Task<Guid> CreateSharedListAsync(TestUser owner, TestUser member)
    {
        var watchlistId = await CreateWatchlistAsync(owner, "Shared");
        await FollowAsync(member, owner);
        Assert.Equal(HttpStatusCode.NoContent, (await InviteAsync(owner, watchlistId, member.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync($"/api/watchlists/invitations/{watchlistId}/accept", member)).StatusCode);
        return watchlistId;
    }

    private async Task<Guid> CreateWatchlistAsync(TestUser owner, string name)
    {
        var response = await PostAsync("/api/watchlists", owner, new CreateWatchlistRequest(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<WatchlistSummaryResponse>();
        return summary!.Id;
    }

    private async Task FollowAsync(TestUser follower, TestUser followed)
    {
        var response = await PostAsync($"/api/social/follows/{followed.Id}", follower);
        Assert.True(response.IsSuccessStatusCode, $"follow failed: {response.StatusCode}");
    }

    private Task<HttpResponseMessage> InviteAsync(TestUser owner, Guid watchlistId, Guid userId) =>
        PostAsync($"/api/watchlists/{watchlistId}/members", owner, new InviteWatchlistMemberRequest(userId));

    private static async Task<int> CountNotificationsAsync(Guid recipientId, string type, Guid? fromUserId = null)
    {
        await using var context = CreateContext();
        return await context.SocialNotifications.CountAsync(row => row.RecipientId == recipientId
            && row.NotificationType == type
            && (fromUserId == null || row.ActorId == fromUserId));
    }

    private async Task<TestUser> RegisterAsync(string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            email,
            prefix);
        await using var context = CreateContext();
        var normalized = UserEmailNormalizer.Normalize(email);
        var id = await context.Users.Where(user => user.NormalizedEmail == normalized).Select(user => user.Id).SingleAsync();
        return new TestUser(id, token);
    }

    private async Task<Guid> SeedMovieAsync()
    {
        var payload = await _client.GetFromJsonAsync<MovieSearchResponse>("/api/movies/search?q=Interstellar");
        return payload!.Items[0].Id;
    }

    private async Task<Guid> SeedTvShowAsync()
    {
        var payload = await _client.GetFromJsonAsync<TvShowSearchResponse>("/api/tvshows/search?q=breaking");
        return payload!.Items[0].Id;
    }

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(FavoritesWatchlistsIntegrationDatabase.GetConnectionString())
            .Options);

    private async Task<JsonDocument> GetJsonAsync(string url, TestUser user)
    {
        var response = await GetAsync(url, user);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> GetAsync(string url, TestUser user) => SendAsync(HttpMethod.Get, url, user);

    private Task<HttpResponseMessage> PostAsync(string url, TestUser user, object? body = null) =>
        SendAsync(HttpMethod.Post, url, user, body);

    private Task<HttpResponseMessage> PatchAsync(string url, TestUser user, object body) =>
        SendAsync(HttpMethod.Patch, url, user, body);

    private Task<HttpResponseMessage> DeleteAsync(string url, TestUser user) => SendAsync(HttpMethod.Delete, url, user);

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, TestUser user, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }
}
