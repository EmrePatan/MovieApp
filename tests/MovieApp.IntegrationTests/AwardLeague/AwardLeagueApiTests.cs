using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.AwardLeague;

public sealed class AwardLeagueApiFixture : IAsyncLifetime
{
    internal const string DatabaseName = "movieapp_award_league_integration_tests";

    public AwardLeagueWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public static async Task ResetAsync()
    {
        await using var context = CreateContext();
        await context.AwardEvents.ExecuteDeleteAsync();
        await context.Users.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        Factory.Dispose();
    }

    internal static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString(DatabaseName))
            .Options);
}

public sealed class AwardLeagueWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var connectionString = IntegrationTestDatabase.GetConnectionString(AwardLeagueApiFixture.DatabaseName);

        Environment.SetEnvironmentVariable("PostgreSql__ConnectionString", connectionString);
        Environment.SetEnvironmentVariable("Authentication__Jwt__SigningKey", IntegrationTestJwtSettings.SigningKey);

        builder.ConfigureAppConfiguration((_, configurationBuilder) =>
        {
            var configuration = IntegrationTestJwtSettings.CreateConfiguration();
            configuration["PostgreSql:ConnectionString"] = connectionString;
            configuration["Redis:ConnectionString"] = string.Empty;
            configuration["Redis:InstanceName"] = "MovieApp:";
            configuration["MovieProviders:Provider"] = "Fake";
            configurationBuilder.AddInMemoryCollection(configuration);
        });
    }
}

