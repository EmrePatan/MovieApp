using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Services.Social;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchRooms;

/// <summary>Sharing a room's matches to the feed.</summary>
public sealed partial class WatchRoomsApiTests
{
    [Fact]
    public async Task SharingAtTheSameTimeMakesOnePostWithOnlyConsentedNames()
    {
        var party = await FinishedPartyAsync();
        await ConsentAsync(party, party.Deniz, true);
        Assert.Equal(["Deniz"], (await RoomViewAsync(party, party.Host)).Post!.NamedOthers);
        Assert.Empty((await RoomViewAsync(party, party.Deniz)).Post!.NamedOthers);

        var responses = await Task.WhenAll(ShareAsync(party, party.Host), ShareAsync(party, party.Efe));

        var winnerIndex = responses[0].IsSuccessStatusCode ? 0 : 1;
        var winner = winnerIndex == 0 ? party.Host : party.Efe;
        Assert.Equal(HttpStatusCode.Conflict, responses[1 - winnerIndex].StatusCode);
        var shared = await ReadAsync<WatchRoomPostShared>(responses[winnerIndex]);
        var repeated = await ReadAsync<WatchRoomPostShared>(await ShareAsync(party, winner));
        Assert.Equal(shared.ActivityId, repeated.ActivityId);

        await WithDbAsync(async context =>
        {
            var post = await context.WatchTogetherPosts
                .Include(p => p.Films).Include(p => p.Members).SingleAsync();
            Assert.Equal(4, post.ParticipantCount);
            Assert.Equal(
                [DeckControl.MovieIds[0], DeckControl.MovieIds[1]],
                post.Films.OrderBy(f => f.Position).Select(f => f.MovieId));
            Assert.Equal(party.Deniz.UserId, Assert.Single(post.Members).UserId);
            var activity = await context.SocialActivities.SingleAsync();
            Assert.Equal(DeckControl.MovieIds[0], activity.TargetContentId);
            var notification = await context.SocialNotifications.SingleAsync();
            Assert.Equal(
                (party.Deniz.UserId, winner.UserId, SocialPushText.PickedTogetherNamed),
                (notification.RecipientId, notification.ActorId, notification.NotificationType));
        });

        var response = await winner.Client.GetAsync($"/api/social/activities/{shared.ActivityId}");
        var json = await response.Content.ReadAsStringAsync();
        var item = JsonSerializer.Deserialize<SocialFeedItemResult>(json, Json)!;
        Assert.Equal("PickedTogether", item.ActivityType);
        Assert.Equal(4, item.WatchTogether!.ParticipantCount);
        Assert.Equal(["Shared Film 1", "Shared Film 2"], item.WatchTogether.Films.Select(f => f.Title));
        Assert.Equal([party.Deniz.UserId], item.WatchTogether.Members.Select(m => m.UserId));
        Assert.DoesNotContain("Webby", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyASignedInParticipantOfAFinishedRoomWithAMatchCanShare()
    {
        var party = await FinishedPartyAsync(vote: false);
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(party, party.Host)).StatusCode);

        await VoteDeckAsync(party, likesNothing: party.WebKey);
        var view = await RoomViewAsync(party, party.Host);
        Assert.Empty(view.Matches);
        Assert.False(view.Post!.CanShare);
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(party, party.Host)).StatusCode);

        var matched = await FinishedPartyAsync();
        var path = $"/api/public/watch-rooms/{matched.Token}/post";
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(HttpMethod.Post, path, matched.WebKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(HttpMethod.Post, path, matched.Host.Key)).StatusCode);
        var stranger = await AccountAsync("Stranger");
        // Neither a stranger's own key nor somebody else's gets them in.
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(stranger.Client, HttpMethod.Post, path, Guest())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(stranger.Client, HttpMethod.Post, path, matched.Host.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(stranger.Client, HttpMethod.Put,
                $"/api/public/watch-rooms/{matched.Token}/post-consent", matched.Deniz.Key,
                new { showName = true })).StatusCode);
        Assert.Null((await GetRoomAsync(matched.Token, matched.WebKey)).Post);
        // Holding someone's key without their account says nothing about the post.
        Assert.Null((await GetRoomAsync(matched.Token, matched.Host.Key)).Post);
        Assert.True((await RoomViewAsync(matched, matched.Host)).Post!.CanShare);
        await WithDbAsync(async context => Assert.Equal(0, await context.WatchTogetherPosts.CountAsync()));
    }

    [Fact]
    public async Task ConsentStaysLiveWhileTheRoomDoesAndTheNameCanBeRemovedLater()
    {
        var party = await FinishedPartyAsync();
        var activityId = await SharedAsync(party, party.Host);
        Assert.Empty((await ItemAsync(party.Host, activityId)).WatchTogether!.Members);

        var view = await ConsentAsync(party, party.Deniz, true);
        Assert.True(view.Post!.ShowMyName);
        Assert.Single((await ItemAsync(party.Host, activityId)).WatchTogether!.Members);
        await ConsentAsync(party, party.Deniz, false);
        Assert.Empty((await ItemAsync(party.Host, activityId)).WatchTogether!.Members);

        await ConsentAsync(party, party.Deniz, true);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            (await party.Deniz.Client.DeleteAsync($"/api/social/watch-together-posts/{activityId}/my-name"))
                .EnsureSuccessStatusCode();
        }

        Assert.Empty((await ItemAsync(party.Host, activityId)).WatchTogether!.Members);
        Assert.False((await RoomViewAsync(party, party.Deniz)).Post!.ShowMyName);
        // The sharer's own switch never lists them twice.
        await ConsentAsync(party, party.Host, true);
        Assert.Empty((await ItemAsync(party.Host, activityId)).WatchTogether!.Members);
    }

    [Fact]
    public async Task ConsentingWhileSomeoneElseSharesStillNamesThePerson()
    {
        for (var round = 0; round < 3; round++)
        {
            var party = await FinishedPartyAsync();
            var share = ShareAsync(party, party.Host);
            var consent = ConsentAsync(party, party.Deniz, true);
            await Task.WhenAll(share, consent);
            (await share).EnsureSuccessStatusCode();

            await WithDbAsync(async context => Assert.Equal(
                party.Deniz.UserId, (await context.WatchTogetherPostMembers.SingleAsync()).UserId));
        }
    }

    [Fact]
    public async Task ThePostReachesFollowingAndProfileButNotDiscover()
    {
        var party = await FinishedPartyAsync();
        var activityId = await SharedAsync(party, party.Host);
        var follower = await AccountAsync("Follower");
        var stranger = await AccountAsync("Stranger");
        await WithDbAsync(async context =>
        {
            context.UserFollows.Add(UserFollow.Create(follower.UserId, party.Host.UserId, false, DateTime.UtcNow));
            // The four category switches do not govern a post that is shared by hand.
            var settings = UserPrivacySettings.CreateDefault(party.Host.UserId, DateTime.UtcNow);
            settings.Update(false, false, false, false, false, DateTime.UtcNow);
            context.UserPrivacySettings.Add(settings);
            await context.SaveChangesAsync();
        });

        Assert.Equal([activityId], await FeedIdsAsync(follower, "following"));
        Assert.Equal([activityId], await FeedIdsAsync(party.Host, "following"));
        Assert.Equal([activityId], await FeedIdsAsync(follower, "mixed"));
        Assert.Empty(await FeedIdsAsync(follower, "discover"));
        Assert.Empty(await FeedIdsAsync(stranger, "discover"));
        Assert.Empty(await FeedIdsAsync(stranger, "following"));
        Assert.Empty(await FeedIdsAsync(stranger, "mixed"));
        Assert.Equal([activityId], await ProfileIdsAsync(stranger, party.Host.UserId));
        Assert.Empty(await ProfileIdsAsync(stranger, party.Deniz.UserId));

        (await follower.Client.PostAsync($"/api/social/activities/{activityId}/like", null))
            .EnsureSuccessStatusCode();
        (await follower.Client.PostAsJsonAsync($"/api/social/activities/{activityId}/comments",
            new { content = "Which one did you watch?", authoringLocale = "en-US" })).EnsureSuccessStatusCode();
        var item = await ItemAsync(follower, activityId);
        Assert.Equal((1, 1, true), (item.LikesCount, item.CommentsCount, item.IsLikedByMe));
    }

    [Fact]
    public async Task APrivateSharersPostIsOpenToFollowersAndToThoseItNames()
    {
        var party = await FinishedPartyAsync();
        await ConsentAsync(party, party.Deniz, true);
        var activityId = await SharedAsync(party, party.Host);
        await WithDbAsync(async context =>
        {
            var settings = UserPrivacySettings.CreateDefault(party.Host.UserId, DateTime.UtcNow);
            settings.Update(true, true, true, true, true, DateTime.UtcNow);
            context.UserPrivacySettings.Add(settings);
            await context.SaveChangesAsync();
        });

        // Named: may open, discuss, and remove the name, without following.
        Assert.True((await ItemAsync(party.Deniz, activityId)).WatchTogether!.IsViewerNamed);
        Assert.Equal(activityId, (await RoomViewAsync(party, party.Deniz)).Post!.ActivityId);
        (await party.Deniz.Client.GetAsync($"/api/social/activities/{activityId}/comments"))
            .EnsureSuccessStatusCode();
        // That opens the one post, not the feed or the profile.
        Assert.Empty(await FeedIdsAsync(party.Deniz, "following"));
        Assert.Equal(HttpStatusCode.NotFound,
            (await party.Deniz.Client.GetAsync(
                $"/api/social/profiles/{party.Host.UserId}/watch-together-posts")).StatusCode);

        // In the room but not named.
        Assert.Equal(HttpStatusCode.NotFound,
            (await party.Efe.Client.GetAsync($"/api/social/activities/{activityId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await party.Efe.Client.GetAsync($"/api/social/activities/{activityId}/comments")).StatusCode);
        var efeView = (await RoomViewAsync(party, party.Efe)).Post!;
        Assert.Equal((true, (Guid?)null), (efeView.IsShared, efeView.ActivityId));
    }

    [Fact]
    public async Task BlockingHidesTheNameOrThePost()
    {
        var party = await FinishedPartyAsync();
        await ConsentAsync(party, party.Deniz, true);
        var activityId = await SharedAsync(party, party.Host);
        var viewer = await AccountAsync("Viewer");
        var other = await AccountAsync("Other");

        await BlockAsync(viewer.UserId, party.Deniz.UserId);
        Assert.Empty((await ItemAsync(viewer, activityId)).WatchTogether!.Members);
        Assert.Equal(4, (await ItemAsync(viewer, activityId)).WatchTogether!.ParticipantCount);
        Assert.Single((await ItemAsync(other, activityId)).WatchTogether!.Members);

        await BlockAsync(party.Deniz.UserId, party.Host.UserId);
        Assert.Empty((await ItemAsync(other, activityId)).WatchTogether!.Members);
        Assert.Equal(HttpStatusCode.NotFound,
            (await party.Deniz.Client.GetAsync($"/api/social/activities/{activityId}")).StatusCode);

        await BlockAsync(party.Host.UserId, other.UserId);
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.Client.GetAsync($"/api/social/activities/{activityId}")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheSharerDeletesAndTheRoomCannotBeSharedAgain()
    {
        var party = await FinishedPartyAsync();
        await ConsentAsync(party, party.Deniz, true);
        var activityId = await SharedAsync(party, party.Host);
        var path = $"/api/social/watch-together-posts/{activityId}";

        Assert.Equal(HttpStatusCode.NotFound, (await party.Deniz.Client.DeleteAsync(path)).StatusCode);
        (await party.Host.Client.DeleteAsync(path)).EnsureSuccessStatusCode();
        (await party.Host.Client.DeleteAsync(path)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound,
            (await party.Host.Client.GetAsync($"/api/social/activities/{activityId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(party, party.Host)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(party, party.Efe)).StatusCode);
        await ConsentAsync(party, party.Efe, true);
        var view = (await RoomViewAsync(party, party.Host)).Post!;
        Assert.Equal((false, true, (Guid?)null), (view.CanShare, view.IsShared, view.ActivityId));
        await WithDbAsync(async context => Assert.Equal(0, await context.WatchTogetherPostMembers.CountAsync()));
    }

    [Fact]
    public async Task ThePostOutlivesItsRoomAndForgetsDeletedAccounts()
    {
        var party = await FinishedPartyAsync();
        await ConsentAsync(party, party.Deniz, true);
        await ConsentAsync(party, party.Efe, true);
        var activityId = await SharedAsync(party, party.Host);
        var viewer = await AccountAsync("Viewer");

        await WithDbAsync(async context => await context.WatchRooms.ExecuteDeleteAsync());
        Assert.Equal(2, (await ItemAsync(viewer, activityId)).WatchTogether!.Members.Count);
        // The room is gone; removing a name still works.
        (await party.Efe.Client.DeleteAsync($"/api/social/watch-together-posts/{activityId}/my-name"))
            .EnsureSuccessStatusCode();

        await WithDbAsync(async context =>
            await context.Users.Where(u => u.Id == party.Deniz.UserId).ExecuteDeleteAsync());
        var item = await ItemAsync(viewer, activityId);
        Assert.Empty(item.WatchTogether!.Members);
        Assert.Equal(4, item.WatchTogether.ParticipantCount);

        await WithDbAsync(async context =>
        {
            await context.Users.Where(u => u.Id == party.Host.UserId).ExecuteDeleteAsync();
            Assert.Equal(0, await context.WatchTogetherPosts.CountAsync());
            Assert.Equal(0, await context.WatchTogetherPostFilms.CountAsync());
        });
    }

    private sealed record Account(HttpClient Client, Guid UserId, string Key);

    /// <summary>Three accounts and one web guest.</summary>
    private sealed record Party(string Token, Guid RoomId, Account Host, Account Deniz, Account Efe, string WebKey);

    private async Task<Party> FinishedPartyAsync(bool vote = true)
    {
        // Each call is a fresh room; accounts have unique addresses, so no reset is needed in between.
        await fixture.ResetAsync();
        await SeedDeckMoviesAsync();
        var host = await AccountAsync("Host Person");
        var created = await ReadAsync<WatchRoomCreated>(await CreateAsync(host.Client, host.Key));
        var deniz = await AccountAsync("Deniz");
        var efe = await AccountAsync("Efe");
        foreach (var guest in new[] { deniz, efe })
        {
            await ReadAsync<WatchRoomView>(await SendAsync(guest.Client, HttpMethod.Post,
                $"/api/public/watch-rooms/{created.InviteToken}/join", guest.Key, new { }));
        }

        var web = Guest();
        await ReadAsync<WatchRoomView>(await JoinAsync(created.InviteToken, web, "Webby"));
        await ReadAsync<WatchRoomView>(await host.Client.PostAsync($"/api/watch-rooms/{created.RoomId}/start", null));
        var party = new Party(created.InviteToken, created.RoomId, host, deniz, efe, web);
        if (vote)
        {
            await VoteDeckAsync(party);
        }

        return party;
    }

    /// <summary>Everyone likes films 0 and 1, unless one person likes nothing.</summary>
    private async Task VoteDeckAsync(Party party, string? likesNothing = null)
    {
        foreach (var key in new[] { party.Host.Key, party.Deniz.Key, party.Efe.Key, party.WebKey })
        {
            for (var position = 0; position < 6; position++)
            {
                await VoteAsync(party.Token, key, position, key != likesNothing && position <= 1);
            }
        }
    }

    private async Task<Account> AccountAsync(string name)
    {
        var client = fixture.Factory.CreateClient();
        var email = $"party-{Guid.NewGuid():N}@example.com";
        var accessToken = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, email, name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var userId = Guid.Empty;
        await WithDbAsync(async context =>
            userId = await context.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());
        return new Account(client, userId, Guest());
    }

    private async Task SeedDeckMoviesAsync() => await WithDbAsync(async context =>
    {
        var existing = await context.Movies.Where(m => DeckControl.MovieIds.Contains(m.Id))
            .Select(m => m.Id).ToListAsync();
        foreach (var (id, index) in DeckControl.MovieIds.Select((id, index) => (id, index)))
        {
            if (!existing.Contains(id))
            {
                context.Movies.Add(new Movie
                {
                    Id = id,
                    Title = $"Shared Film {index + 1}",
                    PosterPath = $"/shared-{index + 1}.jpg",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
        }

        await context.SaveChangesAsync();
    });

    private async Task WithDbAsync(Func<ApplicationDbContext, Task> action)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    private Task BlockAsync(Guid blocker, Guid blocked) => WithDbAsync(async context =>
    {
        context.UserBlocks.Add(UserBlock.Create(blocker, blocked, DateTime.UtcNow));
        await context.SaveChangesAsync();
    });

    private static Task<HttpResponseMessage> ShareAsync(Party party, Account account) =>
        SendAsync(account.Client, HttpMethod.Post, $"/api/public/watch-rooms/{party.Token}/post", account.Key);

    private static async Task<Guid> SharedAsync(Party party, Account account) =>
        (await ReadAsync<WatchRoomPostShared>(await ShareAsync(party, account))).ActivityId;

    private static async Task<WatchRoomView> ConsentAsync(Party party, Account account, bool showName) =>
        await ReadAsync<WatchRoomView>(await SendAsync(account.Client, HttpMethod.Put,
            $"/api/public/watch-rooms/{party.Token}/post-consent", account.Key, new { showName }));

    private static async Task<WatchRoomView> RoomViewAsync(Party party, Account account) =>
        await ReadAsync<WatchRoomView>(await SendAsync(
            account.Client, HttpMethod.Get, $"/api/public/watch-rooms/{party.Token}", account.Key));

    private static async Task<SocialFeedItemResult> ItemAsync(Account account, Guid activityId) =>
        await ReadAsync<SocialFeedItemResult>(
            await account.Client.GetAsync($"/api/social/activities/{activityId}"));

    private static async Task<List<Guid>> FeedIdsAsync(Account account, string mode) =>
        (await ReadAsync<SocialFeedPageResult>(await account.Client.GetAsync($"/api/social/feed?mode={mode}")))
        .Items.Select(item => item.Id).ToList();

    private static async Task<List<Guid>> ProfileIdsAsync(Account account, Guid userId) =>
        (await ReadAsync<SocialFeedPageResult>(
            await account.Client.GetAsync($"/api/social/profiles/{userId}/watch-together-posts")))
        .Items.Select(item => item.Id).ToList();
}
