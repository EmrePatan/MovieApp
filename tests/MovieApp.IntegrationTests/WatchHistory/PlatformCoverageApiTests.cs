using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchHistory;

[Collection("WatchHistoryApi")]
public sealed class PlatformCoverageApiTests(WatchHistoryApiFixture fixture)
{
    private const int Netflix = 8;
    private const int DisneyPlus = 337;
    private const int PrimeVideo = 119;

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task CountsCheckedTitlesPerPlatformAndWhatPausingOneWouldLose()
    {
        await fixture.ResetAsync();
        var email = await SignInAsync();
        await SavePlatformsAsync([Netflix, DisneyPlus], "tr");

        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userId = await context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
            var main = Watchlist.Create(userId, "Main", now);
            var second = Watchlist.Create(userId, "Second", now);
            context.Watchlists.AddRange(main, second);

            var netflixOnly = AddMovie(context, main, "Netflix only");
            var both = AddMovie(context, main, "Both");
            var disneyOnly = AddMovie(context, main, "Disney only");
            var primeOnly = AddMovie(context, main, "Prime only");
            var nowhere = AddMovie(context, main, "Nowhere");
            var notChecked = AddMovie(context, main, "Not checked yet");
            var watched = AddMovie(context, main, "Already watched");
            context.WatchlistItems.Add(WatchlistItem.CreateForMovie(second.Id, netflixOnly.Id, now));
            context.WatchedMovies.Add(WatchedMovie.Create(userId, watched.Id, now));

            var show = new TvShow { Id = Guid.NewGuid(), Title = "Show", TmdbId = 920001, CreatedAt = now, UpdatedAt = now };
            context.TvShows.Add(show);
            context.WatchlistItems.Add(WatchlistItem.CreateForTvShow(main.Id, show.Id, now));

            AddSnapshot(context, netflixOnly.Id, null, "TR", [Netflix], now.AddDays(-4));
            AddSnapshot(context, both.Id, null, "TR", [DisneyPlus, Netflix], now);
            AddSnapshot(context, disneyOnly.Id, null, "TR", [DisneyPlus], now);
            AddSnapshot(context, primeOnly.Id, null, "TR", [PrimeVideo], now);
            AddSnapshot(context, nowhere.Id, null, "TR", [], now);
            AddSnapshot(context, watched.Id, null, "TR", [Netflix], now);
            AddSnapshot(context, null, show.Id, "TR", [Netflix], now);
            // Another region's catalog must not count.
            AddSnapshot(context, notChecked.Id, null, "US", [Netflix], now);
            await context.SaveChangesAsync();
        }

        var coverage = await GetCoverageAsync();

        Assert.Equal("TR", coverage.Region);
        Assert.Equal(7, coverage.TotalTitles);
        Assert.Equal(6, coverage.CheckedTitles);
        Assert.Equal(4, coverage.OnYourPlatformsTitles);
        Assert.Equal(1, coverage.OnOtherPlatformsOnlyTitles);
        Assert.Equal(1, coverage.NotStreamingTitles);
        Assert.True(coverage.IsStale);
        Assert.NotNull(coverage.OldestCheckedAtUtc);
        Assert.True(now - coverage.OldestCheckedAtUtc!.Value > TimeSpan.FromDays(3));

        Assert.Collection(
            coverage.Providers,
            netflix => Assert.Equal(new PlatformCoverageProviderResult(Netflix, 3, 2), netflix),
            disney => Assert.Equal(new PlatformCoverageProviderResult(DisneyPlus, 2, 1), disney));
    }

    [Fact]
    public async Task FreshSnapshotsAreNotStaleAndAnotherUsersListIsIgnored()
    {
        await fixture.ResetAsync();
        var otherEmail = await SignInAsync();
        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var otherId = await context.Users.Where(user => user.Email == otherEmail).Select(user => user.Id).SingleAsync();
            var list = Watchlist.Create(otherId, "Theirs", now);
            context.Watchlists.Add(list);
            var movie = AddMovie(context, list, "Their movie");
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now);
            await context.SaveChangesAsync();
        }

        var email = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userId = await context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
            var list = Watchlist.Create(userId, "Mine", now);
            context.Watchlists.Add(list);
            var movie = AddMovie(context, list, "My movie");
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now.AddHours(-30));
            await context.SaveChangesAsync();
        }

        var coverage = await GetCoverageAsync();

        Assert.Equal(1, coverage.TotalTitles);
        Assert.Equal(1, coverage.CheckedTitles);
        Assert.False(coverage.IsStale);
        Assert.Equal(new PlatformCoverageProviderResult(Netflix, 1, 1), Assert.Single(coverage.Providers));
    }

    [Fact]
    public async Task WithoutARegionNothingIsCountedAsChecked()
    {
        await fixture.ResetAsync();
        var email = await SignInAsync();
        (await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds = new[] { Netflix } }))
            .EnsureSuccessStatusCode();
        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userId = await context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
            var list = Watchlist.Create(userId, "Main", now);
            context.Watchlists.Add(list);
            var movie = AddMovie(context, list, "Movie");
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now);
            await context.SaveChangesAsync();
        }

        var coverage = await GetCoverageAsync();

        Assert.Null(coverage.Region);
        Assert.Equal(1, coverage.TotalTitles);
        Assert.Equal(0, coverage.CheckedTitles);
        Assert.Null(coverage.OldestCheckedAtUtc);
        Assert.Equal(new PlatformCoverageProviderResult(Netflix, 0, 0), Assert.Single(coverage.Providers));
    }

    [Fact]
    public async Task AnonymousRequestIsRejected()
    {
        var response = await fixture.Factory.CreateClient().GetAsync("/api/watch-platforms/coverage");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<string> SignInAsync()
    {
        var email = $"coverage-{Guid.NewGuid():N}@example.com";
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client, fixture.Factory.Services, email);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return email;
    }

    private async Task SavePlatformsAsync(int[] providerIds, string region) =>
        (await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds, region })).EnsureSuccessStatusCode();

    private async Task<PlatformCoverageResult> GetCoverageAsync()
    {
        var response = await _client.GetAsync("/api/watch-platforms/coverage");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlatformCoverageResult>())!;
    }

    private static int _nextTmdbId = 930000;

    private static Movie AddMovie(ApplicationDbContext context, Watchlist list, string title)
    {
        var now = DateTime.UtcNow;
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            Title = title,
            TmdbId = Interlocked.Increment(ref _nextTmdbId),
            CreatedAt = now,
            UpdatedAt = now,
        };
        context.Movies.Add(movie);
        context.WatchlistItems.Add(WatchlistItem.CreateForMovie(list.Id, movie.Id, now));
        return movie;
    }

    private static void AddSnapshot(
        ApplicationDbContext context, Guid? movieId, Guid? tvShowId, string region, int[] providerIds, DateTime checkedAt) =>
        context.WatchAvailabilitySnapshots.Add(new WatchAvailabilitySnapshot
        {
            Id = Guid.NewGuid(),
            MovieId = movieId,
            TvShowId = tvShowId,
            Region = region,
            ProviderIds = [.. providerIds],
            CheckedAtUtc = checkedAt,
        });
}
