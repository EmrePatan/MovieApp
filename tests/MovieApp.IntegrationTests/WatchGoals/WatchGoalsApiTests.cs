using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchGoals;

public sealed class WatchGoalsApiFixture : IAsyncLifetime
{
    internal const string DatabaseName = "movieapp_watch_goals_integration_tests";

    public WatchGoalsWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public static async Task ResetAsync()
    {
        await using var context = CreateContext();
        await context.Users.ExecuteDeleteAsync();
        await context.TvShows.ExecuteDeleteAsync();
        await context.Movies.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        Factory.Dispose();
    }

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString(DatabaseName))
            .Options);
}

public sealed class WatchGoalsWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var connectionString = IntegrationTestDatabase.GetConnectionString(WatchGoalsApiFixture.DatabaseName);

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

public sealed class WatchGoalsApiTests(WatchGoalsApiFixture fixture) : IClassFixture<WatchGoalsApiFixture>
{
    private const string Istanbul = "Europe/Istanbul";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // The local year in Istanbul right now; the API decides "this year" the same way.
    private static int ThisYear =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(Istanbul)).Year;

    [Fact]
    public async Task RequiresAuthentication()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/watch-goals/{ThisYear}?timeZone={Istanbul}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/api/watch-goals/{ThisYear}?timeZone={Istanbul}", new { movieTarget = 10 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/api/watch-goals/{ThisYear}")).StatusCode);
    }

    [Fact]
    public async Task RejectsInvalidYearsTargetsAndTimeZones()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (client, _) = await MemberAsync("Validator");
        var year = ThisYear;

        async Task<HttpStatusCode> Put(int y, object body, string? tz = Istanbul) =>
            (await client.PutAsJsonAsync(tz is null ? $"/api/watch-goals/{y}" : $"/api/watch-goals/{y}?timeZone={tz}", body)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Put(year + 2, new { movieTarget = 10 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year - 2, new { movieTarget = 10 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 0 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 1001 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 10, showTarget = 0 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 10, showTarget = 201 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 10 }, tz: null));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(year, new { movieTarget = 10 }, tz: "Mars/Olympus"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/watch-goals/{year + 2}?timeZone={Istanbul}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, await Put(year + 1, new { movieTarget = 1000, showTarget = 200 }));
        Assert.Equal(HttpStatusCode.OK, await Put(year - 1, new { movieTarget = 1 }));
        Assert.Equal(2, await CountGoalsAsync());
    }

    [Fact]
    public async Task SavingTwiceAndConcurrentlyKeepsOneRowWithTheLastValues()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (client, userId) = await MemberAsync("Saver");
        var url = $"/api/watch-goals/{ThisYear}?timeZone={Istanbul}";

        var first = await ReadAsync<GoalResponse>(await client.PutAsJsonAsync(url, new { movieTarget = 50, showTarget = 5 }));
        Assert.Equal(50, first.Goal!.MovieTarget);
        Assert.Equal(5, first.Goal.ShowTarget);

        var second = await ReadAsync<GoalResponse>(await client.PutAsJsonAsync(url, new { movieTarget = 80 }));
        Assert.Equal(80, second.Goal!.MovieTarget);
        Assert.Null(second.Goal.ShowTarget);

        var responses = await Task.WhenAll(Enumerable.Range(1, 6)
            .Select(i => client.PutAsJsonAsync(url, new { movieTarget = 100 + i })));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var goal = await context.UserWatchGoals.SingleAsync(row => row.UserId == userId);
        Assert.InRange(goal.MovieTarget, 101, 106);
    }

    [Fact]
    public async Task DeleteRemovesTheGoalAndIsSafeToRepeat()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (client, _) = await MemberAsync("Deleter");
        var year = ThisYear;
        await ReadAsync<GoalResponse>(await client.PutAsJsonAsync($"/api/watch-goals/{year}?timeZone={Istanbul}", new { movieTarget = 12 }));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/watch-goals/{year}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/watch-goals/{year}")).StatusCode);

        var after = await ReadAsync<GoalResponse>(await client.GetAsync($"/api/watch-goals/{year}?timeZone={Istanbul}"));
        Assert.Null(after.Goal);
        Assert.Equal(0, await CountGoalsAsync());
    }

    [Fact]
    public async Task GoalsAreOwnedByTheirUser()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (owner, _) = await MemberAsync("Owner");
        var (other, _) = await MemberAsync("Other");
        var year = ThisYear;
        await ReadAsync<GoalResponse>(await owner.PutAsJsonAsync($"/api/watch-goals/{year}?timeZone={Istanbul}", new { movieTarget = 30 }));

        var seenByOther = await ReadAsync<GoalResponse>(await other.GetAsync($"/api/watch-goals/{year}?timeZone={Istanbul}"));
        Assert.Null(seenByOther.Goal);
        Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync($"/api/watch-goals/{year}")).StatusCode);
        Assert.Equal(1, await CountGoalsAsync());
    }

    [Fact]
    public async Task MovieProgressUsesTheLocalYearAndSkipsUnknownDates()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (client, userId) = await MemberAsync("Watcher");
        var year = ThisYear - 1; // a full past year, so "now" never interferes

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // 22:30 UTC on Dec 31 is already Jan 1 in Istanbul (UTC+3).
            await AddMovieWatchAsync(context, userId, new DateTime(year - 1, 12, 31, 22, 30, 0, DateTimeKind.Utc), WatchDatePrecision.Exact);
            await AddMovieWatchAsync(context, userId, new DateTime(year, 3, 10, 12, 0, 0, DateTimeKind.Utc), WatchDatePrecision.Day);
            await AddMovieWatchAsync(context, userId, new DateTime(year, 3, 20, 12, 0, 0, DateTimeKind.Utc), WatchDatePrecision.Exact);
            // Year-only dates are stored on July 1 at noon.
            await AddMovieWatchAsync(context, userId, new DateTime(year, 7, 1, 12, 0, 0, DateTimeKind.Utc), WatchDatePrecision.Year);
            // An import without a date: never credited to a year.
            await AddMovieWatchAsync(context, userId, new DateTime(year, 5, 5, 12, 0, 0, DateTimeKind.Utc), WatchDatePrecision.Unknown);
            // 22:30 UTC on Dec 31 of this year belongs to next year in Istanbul.
            await AddMovieWatchAsync(context, userId, new DateTime(year, 12, 31, 22, 30, 0, DateTimeKind.Utc), WatchDatePrecision.Exact);
        }

        var istanbul = await ReadAsync<GoalResponse>(await client.GetAsync($"/api/watch-goals/{year}?timeZone={Istanbul}"));
        Assert.Equal(4, istanbul.Progress.MoviesWatched);
        Assert.Equal(1, istanbul.Progress.YearOnlyMovies);
        Assert.Equal(12, istanbul.Progress.MoviesByMonth.Count);
        Assert.Equal(1, istanbul.Progress.MoviesByMonth[0]);
        Assert.Equal(2, istanbul.Progress.MoviesByMonth[2]);
        Assert.Equal(0, istanbul.Progress.MoviesByMonth[11]);
        Assert.Null(istanbul.Goal);

        var utc = await ReadAsync<GoalResponse>(await client.GetAsync($"/api/watch-goals/{year}?timeZone=UTC"));
        Assert.Equal(4, utc.Progress.MoviesWatched);
        Assert.Equal(0, utc.Progress.MoviesByMonth[0]);
        Assert.Equal(1, utc.Progress.MoviesByMonth[11]);
    }

    [Fact]
    public async Task ShowsCountOnlyWhenConcludedFullyWatchedAndFinishedOnAKnownDateInTheYear()
    {
        await WatchGoalsApiFixture.ResetAsync();
        var (client, userId) = await MemberAsync("Binger");
        var year = ThisYear - 1;
        var inYear = new DateTime(year, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Counts: ended, both episodes watched, last watch dated in the year.
            await AddShowAsync(context, userId, TvShowStatus.Ended, [(inYear.AddDays(-3), WatchDatePrecision.Day), (inYear, WatchDatePrecision.Exact)]);
            // Not finished: one of two episodes watched.
            await AddShowAsync(context, userId, TvShowStatus.Ended, [(inYear, WatchDatePrecision.Exact), null]);
            // Caught up but still airing: not "finished".
            await AddShowAsync(context, userId, TvShowStatus.ReturningSeries, [(inYear, WatchDatePrecision.Exact), (inYear, WatchDatePrecision.Exact)]);
            // Finished, but the last watch has no known date.
            await AddShowAsync(context, userId, TvShowStatus.Ended, [(inYear, WatchDatePrecision.Day), (inYear.AddDays(1), WatchDatePrecision.Unknown)]);
            // Finished in the year before.
            await AddShowAsync(context, userId, TvShowStatus.Ended, [(inYear.AddYears(-1), WatchDatePrecision.Day), (inYear.AddYears(-1), WatchDatePrecision.Day)]);
        }

        var result = await ReadAsync<GoalResponse>(await client.GetAsync($"/api/watch-goals/{year}?timeZone={Istanbul}"));
        Assert.Equal(1, result.Progress.ShowsCompleted);
        var previous = await ReadAsync<GoalResponse>(await client.GetAsync($"/api/watch-goals/{year - 1}?timeZone={Istanbul}"));
        Assert.Equal(1, previous.Progress.ShowsCompleted);
    }

    private static async Task AddMovieWatchAsync(
        ApplicationDbContext context,
        Guid userId,
        DateTime watchedAtUtc,
        WatchDatePrecision precision)
    {
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            TmdbId = Random.Shared.Next(1_000_000, 9_000_000),
            Title = "Goal movie",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        context.Movies.Add(movie);
        var watch = WatchedMovie.Create(userId, movie.Id, DateTime.UtcNow);
        watch.SetWatchedDate(watchedAtUtc, precision, DateTime.UtcNow);
        context.WatchedMovies.Add(watch);
        await context.SaveChangesAsync();
    }

    /// <summary>One regular season; a null entry is an episode the user has not watched.</summary>
    private static async Task AddShowAsync(
        ApplicationDbContext context,
        Guid userId,
        TvShowStatus status,
        (DateTime At, WatchDatePrecision Precision)?[] episodes)
    {
        var now = DateTime.UtcNow;
        var show = new TvShow
        {
            Id = Guid.NewGuid(),
            TmdbId = Random.Shared.Next(1_000_000, 9_000_000),
            Title = "Goal show",
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var season = new Season { Id = Guid.NewGuid(), TvShowId = show.Id, SeasonNumber = 1, CreatedAt = now, UpdatedAt = now };
        context.TvShows.Add(show);
        context.Seasons.Add(season);
        for (var i = 0; i < episodes.Length; i++)
        {
            var episode = new Episode { Id = Guid.NewGuid(), SeasonId = season.Id, EpisodeNumber = i + 1, CreatedAt = now, UpdatedAt = now };
            context.Episodes.Add(episode);
            if (episodes[i] is { } watched)
            {
                var row = WatchedEpisode.Create(userId, episode.Id, now);
                row.SetWatchedDate(watched.At, watched.Precision, now);
                context.WatchedEpisodes.Add(row);
            }
        }

        await context.SaveChangesAsync();
    }

    private async Task<int> CountGoalsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.UserWatchGoals.CountAsync();
    }

    private async Task<(HttpClient Client, Guid UserId)> MemberAsync(string name)
    {
        var client = fixture.Factory.CreateClient();
        var accessToken = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, $"goals-{Guid.NewGuid():N}@example.com", name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = await context.Users.Where(user => user.DisplayName == name).OrderByDescending(user => user.CreatedAt)
            .Select(user => user.Id).FirstAsync();
        return (client, userId);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private sealed record GoalResponse(int Year, GoalTargets? Goal, GoalProgress Progress);

    private sealed record GoalTargets(int MovieTarget, int? ShowTarget, DateTime UpdatedAtUtc);

    private sealed record GoalProgress(int MoviesWatched, List<int> MoviesByMonth, int YearOnlyMovies, int ShowsCompleted);
}
