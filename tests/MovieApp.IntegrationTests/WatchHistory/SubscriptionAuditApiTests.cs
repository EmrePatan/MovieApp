using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Models.WatchProviders;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Preferences;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchHistory;

[Collection("WatchHistoryApi")]
public sealed class SubscriptionAuditApiTests(WatchHistoryApiFixture fixture)
{
    private const int Netflix = 8;
    private const int DisneyPlus = 337;
    private const int PrimeVideo = 119;

    private static int _nextTmdbId = 940000;

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task CountsRecentWatchingWatchlistAndLeavingPerPlatform()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        await SavePlatformsAsync([Netflix, DisneyPlus], "TR");
        var now = DateTime.UtcNow;

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Recent watching: two on Netflix (one also on Disney+), a show on Disney+, one unchecked.
            var netflixWatched = AddMovie(context, "Watched on Netflix");
            var bothWatched = AddMovie(context, "Watched, on both");
            var uncheckedWatched = AddMovie(context, "Watched, not checked");
            AddWatched(context, userId, netflixWatched, now.AddDays(-3), WatchDatePrecision.Exact);
            AddWatched(context, userId, bothWatched, now.AddDays(-40), WatchDatePrecision.Day);
            AddWatched(context, userId, uncheckedWatched, now.AddDays(-1), WatchDatePrecision.Exact);
            AddSnapshot(context, netflixWatched.Id, null, "TR", [Netflix], now);
            AddSnapshot(context, bothWatched.Id, null, "TR", [Netflix, DisneyPlus], now);
            var show = AddShowWithWatchedEpisode(context, userId, "Show", now.AddDays(-10));
            AddWatchedEpisodeAgain(context, userId, show, now.AddDays(-9));
            AddSnapshot(context, null, show.Id, "TR", [DisneyPlus], now);

            // Not "lately": a year-only date, an unknown date, and an old exact date.
            var yearOnly = AddMovie(context, "Year only");
            var unknown = AddMovie(context, "Unknown date");
            var old = AddMovie(context, "Old");
            AddWatched(context, userId, yearOnly, now.AddDays(-5), WatchDatePrecision.Year);
            AddWatched(context, userId, unknown, now.AddDays(-5), WatchDatePrecision.Unknown);
            AddWatched(context, userId, old, now.AddDays(-120), WatchDatePrecision.Exact);
            AddSnapshot(context, yearOnly.Id, null, "TR", [Netflix], now);
            AddSnapshot(context, unknown.Id, null, "TR", [Netflix], now);
            AddSnapshot(context, old.Id, null, "TR", [Netflix], now);

            // Watchlist: four Netflix-only titles, one Disney-only, one on both.
            var list = Watchlist.Create(userId, "Main", now);
            context.Watchlists.Add(list);
            var listed = Enumerable.Range(1, 4)
                .Select(index => AddListedMovie(context, list, $"Netflix only {index}"))
                .ToList();
            var disneyListed = AddListedMovie(context, list, "Disney only");
            var bothListed = AddListedMovie(context, list, "On both");
            foreach (var movie in listed)
            {
                AddSnapshot(context, movie.Id, null, "TR", [Netflix], now);
            }

            AddSnapshot(context, disneyListed.Id, null, "TR", [DisneyPlus], now);
            AddSnapshot(context, bothListed.Id, null, "TR", [Netflix, DisneyPlus, PrimeVideo], now);

