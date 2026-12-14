using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Domain.Entities;

namespace MovieApp.IntegrationTests.AwardLeague;

public sealed partial class AwardLeagueApiTests
{
    [Fact]
    public async Task SharingNeedsAPickAndAVisibleEvent()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await ApplyAsync(Definition(DateTime.UtcNow.AddDays(10)));
        var (member, _) = await MemberAsync("Ada");

        Assert.Equal(HttpStatusCode.NotFound, (await ShareAsync(member)).StatusCode);

        await AdminAsync(admin => admin.OpenAsync(Slug));
        var empty = await ShareAsync(member);
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        Assert.Contains("award_no_picks", await empty.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await fixture.Factory.CreateClient().PostAsync($"/api/awards/events/{Slug}/feed-post", null)).StatusCode);

        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.False(await check.AwardPickPosts.AnyAsync());
    }

    [Fact]
    public async Task SharingAgainUpdatesTheOnePostEvenWhenSentAtOnce()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, userId) = await MemberAsync("Ada");
        var detail = await DetailAsync(member);
        var picture = detail.Categories.Single(category => category.Key == "best-picture").Nominees;
        await PickAsync(member, "best-picture", picture[0].Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ShareAsync(member)));
        var ids = new List<Guid>();
        foreach (var response in responses)
        {
            ids.Add((await ReadAsync<Shared>(response)).ActivityId);
        }

        var activityId = Assert.Single(ids.Distinct());

        // A changed pick stays off the post until it is shared again.
        await PickAsync(member, "best-picture", picture[1].Id);
        var before = await FeedItemAsync(member, activityId);
        Assert.Equal("Film A", Assert.Single(before.AwardPicks!.Picks).NomineeName);

        var actor = detail.Categories.Single(category => category.Key == "best-actor").Nominees[0].Id;
        await PickAsync(member, "best-actor", actor);
        Assert.Equal(activityId, (await ReadAsync<Shared>(await ShareAsync(member))).ActivityId);

        var after = await FeedItemAsync(member, activityId);
        Assert.Equal("AwardPicks", after.ActivityType);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.Equal(Slug, after.AwardPicks!.EventSlug);
        Assert.Equal(after.AwardPicks.EventName, after.TargetTitle);
        Assert.Equal(2, after.AwardPicks.TotalPicks);
        Assert.Equal(2, after.AwardPicks.CategoryCount);
        Assert.Equal(["Film B", "Actor A"], after.AwardPicks.Picks.Select(pick => pick.NomineeName));
        Assert.Equal(["best-picture", "best-actor"], after.AwardPicks.Picks.Select(pick => pick.CategoryKey));

        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.Equal(1, await check.SocialActivities.CountAsync(item => item.ActorId == userId));
        Assert.Equal(1, await check.AwardPickPosts.CountAsync());
    }

    [Fact]
    public async Task OnlyTheSharerDeletesAndSharingAgainBringsItBack()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, _) = await MemberAsync("Ada");
        var (other, _) = await MemberAsync("Bo");
        var nominee = (await DetailAsync(member)).Categories[0].Nominees[0].Id;
        await PickAsync(member, "best-picture", nominee);
        var activityId = (await ReadAsync<Shared>(await ShareAsync(member))).ActivityId;
        var path = $"/api/awards/events/feed-posts/{activityId}";

        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/social/activities/{activityId}")).StatusCode);
        Assert.Empty(await FeedIdsAsync(member, "following"));

        Assert.Equal(activityId, (await ReadAsync<Shared>(await ShareAsync(member))).ActivityId);
        Assert.Equal([activityId], await FeedIdsAsync(member, "following"));
    }

    [Fact]
    public async Task FeedFollowsFollowPrivacyAndBlockRules()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (sharer, sharerId) = await MemberAsync("Sharer");
        var (follower, followerId) = await MemberAsync("Follower");
        var (stranger, _) = await MemberAsync("Stranger");
        var nominee = (await DetailAsync(sharer)).Categories[0].Nominees[0].Id;
        await PickAsync(sharer, "best-picture", nominee);
        var activityId = (await ReadAsync<Shared>(await ShareAsync(sharer))).ActivityId;
        await using var context = AwardLeagueApiFixture.CreateContext();
        context.UserFollows.Add(UserFollow.Create(followerId, sharerId, false, DateTime.UtcNow));
        await context.SaveChangesAsync();

        Assert.Equal([activityId], await FeedIdsAsync(follower, "following"));
        Assert.Equal([activityId], await FeedIdsAsync(follower, "mixed"));
        Assert.Empty(await FeedIdsAsync(follower, "discover"));
        Assert.Empty(await FeedIdsAsync(stranger, "mixed"));
        var path = $"/api/social/activities/{activityId}";
        Assert.Equal(HttpStatusCode.OK, (await stranger.GetAsync(path)).StatusCode);

        var privacy = await context.UserPrivacySettings.FirstOrDefaultAsync(settings => settings.UserId == sharerId);
        if (privacy is null)
        {
            privacy = UserPrivacySettings.CreateDefault(sharerId, DateTime.UtcNow);
            context.UserPrivacySettings.Add(privacy);
        }

        privacy.IsPrivate = true;
        await context.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{path}/comments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"{path}/like", null)).StatusCode);
        Assert.Equal([activityId], await FeedIdsAsync(follower, "following"));
        Assert.True((await follower.PostAsync($"{path}/like", null)).IsSuccessStatusCode);
        Assert.True((await follower.PostAsJsonAsync($"{path}/comments", new { content = "Nice ballot" })).IsSuccessStatusCode);

        context.UserBlocks.Add(UserBlock.Create(sharerId, followerId, DateTime.UtcNow));
        await context.SaveChangesAsync();
        Assert.Empty(await FeedIdsAsync(follower, "following"));
        Assert.Equal(HttpStatusCode.NotFound, (await follower.GetAsync(path)).StatusCode);
    }

    private static Task<HttpResponseMessage> ShareAsync(HttpClient client) =>
        client.PostAsync($"/api/awards/events/{Slug}/feed-post", null);

    private static async Task<FeedItem> FeedItemAsync(HttpClient client, Guid activityId) =>
        await ReadAsync<FeedItem>(await client.GetAsync($"/api/social/activities/{activityId}"));

    private static async Task<Guid[]> FeedIdsAsync(HttpClient client, string mode) =>
        (await ReadAsync<FeedPage>(await client.GetAsync($"/api/social/feed?mode={mode}")))
            .Items.Select(item => item.Id).ToArray();

    private sealed record Shared(Guid ActivityId);

    private sealed record FeedPage(List<FeedItem> Items);

    private sealed record FeedItem(Guid Id, string ActivityType, DateTime CreatedAt, string TargetTitle, AwardPicksBody? AwardPicks);

    private sealed record AwardPicksBody(string EventSlug, string EventName, int TotalPicks, int CategoryCount, List<Pick> Picks);

    private sealed record Pick(string CategoryKey, string NomineeName);
}
