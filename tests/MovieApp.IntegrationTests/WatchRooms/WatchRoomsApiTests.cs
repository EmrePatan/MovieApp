using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchRooms;

public sealed partial class WatchRoomsApiTests(WatchRoomsApiFixture fixture) : IClassFixture<WatchRoomsApiFixture>
{
    private const string KeyHeader = "X-Watch-Participant";
    private static readonly int[] Netflix = [8];
    private static readonly int[] Prime = [119];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task HostAndTwoGuestsFindAMatchWithoutSeeingEachOthersVotes()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        var ada = Guest();
        var can = Guest();

        var stranger = await GetRoomAsync(room.Token, null);
        Assert.False(stranger.IsMember);
        Assert.Empty(stranger.Participants);

        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, ada, "Ada", Prime));
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, can, "Can"));
        var started = await ReadAsync<WatchRoomView>(
            await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null));

        Assert.Equal("Voting", started.Status);
        Assert.Equal(6, started.Candidates.Count);
        Assert.Equal([[8], [119], []], fixture.Factory.Deck.LastMembers.Select(m => m.ProviderIds.ToArray()));

        // Film 0: everyone. Film 1: two of three. Everything else: nobody.
        for (var position = 0; position < 6; position++)
        {
            await VoteAsync(room.Token, room.HostKey, position, position <= 1);
            await VoteAsync(room.Token, ada, position, position <= 1);
        }

        var halfway = await GetRoomAsync(room.Token, ada);
        Assert.Empty(halfway.Matches);
        Assert.Empty(halfway.NearMatches);

        // Everyone has now liked film 0, but one deck is unfinished: no match is sent yet.
        await VoteAsync(room.Token, can, 0, true);
        Assert.Empty((await GetRoomAsync(room.Token, ada)).Matches);
        Assert.Empty((await GetRoomAsync(room.Token, can)).Matches);

        for (var position = 1; position < 6; position++)
        {
            await VoteAsync(room.Token, can, position, false);
        }

        var response = await SendAsync(HttpMethod.Get, $"/api/public/watch-rooms/{room.Token}", ada);
        var body = await response.Content.ReadAsStringAsync();
        var done = JsonSerializer.Deserialize<WatchRoomView>(body, Json)!;

        Assert.Equal("Completed", done.Status);
        Assert.Equal([0], done.Matches);
        Assert.Empty(done.NearMatches);
        Assert.All(done.Participants, p => Assert.Null(p.Id));
        Assert.Null(done.HostRoomId);
        Assert.Equal(6, done.MyVotes.Count);
        Assert.DoesNotContain("providerIds", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@example.com", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WithoutAMatchTheClosestFilmsAreListedWithoutNames()
    {
        await fixture.ResetAsync();
        var (room, guests) = await StartedRoomAsync(2);

        for (var position = 0; position < 6; position++)
        {
            await VoteAsync(room.Token, room.HostKey, position, position == 2);
            await VoteAsync(room.Token, guests[0], position, position == 2);
            await VoteAsync(room.Token, guests[1], position, false);
        }

        var done = await GetRoomAsync(room.Token, guests[1]);

        Assert.Empty(done.Matches);
        var near = Assert.Single(done.NearMatches);
        Assert.Equal((2, 2), (near.Position, near.Likes));
    }

    [Fact]
    public async Task OnlyThreeOfSixSimultaneousGuestsGetASeat()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(i => JoinAsync(room.Token, Guest(), $"Guest {i}")));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(
            [0, 1, 2, 3],
            await context.WatchRoomParticipants.Select(p => p.Slot).OrderBy(s => s).ToListAsync());
    }

    [Fact]
    public async Task RepeatingAJoinDoesNotTakeASecondSeat()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        var key = Guest();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => JoinAsync(room.Token, key, "Ada")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(2, (await GetRoomAsync(room.Token, key)).ParticipantCount);
    }

    [Fact]
    public async Task SimultaneousStartsDealOneDeck()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, Guest(), "Ada"));

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 3).Select(_ => room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(6, await context.WatchRoomCandidates.CountAsync());
    }

    [Fact]
    public async Task SomeoneJoiningWhileTheDeckIsBuiltCancelsThatStart()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, Guest(), "Ada"));
        fixture.Factory.Deck.WhileBuilding = async () =>
            Assert.Equal(HttpStatusCode.OK, (await JoinAsync(room.Token, Guest(), "Late", Prime)).StatusCode);

        var first = await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null);

        Assert.Equal(HttpStatusCode.Conflict, first.StatusCode);
        Assert.Contains("watch_room_changed", await first.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var lobby = await GetRoomAsync(room.Token, room.HostKey);
        Assert.Equal("Lobby", lobby.Status);
        Assert.Empty(lobby.Candidates);

        fixture.Factory.Deck.WhileBuilding = null;
        var retry = await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(3, fixture.Factory.Deck.LastMembers.Count);
    }

    [Fact]
    public async Task ProviderFailureLeavesTheRoomInTheLobbyWithNoHalfDeck()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, Guest(), "Ada"));
        fixture.Factory.Deck.WhileBuilding = () =>
            throw new MovieApp.Application.Exceptions.SearchProviderUnavailableException();

        var response = await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Lobby", (await GetRoomAsync(room.Token, room.HostKey)).Status);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await context.WatchRoomCandidates.CountAsync());
    }

    [Fact]
    public async Task RealDeckBuilderRefusesAnAlmostEmptyCatalog()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, Guest(), "Ada"));
        fixture.Factory.Deck.UseRealBuilder = true;

        var response = await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(
            "watch_room_too_few_candidates", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FirstVoteStandsAndSimultaneousLastVotesCompleteTheRoom()
    {
        await fixture.ResetAsync();
        var (room, guests) = await StartedRoomAsync(1);

        var repeated = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(i =>
                SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/votes", guests[0],
                    new { position = 0, liked = i % 2 == 0 })));
        Assert.All(repeated, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var first = Assert.Single((await GetRoomAsync(room.Token, guests[0])).MyVotes);
        await VoteAsync(room.Token, guests[0], 0, !first.Liked);
        Assert.Equal(first.Liked, Assert.Single((await GetRoomAsync(room.Token, guests[0])).MyVotes).Liked);

        for (var position = 1; position < 5; position++)
        {
            await VoteAsync(room.Token, guests[0], position, true);
        }

        for (var position = 0; position < 5; position++)
        {
            await VoteAsync(room.Token, room.HostKey, position, true);
        }

        await Task.WhenAll(
            VoteAsync(room.Token, guests[0], 5, true),
            VoteAsync(room.Token, room.HostKey, 5, true));

        var done = await GetRoomAsync(room.Token, room.HostKey);
        Assert.Equal("Completed", done.Status);
        Assert.Contains(5, done.Matches);
    }

    [Fact]
    public async Task InvalidRequestsAreRejected()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        var ada = Guest();
        var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await anonymous.GetAsync("/api/public/watch-rooms/not-a-token")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/public/watch-rooms/{Guest()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await JoinAsync(room.Token, "short", "Ada")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await JoinAsync(room.Token, ada, " ‮\u0007 ")).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await JoinAsync(room.Token, ada, "Ada", Enumerable.Range(1, 21).ToArray())).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/watch-rooms", new { region = "TR" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null)).StatusCode);

        var longName = await ReadAsync<WatchRoomView>(
            await JoinAsync(room.Token, ada, "  <script>alert(1)</script>" + new string('x', 500)));
        Assert.Equal("<script>alert(1)</sc", longName.Participants.Single(p => p.IsYou).DisplayName);

        var early = await SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/votes", ada,
            new { position = 0, liked = true });
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        await ReadAsync<WatchRoomView>(await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null));
        foreach (var payload in new object[] { new { position = 99, liked = true }, new { position = -1, liked = true }, new { liked = true } })
        {
            var response = await SendAsync(
                HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/votes", ada, payload);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/votes", Guest(),
                new { position = 0, liked = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await JoinAsync(room.Token, Guest(), "Late")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheHostManagesARoomAndCanRemoveSomeoneInTheLobby()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        var other = await CreateRoomAsync();
        var troll = Guest();
        await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, troll, "Troll"));

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await other.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null)).StatusCode);
        await other.Host.DeleteAsync($"/api/watch-rooms/{room.Id}");
        var hostView = await GetRoomAsync(room.Token, room.HostKey);
        Assert.Equal(room.Id, hostView.HostRoomId);

        var trollId = hostView.Participants.Single(p => !p.IsHost).Id!.Value;
        (await room.Host.DeleteAsync($"/api/watch-rooms/{room.Id}/participants/{trollId}"))
            .EnsureSuccessStatusCode();
        Assert.False((await GetRoomAsync(room.Token, troll)).IsMember);

        var hostParticipantId = hostView.Participants.Single(p => p.IsHost).Id!.Value;
        await room.Host.DeleteAsync($"/api/watch-rooms/{room.Id}/participants/{hostParticipantId}");
        Assert.Equal(1, (await GetRoomAsync(room.Token, room.HostKey)).ParticipantCount);

        (await room.Host.DeleteAsync($"/api/watch-rooms/{room.Id}")).EnsureSuccessStatusCode();
        (await room.Host.DeleteAsync($"/api/watch-rooms/{room.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await fixture.Factory.CreateClient().GetAsync($"/api/public/watch-rooms/{room.Token}")).StatusCode);
    }

    [Fact]
    public async Task AHostHasAtMostThreeOpenRoomsAndARepeatedCreateReturnsTheSameOne()
    {
        await fixture.ResetAsync();
        var host = await HostClientAsync();
        var key = Guest();

        var first = await ReadAsync<WatchRoomCreated>(await CreateAsync(host, key));
        var repeated = await ReadAsync<WatchRoomCreated>(await CreateAsync(host, key));
        Assert.Equal(first.RoomId, repeated.RoomId);
        Assert.NotEqual(first.InviteToken, repeated.InviteToken);
        Assert.Equal($"https://moviecaveapp.test/watch/{repeated.InviteToken}", repeated.InviteUrl);

        var rest = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateAsync(host, Guest())));
        Assert.Equal(2, rest.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, rest.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(3, (await host.GetFromJsonAsync<List<WatchRoomSummary>>("/api/watch-rooms"))!.Count);
    }

    [Fact]
    public async Task ExpiredRoomsAnswerNotFoundAndTheirDataIsDeleted()
    {
        await fixture.ResetAsync();
        var (room, guests) = await StartedRoomAsync(1);
        await VoteAsync(room.Token, guests[0], 0, true);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.WatchRooms.ExecuteUpdateAsync(
                update => update.SetProperty(r => r.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(-1)));
        }

        var read = await SendAsync(HttpMethod.Get, $"/api/public/watch-rooms/{room.Token}", guests[0]);
        var vote = await SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/votes", guests[0],
            new { position = 1, liked = true });
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, vote.StatusCode);

        await using var verify = fixture.Factory.Services.CreateAsyncScope();
        var service = verify.ServiceProvider.GetRequiredService<IWatchRoomService>();
        Assert.Equal(1, await service.DeleteExpiredAsync());
        await AssertNoRoomDataAsync(verify.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    [Fact]
    public async Task DeletingTheHostAccountRemovesTheWholeRoom()
    {
        await fixture.ResetAsync();
        var (room, guests) = await StartedRoomAsync(1);
        await VoteAsync(room.Token, guests[0], 0, true);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Users.ExecuteDeleteAsync();

        await AssertNoRoomDataAsync(context);
    }

    [Fact]
    public async Task ASignedInGuestBringsSavedPlatformsAndKeepsOneSeatOnASecondDevice()
    {
        await fixture.ResetAsync();
        var room = await CreateRoomAsync();
        var member = await HostClientAsync();
        (await member.PutAsJsonAsync("/api/watch-platforms", new { providerIds = Prime, region = "TR" }))
            .EnsureSuccessStatusCode();
        var phone = Guest();
        var tablet = Guest();

        await ReadAsync<WatchRoomView>(await SendAsync(
            member, HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/join", phone, new { }));
        var second = await ReadAsync<WatchRoomView>(await SendAsync(
            member, HttpMethod.Post, $"/api/public/watch-rooms/{room.Token}/join", tablet, new { }));

        Assert.Equal(2, second.ParticipantCount);
        Assert.False((await GetRoomAsync(room.Token, phone)).IsMember);
        await ReadAsync<WatchRoomView>(await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null));
        Assert.Equal([119], fixture.Factory.Deck.LastMembers[1].ProviderIds);
        Assert.NotNull(fixture.Factory.Deck.LastMembers[1].UserId);
    }

    [Fact]
    public async Task WebPageIsLockedDownAndAppLinksStayOffByDefault()
    {
        var client = fixture.Factory.CreateClient();
        var token = Guest();

        var page = await client.GetAsync($"/watch/{token}");
        var html = await page.Content.ReadAsStringAsync();
        var association = await client.GetStringAsync("/.well-known/apple-app-site-association");

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var policy = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.True(page.Headers.CacheControl!.NoStore);
        Assert.Contains("https://moviecaveapp.test/app", html, StringComparison.Ordinal);
        Assert.DoesNotContain("movieapp://", html, StringComparison.Ordinal);
        Assert.Contains("https://moviecaveapp.test/assets/images/watch-room-invite.jpg", html, StringComparison.Ordinal);
        Assert.Contains("twitter:card\" content=\"summary_large_image", html, StringComparison.Ordinal);
        Assert.Contains($"og:url\" content=\"https://moviecaveapp.test/watch/{token}", html, StringComparison.Ordinal);
        Assert.Contains("/watchlist/*", association, StringComparison.Ordinal);
        Assert.DoesNotContain("\"/watch/*\"", association, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/watch/%3Cscript%3E")).StatusCode);
    }

    private sealed record TestRoom(HttpClient Host, Guid Id, string Token, string HostKey);

    private static string Guest() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private async Task<HttpClient> HostClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var accessToken = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, $"rooms-{Guid.NewGuid():N}@example.com", "Host Person");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static Task<HttpResponseMessage> CreateAsync(HttpClient host, string key) =>
        SendAsync(host, HttpMethod.Post, "/api/watch-rooms", key, new { region = "tr", providerIds = Netflix });

    private async Task<TestRoom> CreateRoomAsync()
    {
        var host = await HostClientAsync();
        var key = Guest();
        var created = await ReadAsync<WatchRoomCreated>(await CreateAsync(host, key));
        return new TestRoom(host, created.RoomId, created.InviteToken, key);
    }

    private async Task<(TestRoom Room, List<string> Guests)> StartedRoomAsync(int guestCount)
    {
        var room = await CreateRoomAsync();
        var guests = new List<string>();
        for (var i = 0; i < guestCount; i++)
        {
            guests.Add(Guest());
            await ReadAsync<WatchRoomView>(await JoinAsync(room.Token, guests[i], $"Guest {i}"));
        }

        await ReadAsync<WatchRoomView>(await room.Host.PostAsync($"/api/watch-rooms/{room.Id}/start", null));
        return (room, guests);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string? key,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (key is not null)
        {
            request.Headers.Add(KeyHeader, key);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? key, object? body = null) =>
        SendAsync(fixture.Factory.CreateClient(), method, path, key, body);

    private Task<HttpResponseMessage> JoinAsync(string token, string key, string name, int[]? providerIds = null) =>
        SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{token}/join", key,
            new { displayName = name, providerIds });

    private async Task VoteAsync(string token, string key, int position, bool liked) =>
        (await SendAsync(HttpMethod.Post, $"/api/public/watch-rooms/{token}/votes", key, new { position, liked }))
            .EnsureSuccessStatusCode();

    private async Task<WatchRoomView> GetRoomAsync(string token, string? key) =>
        await ReadAsync<WatchRoomView>(
            await SendAsync(HttpMethod.Get, $"/api/public/watch-rooms/{token}", key));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static async Task AssertNoRoomDataAsync(ApplicationDbContext context)
    {
        Assert.Equal(0, await context.WatchRooms.CountAsync());
        Assert.Equal(0, await context.WatchRoomParticipants.CountAsync());
        Assert.Equal(0, await context.WatchRoomCandidates.CountAsync());
        Assert.Equal(0, await context.Set<WatchRoomVote>().CountAsync());
    }
}