            // Leaving Netflix: four listed titles. Leaving Prime is not one of the user's platforms.
            context.StreamingLeavingRegions.Add(new StreamingLeavingRegion
            {
                Region = "TR",
                LastSuccessAtUtc = now.AddHours(-2),
                IsComplete = true,
            });
            AddLeaving(context, "TR", "netflix", listed[0], now.AddDays(9));
            AddLeaving(context, "TR", "netflix", listed[1], now.AddDays(2));
            AddLeaving(context, "TR", "netflix", listed[2], now.AddDays(5));
            AddLeaving(context, "TR", "netflix", bothListed, now.AddDays(3));
            AddLeaving(context, "TR", "prime", bothListed, now.AddDays(1));
            // Ignored: already gone, not on the list, another region.
            AddLeaving(context, "TR", "netflix", listed[3], now.AddDays(-1));
            AddLeaving(context, "TR", "netflix", netflixWatched, now.AddDays(4));
            AddLeaving(context, "US", "disney", disneyListed, now.AddDays(4));
            await context.SaveChangesAsync();
        }

        var audit = await GetAuditAsync("Europe/Istanbul");

        Assert.Equal("TR", audit.Region);
        Assert.Equal("Europe/Istanbul", audit.TimeZone);
        Assert.Equal(90, audit.WindowDays);
        Assert.Equal(4, audit.RecentWatchedTitles);
        Assert.Equal(3, audit.RecentCheckedTitles);
        Assert.Equal(6, audit.WatchlistTitles);
        Assert.Equal(6, audit.WatchlistCheckedTitles);
        Assert.False(audit.IsStale);
        Assert.True(audit.HasLeavingData);
        Assert.NotNull(audit.LeavingCheckedAtUtc);

        Assert.Equal(2, audit.Providers.Count);
        var netflix = audit.Providers.Single(provider => provider.ProviderId == Netflix);
        var disney = audit.Providers.Single(provider => provider.ProviderId == DisneyPlus);

        Assert.Equal(2, netflix.RecentWatchedCount);
        Assert.Equal(5, netflix.WatchlistTitleCount);
        Assert.Equal(4, netflix.ExclusiveTitleCount);
        Assert.Equal(4, netflix.LeavingSoonCount);
        Assert.Equal(
            ["Netflix only 2", "On both", "Netflix only 3"],
            netflix.LeavingSoon.Select(title => title.Title));
        Assert.All(netflix.LeavingSoon, title => Assert.Equal("movie", title.MediaType));
        Assert.True(netflix.LeavingSoon[0].LeavesAtUtc < netflix.LeavingSoon[1].LeavesAtUtc);

        Assert.Equal(2, disney.RecentWatchedCount);
        Assert.Equal(2, disney.WatchlistTitleCount);
        Assert.Equal(1, disney.ExclusiveTitleCount);
        Assert.Equal(0, disney.LeavingSoonCount);
        Assert.Empty(disney.LeavingSoon);
    }

    [Fact]
    public async Task TheWindowIsNinetyDaysInTheUsersTimeZone()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        var now = DateTime.UtcNow;
        // UTC+14 most of the year: the local day differs from the UTC day for many hours.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        var firstDay = today.AddDays(-89);
        DateTime LocalToUtc(DateOnly day, int hour, int minute) =>
            TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), zone);

        var insideAt = LocalToUtc(firstDay, 0, 30);
        var outsideAt = LocalToUtc(firstDay.AddDays(-1), 23, 30);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var inside = AddMovie(context, "First day of the window");
            var outside = AddMovie(context, "Day before the window");
            AddWatched(context, userId, inside, insideAt, WatchDatePrecision.Exact);
            AddWatched(context, userId, outside, outsideAt, WatchDatePrecision.Exact);
            AddSnapshot(context, inside.Id, null, "TR", [Netflix], now);
            AddSnapshot(context, outside.Id, null, "TR", [Netflix], now);
            await context.SaveChangesAsync();
        }

        var local = await GetAuditAsync("Pacific/Kiritimati");
        Assert.Equal("Pacific/Kiritimati", local.TimeZone);
        Assert.Equal(1, local.RecentWatchedTitles);
        Assert.Equal(1, local.RecentCheckedTitles);
        Assert.Equal(1, Assert.Single(local.Providers).RecentWatchedCount);

        // Without a time zone the same watches are judged by their UTC day.
        var utcFirstDay = DateOnly.FromDateTime(now).AddDays(-89);
        var expectedUtc = new[] { insideAt, outsideAt }.Count(at => DateOnly.FromDateTime(at) >= utcFirstDay);
        var utc = await GetAuditAsync(null);
        Assert.Equal("UTC", utc.TimeZone);
        Assert.Equal(expectedUtc, utc.RecentWatchedTitles);

        var invalid = await _client.GetAsync("/api/watch-platforms/audit?timeZone=Not%2FAZone");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task WithoutPlatformsOrRegionTheAuditIsEmpty()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var movie = AddMovie(context, "Watched");
            AddWatched(context, userId, movie, now.AddDays(-2), WatchDatePrecision.Exact);
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now);
            await context.SaveChangesAsync();
        }

        var none = await GetAuditAsync("Europe/Istanbul");
        Assert.Null(none.Region);
        Assert.Empty(none.Providers);
        Assert.Equal(0, none.RecentCheckedTitles);
        Assert.Null(none.OldestCheckedAtUtc);
        Assert.False(none.HasLeavingData);

        (await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds = new[] { Netflix } }))
            .EnsureSuccessStatusCode();
        var noRegion = await GetAuditAsync("Europe/Istanbul");
        Assert.Null(noRegion.Region);
        Assert.Equal(1, noRegion.RecentWatchedTitles);
        Assert.Equal(0, noRegion.RecentCheckedTitles);
        Assert.False(noRegion.IsStale);
        var provider = Assert.Single(noRegion.Providers);
        Assert.Equal(Netflix, provider.ProviderId);
        Assert.Equal(0, provider.RecentWatchedCount);
        Assert.Equal(0, provider.WatchlistTitleCount);
    }

    [Fact]
    public async Task ARegionWithoutLeavingDataReportsNone()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var list = Watchlist.Create(userId, "Main", now);
            context.Watchlists.Add(list);
            var movie = AddListedMovie(context, list, "Listed");
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now);
            // Data for another region, and a stray TR row without a fetch record, are not used.
            context.StreamingLeavingRegions.Add(new StreamingLeavingRegion
            {
                Region = "US",
                LastSuccessAtUtc = now,
                IsComplete = true,
            });
            AddLeaving(context, "US", "netflix", movie, now.AddDays(3));
            AddLeaving(context, "TR", "netflix", movie, now.AddDays(3));
            await context.SaveChangesAsync();
        }

        var audit = await GetAuditAsync("Europe/Istanbul");

        Assert.False(audit.HasLeavingData);
        Assert.Null(audit.LeavingCheckedAtUtc);
        var netflix = Assert.Single(audit.Providers);
        Assert.Equal(1, netflix.WatchlistTitleCount);
        Assert.Equal(0, netflix.LeavingSoonCount);
        Assert.Empty(netflix.LeavingSoon);
    }

    [Fact]
    public async Task AnOldSnapshotOfARecentTitleMarksTheAuditStale()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var movie = AddMovie(context, "Watched");
            AddWatched(context, userId, movie, now.AddDays(-2), WatchDatePrecision.Exact);
            AddSnapshot(context, movie.Id, null, "TR", [Netflix], now.AddDays(-4));
            await context.SaveChangesAsync();
        }

        var stale = await GetAuditAsync("Europe/Istanbul");
        Assert.True(stale.IsStale);
        Assert.Equal(0, stale.WatchlistTitles);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.WatchAvailabilitySnapshots.ExecuteUpdateAsync(update =>
                update.SetProperty(snapshot => snapshot.CheckedAtUtc, now.AddHours(-30)));
        }

        var fresh = await GetAuditAsync("Europe/Istanbul");
        Assert.False(fresh.IsStale);
        Assert.Equal(1, Assert.Single(fresh.Providers).RecentWatchedCount);
    }

    [Fact]
    public async Task RecentlyWatchedTitlesAreCheckedButNeverNotified()
    {
        await fixture.ResetAsync();
        var userId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        var now = DateTime.UtcNow;
        Guid movieId;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var recent = AddMovie(context, "Watched lately");
            var yearOnly = AddMovie(context, "Year only");
            var old = AddMovie(context, "Watched long ago");
            AddWatched(context, userId, recent, now.AddDays(-5), WatchDatePrecision.Day);
            AddWatched(context, userId, yearOnly, now.AddDays(-5), WatchDatePrecision.Year);
            AddWatched(context, userId, old, now.AddDays(-100), WatchDatePrecision.Exact);
            movieId = recent.Id;
            await context.SaveChangesAsync();
        }

        var providers = new StubWatchProviders();
        var baseline = await RunJobAsync(providers);
        providers.Offers = [Offer(Netflix, "Netflix")];
        var arrival = await RunJobAsync(providers);

        // Only the recent title with a known day is tracked, and its arrival stays silent.
        Assert.Equal((1, 0), baseline);
        Assert.Equal((1, 0), arrival);
        Assert.Equal([movieId], providers.CheckedTmdbIds.Distinct().Select(MovieIdForTmdb));

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var snapshot = await context.WatchAvailabilitySnapshots.SingleAsync();
            Assert.Equal(movieId, snapshot.MovieId);
            Assert.Equal([Netflix], snapshot.ProviderIds);
            Assert.Equal(0, await context.UserReleaseNotifications.CountAsync());
        }

        var audit = await GetAuditAsync("Europe/Istanbul");
        Assert.Equal(1, Assert.Single(audit.Providers).RecentWatchedCount);

        Guid MovieIdForTmdb(int tmdbId)
        {
            using var scope = fixture.Factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return context.Movies.Single(movie => movie.TmdbId == tmdbId).Id;
        }
    }

    [Fact]
    public async Task AWatchlistedTitleStillNotifiesWhenItWasAlsoWatchedByAnother()
    {
        await fixture.ResetAsync();
        var now = DateTime.UtcNow;
        Movie movie;
        var watcherId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            movie = AddMovie(context, "Shared title");
            AddWatched(context, watcherId, movie, now.AddDays(-1), WatchDatePrecision.Exact);
            await context.SaveChangesAsync();
        }

        var listerId = await SignInAsync();
        await SavePlatformsAsync([Netflix], "TR");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var list = Watchlist.Create(listerId, "Main", now);
            context.Watchlists.Add(list);
            context.WatchlistItems.Add(WatchlistItem.CreateForMovie(list.Id, movie.Id, now));
            await context.SaveChangesAsync();
        }

        var providers = new StubWatchProviders();
        Assert.Equal((1, 0), await RunJobAsync(providers));
        providers.Offers = [Offer(Netflix, "Netflix")];
        Assert.Equal((1, 1), await RunJobAsync(providers));

        using var check = fixture.Factory.Services.CreateScope();
        var checkContext = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var notification = await checkContext.UserReleaseNotifications.SingleAsync();
        Assert.Equal(listerId, notification.UserId);
    }

    [Fact]
    public async Task AnonymousRequestIsRejected()
    {
        var response = await fixture.Factory.CreateClient().GetAsync("/api/watch-platforms/audit");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<Guid> SignInAsync()
    {
        var email = $"audit-{Guid.NewGuid():N}@example.com";
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client, fixture.Factory.Services, email);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
    }

    private async Task SavePlatformsAsync(int[] providerIds, string region) =>
        (await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds, region })).EnsureSuccessStatusCode();

    private async Task<SubscriptionAuditResult> GetAuditAsync(string? timeZone)
    {
        var url = timeZone is null
            ? "/api/watch-platforms/audit"
            : $"/api/watch-platforms/audit?timeZone={Uri.EscapeDataString(timeZone)}";
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SubscriptionAuditResult>())!;
    }

    /// <summary>One job run, with every snapshot made due again first.</summary>
    private async Task<(int Checked, int Created)> RunJobAsync(IWatchProviderService providers)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.WatchAvailabilitySnapshots.ExecuteUpdateAsync(update =>
            update.SetProperty(snapshot => snapshot.CheckedAtUtc, DateTime.UtcNow.AddDays(-2)));

        var service = new WatchlistAvailabilityService(
            context, providers, NullLogger<WatchlistAvailabilityService>.Instance);
        var result = await service.RunAsync(10);
        Assert.Equal(0, result.Failed);
        return (result.Checked, result.NotificationsCreated);
    }

    private static WatchProviderResult Offer(int id, string name) =>
        new(id, name, null, 1, [WatchProviderAvailabilityType.Flatrate], null);

    private static Movie AddMovie(ApplicationDbContext context, string title)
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
        return movie;
    }

    private static Movie AddListedMovie(ApplicationDbContext context, Watchlist list, string title)
    {
        var movie = AddMovie(context, title);
        context.WatchlistItems.Add(WatchlistItem.CreateForMovie(list.Id, movie.Id, DateTime.UtcNow));
        return movie;
    }

    private static void AddWatched(
        ApplicationDbContext context, Guid userId, Movie movie, DateTime watchedAtUtc, WatchDatePrecision precision)
    {
        var watched = WatchedMovie.Create(userId, movie.Id, DateTime.UtcNow);
        watched.SetWatchedDate(watchedAtUtc, precision, DateTime.UtcNow);
        context.WatchedMovies.Add(watched);
    }

    private static TvShow AddShowWithWatchedEpisode(
        ApplicationDbContext context, Guid userId, string title, DateTime watchedAtUtc)
    {
        var now = DateTime.UtcNow;
        var show = new TvShow
        {
            Id = Guid.NewGuid(),
            Title = title,
            TmdbId = Interlocked.Increment(ref _nextTmdbId),
            CreatedAt = now,
            UpdatedAt = now,
        };
        var season = new Season { Id = Guid.NewGuid(), TvShowId = show.Id, SeasonNumber = 1, CreatedAt = now, UpdatedAt = now };
        context.TvShows.Add(show);
        context.Seasons.Add(season);
        AddEpisodeWatch(context, userId, season.Id, 1, watchedAtUtc);
        return show;
    }

    /// <summary>A second episode of the same show: the show still counts once.</summary>
    private static void AddWatchedEpisodeAgain(ApplicationDbContext context, Guid userId, TvShow show, DateTime watchedAtUtc)
    {
        var season = context.Seasons.Local.Single(item => item.TvShowId == show.Id);
        AddEpisodeWatch(context, userId, season.Id, 2, watchedAtUtc);
    }

    private static void AddEpisodeWatch(
        ApplicationDbContext context, Guid userId, Guid seasonId, int number, DateTime watchedAtUtc)
    {
        var now = DateTime.UtcNow;
        var episode = new Episode
        {
            Id = Guid.NewGuid(),
            SeasonId = seasonId,
            EpisodeNumber = number,
            Name = $"Episode {number}",
            CreatedAt = now,
            UpdatedAt = now,
        };
        context.Episodes.Add(episode);
        var watched = WatchedEpisode.Create(userId, episode.Id, now);
        watched.SetWatchedDate(watchedAtUtc, WatchDatePrecision.Exact, now);
        context.WatchedEpisodes.Add(watched);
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

    private static void AddLeaving(
        ApplicationDbContext context, string region, string serviceId, Movie movie, DateTime leavesAtUtc) =>
        context.StreamingLeavingItems.Add(new StreamingLeavingItem
        {
            Id = Guid.NewGuid(),
            Region = region,
            ServiceId = serviceId,
            ServiceName = serviceId,
            MediaType = CatalogContentType.Movie,
            TmdbId = movie.TmdbId!.Value,
            ContentId = movie.Id,
            LeavesAtUtc = leavesAtUtc,
            FetchedAtUtc = DateTime.UtcNow,
        });

    private sealed class StubWatchProviders : IWatchProviderService
    {
        public IReadOnlyList<WatchProviderResult> Offers { get; set; } = [];

        public List<int> CheckedTmdbIds { get; } = [];

        public Task<WatchProvidersResult> GetMovieWatchProvidersAsync(
            int tmdbId, string region, CancellationToken cancellationToken = default)
        {
            CheckedTmdbIds.Add(tmdbId);
            return Task.FromResult(new WatchProvidersResult(region, Offers, null));
        }

        public Task<WatchProvidersResult> GetTvShowWatchProvidersAsync(
            int tmdbId, string region, CancellationToken cancellationToken = default)
        {
            CheckedTmdbIds.Add(tmdbId);
            return Task.FromResult(new WatchProvidersResult(region, Offers, null));
        }
    }
}