public sealed partial class AwardLeagueApiTests(AwardLeagueApiFixture fixture) : IClassFixture<AwardLeagueApiFixture>
{
    private const string Slug = "oscars-test";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AnonymousCallsAreRejected()
    {
        await AwardLeagueApiFixture.ResetAsync();
        var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/awards/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/awards/events/{Slug}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PutAsJsonAsync($"/api/awards/events/{Slug}/predictions/best-picture", new { nomineeId = Guid.NewGuid() })).StatusCode);
    }

    [Fact]
    public async Task DraftIsInvisibleUntilOpened()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await ApplyAsync(Definition(DateTime.UtcNow.AddDays(10)));
        var (member, _) = await MemberAsync("Ada");

        Assert.Empty(await ReadAsync<List<EventSummary>>(await member.GetAsync("/api/awards/events")));
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/awards/events/{Slug}")).StatusCode);

        await AdminAsync(admin => admin.OpenAsync(Slug));
        var events = await ReadAsync<List<EventSummary>>(await member.GetAsync("/api/awards/events"));
        var summary = Assert.Single(events);
        Assert.Equal("open", summary.Status);
        Assert.Equal(2, summary.CategoryCount);
        Assert.Equal(0, summary.MyPickCount);
    }

    [Fact]
    public async Task SecondPickReplacesTheFirstAndConcurrentPicksLeaveOneRow()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, userId) = await MemberAsync("Ada");
        var detail = await DetailAsync(member);
        var picture = detail.Categories.Single(category => category.Key == "best-picture");
        var (first, second) = (picture.Nominees[0].Id, picture.Nominees[1].Id);

        Assert.Equal(HttpStatusCode.OK, (await PickAsync(member, "best-picture", first)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PickAsync(member, "best-picture", second)).StatusCode);
        Assert.Equal(second, (await DetailAsync(member)).Categories.Single(category => category.Key == "best-picture").MyNomineeId);

        var responses = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(index => PickAsync(member, "best-picture", index % 2 == 0 ? first : second)));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        await using var context = AwardLeagueApiFixture.CreateContext();
        var rows = await context.AwardPredictions.Where(prediction => prediction.UserId == userId).ToListAsync();
        var row = Assert.Single(rows);
        Assert.Contains(row.NomineeId, new[] { first, second });
        Assert.Equal(1, (await ReadAsync<List<EventSummary>>(await member.GetAsync("/api/awards/events"))).Single().MyPickCount);
    }

    [Fact]
    public async Task UnknownThingsAre404AndPicksAfterTheLockAre409()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, _) = await MemberAsync("Ada");
        var detail = await DetailAsync(member);
        var actorNominee = detail.Categories.Single(category => category.Key == "best-actor").Nominees[0].Id;
        var pictureNominee = detail.Categories.Single(category => category.Key == "best-picture").Nominees[0].Id;

        Assert.Equal(HttpStatusCode.NotFound, (await PickAsync(member, "best-picture", actorNominee)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PickAsync(member, "best-sound", pictureNominee)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.PutAsJsonAsync("/api/awards/events/nope/predictions/best-picture", new { nomineeId = pictureNominee })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.PutAsJsonAsync($"/api/awards/events/{Slug}/predictions/best-picture", new { })).StatusCode);

        // The lock instant passes without anyone running "lock": the statement itself refuses.
        await using (var context = AwardLeagueApiFixture.CreateContext())
        {
            await context.AwardEvents.ExecuteUpdateAsync(set => set.SetProperty(row => row.PredictionsLockAtUtc, DateTime.UtcNow.AddSeconds(-1)));
        }

        var late = await PickAsync(member, "best-picture", pictureNominee);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Contains("AwardPredictionsLocked", await late.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("locked", (await DetailAsync(member)).Status);

        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.False(await check.AwardPredictions.AnyAsync());
    }

    [Fact]
    public async Task LockCommandStopsPicksEvenBeforeTheLockTime()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, _) = await MemberAsync("Ada");
        var nominee = (await DetailAsync(member)).Categories[0].Nominees[0].Id;

        await AdminAsync(admin => admin.LockAsync(Slug));
        await AdminAsync(admin => admin.LockAsync(Slug));

        Assert.Equal(HttpStatusCode.Conflict, (await PickAsync(member, "best-picture", nominee)).StatusCode);
    }

    [Fact]
    public async Task SplitShowsAfterLockAndWinnersOnlyAfterScoring()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (ada, _) = await MemberAsync("Ada");
        var (bo, _) = await MemberAsync("Bo");
        var picture = (await DetailAsync(ada)).Categories.Single(category => category.Key == "best-picture");
        await PickAsync(ada, "best-picture", picture.Nominees[0].Id);
        await PickAsync(bo, "best-picture", picture.Nominees[0].Id);

        var open = (await DetailAsync(ada)).Categories.Single(category => category.Key == "best-picture");
        Assert.Null(open.TotalPicks);
        Assert.All(open.Nominees, nominee => Assert.Null(nominee.PickCount));

        await AdminAsync(admin => admin.LockAsync(Slug));
        await SetWinnersAsync(("best-picture", "film-a"), ("best-actor", "actor-a"));

        var locked = await DetailAsync(ada);
        var lockedPicture = locked.Categories.Single(category => category.Key == "best-picture");
        Assert.Equal(2, lockedPicture.TotalPicks);
        Assert.Equal(2, lockedPicture.Nominees[0].PickCount);
        Assert.All(locked.Categories.SelectMany(category => category.Nominees), nominee => Assert.Null(nominee.IsWinner));
        Assert.Empty((await LeaderboardAsync(ada, "global")).Entries);

        await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false));
        var scored = await DetailAsync(ada);
        Assert.Equal("scored", scored.Status);
        Assert.True(scored.Categories.Single(category => category.Key == "best-picture").Nominees.Single(nominee => nominee.DisplayName == "Film A").IsWinner);
        Assert.NotNull(scored.MyResult);
    }

    [Fact]
    public async Task ScoringSharesRanksOnTiesAndIsTheSameWhenRepeated()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync(picturePoints: 3);
        var players = new List<(HttpClient Client, Guid Id, string Name)>();
        foreach (var name in new[] { "Ada", "Bo", "Cy", "Di" })
        {
            var (client, id) = await MemberAsync(name);
            players.Add((client, id, name));
        }

        var detail = await DetailAsync(players[0].Client);
        Guid Nominee(string category, string name) =>
            detail.Categories.Single(row => row.Key == category).Nominees.Single(row => row.DisplayName == name).Id;

        // Ada 3+1=4, Bo 3+0=3, Cy 3+0=3, Di 0+1=1 (Di picked only actor).
        await PickAsync(players[0].Client, "best-picture", Nominee("best-picture", "Film A"));
        await PickAsync(players[0].Client, "best-actor", Nominee("best-actor", "Actor A"));
        await PickAsync(players[1].Client, "best-picture", Nominee("best-picture", "Film A"));
        await PickAsync(players[1].Client, "best-actor", Nominee("best-actor", "Actor B"));
        await PickAsync(players[2].Client, "best-picture", Nominee("best-picture", "Film A"));
        await PickAsync(players[3].Client, "best-actor", Nominee("best-actor", "Actor A"));

        await AdminAsync(admin => admin.LockAsync(Slug));
        await SetWinnersAsync(("best-picture", "film-a"), ("best-actor", "actor-a"));
        Assert.Equal(4, await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false)));
        var first = await ResultsAsync();
        Assert.Equal(4, await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false)));
        var second = await ResultsAsync();

        Assert.Equal(
            first.Select(row => (row.UserId, row.Score, row.CorrectCount, row.PickCount, row.Rank, row.Percentile)),
            second.Select(row => (row.UserId, row.Score, row.CorrectCount, row.PickCount, row.Rank, row.Percentile)));
        Assert.Equal((4, 2, 1, 75), Row(first, players[0].Id));
        Assert.Equal((3, 1, 2, 25), Row(first, players[1].Id));
        Assert.Equal((3, 1, 2, 25), Row(first, players[2].Id));
        Assert.Equal((1, 1, 4, 0), Row(first, players[3].Id));

        var board = await LeaderboardAsync(players[1].Client, "global");
        Assert.Equal(4, board.PlayerCount);
        Assert.Equal([1, 2, 2, 4], board.Entries.Select(entry => entry.Rank));
        Assert.Equal(2, board.Me!.Rank);
        Assert.Single(board.Entries, entry => entry.IsMe);

        // A corrected winner re-scores at once.
        await SetWinnersAsync(("best-actor", "actor-b"));
        var corrected = await ResultsAsync();
        Assert.Equal((4, 2, 1, 75), Row(corrected, players[1].Id));
        Assert.Equal((3, 1, 2, 25), Row(corrected, players[0].Id));

        static (int Score, int Correct, int Rank, int Percentile) Row(
            List<AwardEventResult> rows,
            Guid userId) =>
            rows.Single(row => row.UserId == userId) is var row ? (row.Score, row.CorrectCount, row.Rank, row.Percentile) : default;
    }

    [Fact]
    public async Task ScoringNeedsEveryWinnerUnlessPartial()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        await AdminAsync(admin => admin.LockAsync(Slug));
        await SetWinnersAsync(("best-picture", "film-a"));

        await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false)));
        Assert.Equal(0, await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: true)));
    }

    [Fact]
    public async Task BotsBlocksAndPrivateProfilesOnTheLeaderboard()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (me, meId) = await MemberAsync("Me");
        var (friend, friendId) = await MemberAsync("Friend");
        var (secret, secretId) = await MemberAsync("Secret");
        var (stranger, strangerId) = await MemberAsync("Stranger");
        var (blocker, blockerId) = await MemberAsync("Blocker");
        var (bot, botId) = await MemberAsync("Bot");
        var (pending, pendingId) = await MemberAsync("Pending");

        var nominee = (await DetailAsync(me)).Categories.Single(category => category.Key == "best-picture").Nominees[0].Id;
        foreach (var client in new[] { me, friend, secret, stranger, blocker, bot, pending })
        {
            Assert.Equal(HttpStatusCode.OK, (await PickAsync(client, "best-picture", nominee)).StatusCode);
        }

        await using (var context = AwardLeagueApiFixture.CreateContext())
        {
            var now = DateTime.UtcNow;
            await context.Users.Where(user => user.Id == botId).ExecuteUpdateAsync(set => set.SetProperty(user => user.IsBot, true));
            context.UserBlocks.Add(UserBlock.Create(blockerId, meId, now));
            context.UserFollows.Add(UserFollow.Create(meId, friendId, false, now));
            context.UserFollows.Add(UserFollow.Create(meId, secretId, false, now));
            context.UserFollows.Add(UserFollow.Create(meId, pendingId, true, now));
            var privacy = await context.UserPrivacySettings.FirstOrDefaultAsync(settings => settings.UserId == secretId);
            if (privacy is null)
            {
                privacy = UserPrivacySettings.CreateDefault(secretId, now);
                context.UserPrivacySettings.Add(privacy);
            }

            privacy.IsPrivate = true;
            await context.SaveChangesAsync();
        }

        await AdminAsync(admin => admin.LockAsync(Slug));
        await SetWinnersAsync(("best-picture", "film-a"), ("best-actor", "actor-a"));
        Assert.Equal(6, await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false)));

        var global = await LeaderboardAsync(me, "global");
        Assert.Equal(6, global.PlayerCount);
        var ids = global.Entries.Where(entry => entry.User is not null).Select(entry => entry.User!.Id).ToList();
        Assert.DoesNotContain(botId, ids);
        Assert.DoesNotContain(blockerId, ids);
        Assert.Equal(5, global.Entries.Count);
        Assert.Contains(secretId, ids);

        var outsider = await LeaderboardAsync(stranger, "global");
        Assert.Single(outsider.Entries, entry => entry.User is null);
        Assert.DoesNotContain(outsider.Entries, entry => entry.User?.Id == secretId);
        Assert.Equal(6, outsider.Entries.Count);

        var following = await LeaderboardAsync(me, "following");
        Assert.Equal(
            new[] { friendId, meId, secretId }.OrderBy(id => id),
            following.Entries.Select(entry => entry.User!.Id).OrderBy(id => id));

        Assert.DoesNotContain((await LeaderboardAsync(blocker, "global")).Entries, entry => entry.User?.Id == meId);
        Assert.Equal(HttpStatusCode.BadRequest, (await me.GetAsync($"/api/awards/events/{Slug}/leaderboard?scope=everyone")).StatusCode);

        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.False(await check.AwardEventResults.AnyAsync(result => result.UserId == botId));
        _ = strangerId;
    }

    [Fact]
    public async Task ApplyIsIdempotentAndRefusesToDropAPickedNominee()
    {
        await AwardLeagueApiFixture.ResetAsync();
        var definition = Definition(DateTime.UtcNow.AddDays(10));
        var created = await ApplyAsync(definition);
        var again = await ApplyAsync(Definition(DateTime.UtcNow.AddDays(10)));
        Assert.True(created.Created);
        Assert.Equal(4 + 1, created.NomineesAdded);
        Assert.False(again.Created);
        Assert.Equal((0, 0, 0), (again.NomineesAdded, again.NomineesRemoved, again.CategoriesAdded));

        await AdminAsync(admin => admin.OpenAsync(Slug));
        var (member, _) = await MemberAsync("Ada");
        var filmB = (await DetailAsync(member)).Categories[0].Nominees.Single(nominee => nominee.DisplayName == "Film B").Id;
        await PickAsync(member, "best-picture", filmB);

        var without = Definition(DateTime.UtcNow.AddDays(10));
        without.Categories[0].Nominees.RemoveAll(nominee => nominee.Key == "film-b");
        await Assert.ThrowsAsync<ConflictException>(() => ApplyAsync(without));

        var removed = await AdminAsync(admin => admin.ApplyAsync(without, allowRemovingPicked: true));
        Assert.Equal(1, removed.NomineesRemoved);
        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.False(await check.AwardPredictions.AnyAsync());
    }

    [Fact]
    public async Task OpenRefusesThinCategoriesAndAPastLock()
    {
        await AwardLeagueApiFixture.ResetAsync();
        var past = Definition(DateTime.UtcNow.AddDays(10));
        past.PredictionsLockAtUtc = DateTime.UtcNow.AddMinutes(-5);
        await ApplyAsync(past);
        await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(admin => admin.OpenAsync(Slug)));

        var thin = Definition(DateTime.UtcNow.AddDays(10));
        thin.Categories[1].Nominees.RemoveAt(1);
        await ApplyAsync(thin);
        await Assert.ThrowsAsync<ValidationException>(() => AdminAsync(admin => admin.OpenAsync(Slug)));
    }

    [Fact]
    public async Task JobLocksPastDeadlinesAndRescoresPendingRequests()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var (member, userId) = await MemberAsync("Ada");
        await PickAsync(member, "best-picture", (await DetailAsync(member)).Categories[0].Nominees[0].Id);

        await using (var context = AwardLeagueApiFixture.CreateContext())
        {
            await context.AwardEvents.ExecuteUpdateAsync(set => set.SetProperty(row => row.PredictionsLockAtUtc, DateTime.UtcNow.AddSeconds(-1)));
        }

        var sweep = await ScoringAsync(scoring => scoring.RunDueAsync());
        Assert.Equal((1, 0), (sweep.EventsLocked, sweep.EventsScored));

        await SetWinnersAsync(("best-picture", "film-a"), ("best-actor", "actor-a"));
        await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false));

        // A request left behind (process stopped after the winners changed) is picked up by the job.
        await using (var context = AwardLeagueApiFixture.CreateContext())
        {
            await context.AwardEventResults.ExecuteDeleteAsync();
            await context.Database.ExecuteSqlRawAsync("""UPDATE award_events SET "ScoringRequestedAtUtc" = clock_timestamp()""");
        }

        Assert.Equal(1, (await ScoringAsync(scoring => scoring.RunDueAsync())).EventsScored);
        Assert.Equal(0, (await ScoringAsync(scoring => scoring.RunDueAsync())).EventsScored);
        await using var check = AwardLeagueApiFixture.CreateContext();
        Assert.Equal(1, (await check.AwardEventResults.SingleAsync(result => result.UserId == userId)).Score);
    }

    [Fact]
    public async Task AchievementsFollowPicksAndScoringWithoutBeingGrantedTwice()
    {
        await AwardLeagueApiFixture.ResetAsync();
        await OpenEventAsync();
        var players = new List<(HttpClient Client, Guid Id)>();
        for (var index = 0; index < 10; index++)
        {
            players.Add(await MemberAsync($"Player{index}"));
        }

        var (ada, bo) = (players[0], players[1]);
        var detail = await DetailAsync(ada.Client);
        Guid Nominee(string category, string name) =>
            detail.Categories.Single(row => row.Key == category).Nominees.Single(row => row.DisplayName == name).Id;

        // Read once so a cached answer would be caught by the later checks.
        Assert.False((await AchievementAsync(ada.Client, "award-ballots-1")).Achieved);
        await PickAsync(ada.Client, "best-picture", Nominee("best-picture", "Film A"));
        Assert.False((await AchievementAsync(ada.Client, "award-ballots-1")).Achieved);
        await PickAsync(ada.Client, "best-actor", Nominee("best-actor", "Actor A"));
        Assert.True((await AchievementAsync(ada.Client, "award-ballots-1")).Achieved);

        await PickAsync(bo.Client, "best-picture", Nominee("best-picture", "Film B"));
        await PickAsync(bo.Client, "best-actor", Nominee("best-actor", "Actor B"));
        foreach (var other in players.Skip(2))
        {
            await PickAsync(other.Client, "best-picture", Nominee("best-picture", "Film C"));
        }

        Assert.False((await AchievementAsync(ada.Client, "award-perfect-1")).Achieved);
        await AdminAsync(admin => admin.LockAsync(Slug));
        await SetWinnersAsync(("best-picture", "film-a"), ("best-actor", "actor-a"));
        await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false));
        await AssertRecordAsync(ada.Client, ballots: 1, winners: 2, top: 1, perfect: 1);
        await AssertRecordAsync(bo.Client, ballots: 1, winners: 0, top: 0, perfect: 0);

        await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false));
        await AssertRecordAsync(ada.Client, ballots: 1, winners: 2, top: 1, perfect: 1);

        // Corrected winners: results are replaced, so the record moves with them.
        await SetWinnersAsync(("best-picture", "film-b"), ("best-actor", "actor-b"));
        await AssertRecordAsync(ada.Client, ballots: 1, winners: 0, top: 0, perfect: 0);
        await AssertRecordAsync(bo.Client, ballots: 1, winners: 2, top: 1, perfect: 1);
        await AdminAsync(admin => admin.ScoreAsync(Slug, allowPartial: false));
        await AssertRecordAsync(bo.Client, ballots: 1, winners: 2, top: 1, perfect: 1);

        Assert.Equal(4, (await AchievementAsync(bo.Client, "award-perfect-1")).Tier);

        // The accounts the leaderboard leaves out earn nothing, even with rows already stored.
        await using (var context = AwardLeagueApiFixture.CreateContext())
        {
            await context.Users.Where(user => user.Id == bo.Id).ExecuteUpdateAsync(set => set.SetProperty(user => user.IsBot, true));
            await context.Users.Where(user => user.Id == ada.Id).ExecuteUpdateAsync(set => set.SetProperty(user => user.IsActive, false));
        }

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IAwardAchievementStatsReader>();
        Assert.Equal(AwardAchievementStats.Empty, await reader.GetStatsAsync(bo.Id));
        Assert.Equal(AwardAchievementStats.Empty, await reader.GetStatsAsync(ada.Id));
    }

    private static async Task AssertRecordAsync(HttpClient client, int ballots, int winners, int top, int perfect)
    {
        var achievements = await AchievementsAsync(client);
        Assert.Equal(
            (ballots, winners, top, perfect),
            (Value("award-ballots-1"), Value("award-winners-5"), Value("award-top-1"), Value("award-perfect-1")));
        Assert.Equal(achievements.Count, achievements.Select(item => item.Id).Distinct().Count());

        int Value(string id) => achievements.Single(item => item.Id == id).CurrentValue;
    }

    private static async Task<Achievement> AchievementAsync(HttpClient client, string id) =>
        (await AchievementsAsync(client)).Single(item => item.Id == id);

    private static async Task<List<Achievement>> AchievementsAsync(HttpClient client) =>
        (await ReadAsync<Insights>(await client.GetAsync("/api/insights/v3?timeZone=UTC"))).Achievements;

    private sealed record Insights(List<Achievement> Achievements);

    private sealed record Achievement(string Id, int CurrentValue, bool Achieved, int Tier);

    private static AwardEventDefinition Definition(DateTime ceremony, int picturePoints = 1) => new()
    {
        Slug = Slug,
        Name = "Test Awards",
        CeremonyAtUtc = ceremony,
        PredictionsLockAtUtc = ceremony.AddHours(-1),
        Categories =
        [
            new AwardCategoryDefinition
            {
                Key = "best-picture",
                Name = "Best Picture",
                Points = picturePoints,
                Nominees =
                [
                    new AwardNomineeDefinition { Key = "film-a", DisplayName = "Film A" },
                    new AwardNomineeDefinition { Key = "film-b", DisplayName = "Film B" },
                    new AwardNomineeDefinition { Key = "film-c", DisplayName = "Film C" },
                ],
            },
            new AwardCategoryDefinition
            {
                Key = "best-actor",
                Name = "Best Actor",
                Kind = AwardCategoryKinds.Person,
                Nominees =
                [
                    new AwardNomineeDefinition { Key = "actor-a", DisplayName = "Actor A", Subtitle = "Film A" },
                    new AwardNomineeDefinition { Key = "actor-b", DisplayName = "Actor B", Subtitle = "Film B" },
                ],
            },
        ],
    };

    private async Task OpenEventAsync(int picturePoints = 1)
    {
        await ApplyAsync(Definition(DateTime.UtcNow.AddDays(10), picturePoints));
        await AdminAsync(admin => admin.OpenAsync(Slug));
    }

    private Task<AwardApplyReport> ApplyAsync(AwardEventDefinition definition) =>
        AdminAsync(admin => admin.ApplyAsync(definition, allowRemovingPicked: false));

    private Task<AwardWinnersReport> SetWinnersAsync(params (string Category, string Nominee)[] winners) =>
        AdminAsync(admin => admin.SetWinnersAsync(new AwardWinnersDefinition
        {
            Slug = Slug,
            Categories = winners.Select(winner => new AwardCategoryWinners { Key = winner.Category, Nominees = [winner.Nominee] }).ToList(),
        }));

    private async Task AdminAsync(Func<IAwardEventAdminService, Task> action)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>());
    }

    private async Task<T> AdminAsync<T>(Func<IAwardEventAdminService, Task<T>> action)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>());
    }

    private async Task<T> ScoringAsync<T>(Func<IAwardScoringService, Task<T>> action)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAwardScoringService>());
    }

    private static async Task<List<AwardEventResult>> ResultsAsync()
    {
        await using var context = AwardLeagueApiFixture.CreateContext();
        return await context.AwardEventResults.AsNoTracking().OrderBy(row => row.UserId).ToListAsync();
    }

    private async Task<(HttpClient Client, Guid UserId)> MemberAsync(string name)
    {
        var client = fixture.Factory.CreateClient();
        var accessToken = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, $"awards-{Guid.NewGuid():N}@example.com", name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        await using var context = AwardLeagueApiFixture.CreateContext();
        var userId = await context.Users.Where(user => user.DisplayName == name).OrderByDescending(user => user.CreatedAt)
            .Select(user => user.Id).FirstAsync();
        return (client, userId);
    }

    private static Task<HttpResponseMessage> PickAsync(HttpClient client, string category, Guid nomineeId) =>
        client.PutAsJsonAsync($"/api/awards/events/{Slug}/predictions/{category}", new { nomineeId });

    private static async Task<Detail> DetailAsync(HttpClient client) =>
        await ReadAsync<Detail>(await client.GetAsync($"/api/awards/events/{Slug}"));

    private static async Task<Leaderboard> LeaderboardAsync(HttpClient client, string scope) =>
        await ReadAsync<Leaderboard>(await client.GetAsync($"/api/awards/events/{Slug}/leaderboard?scope={scope}"));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private sealed record EventSummary(string Slug, string Status, int CategoryCount, int MyPickCount);

    private sealed record Detail(string Slug, string Status, List<Category> Categories, MyResult? MyResult);

    private sealed record Category(string Key, int Points, Guid? MyNomineeId, int? TotalPicks, List<Nominee> Nominees);

    private sealed record Nominee(Guid Id, string DisplayName, bool? IsWinner, int? PickCount);

    private sealed record MyResult(int Score, int CorrectCount, int Rank, int Percentile, int PlayerCount);

    private sealed record Leaderboard(string Scope, string Status, int PlayerCount, List<Entry> Entries, MyResult? Me);

    private sealed record Entry(int Rank, int Score, bool IsMe, EntryUser? User);

    private sealed record EntryUser(Guid Id, string DisplayName);
}
