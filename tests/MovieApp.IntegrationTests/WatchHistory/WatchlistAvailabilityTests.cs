using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Models.WatchProviders;
using MovieApp.Contracts.LibraryImports;
using MovieApp.Contracts.Notifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Preferences;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchHistory;

[Collection("WatchHistoryApi")]
public sealed class WatchlistAvailabilityTests(WatchHistoryApiFixture fixture)
{
    private static readonly int[] NetflixProviderIds = [8];
    private static readonly int[] NetflixAndPrimeProviderIds = [8, 119];

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task ArrivalOnASubscribedPlatformNotifiesOnce()
    {
        await fixture.ResetAsync();
        await ArrangeWatchlistedMovieAsync(platformIds: [8], region: "tr");
        var providers = new StubWatchProviders();

        var baseline = await RunAsync(providers);
        providers.Offers = [Offer(8, "Netflix"), Offer(119, "Prime Video")];
        var arrival = await RunAsync(providers);
        providers.Offers = [];
        await RunAsync(providers);
        providers.Offers = [Offer(8, "Netflix")];
        var flicker = await RunAsync(providers);

        Assert.Equal(0, baseline);
        Assert.Equal(1, arrival);
        Assert.Equal(0, flicker);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/notifications?page=1&pageSize=20");
        request.Headers.AcceptLanguage.ParseAdd("tr-TR");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var inbox = await response.Content.ReadFromJsonAsync<NotificationsResponse>();
        var item = Assert.Single(inbox!.Items);
        Assert.Equal("WatchlistAvailable", item.Type);
        Assert.Equal("Listendeki yapım artık platformunda: Netflix", item.Body);
    }

    [Fact]
    public async Task OtherPlatformsAndRentalsStaySilent()
    {
        await fixture.ResetAsync();
        await ArrangeWatchlistedMovieAsync(platformIds: [8], region: "TR");
        var providers = new StubWatchProviders();

        await RunAsync(providers);
        providers.Offers =
        [
            Offer(119, "Prime Video"),
            new WatchProviderResult(8, "Netflix", null, 1, [WatchProviderAvailabilityType.Rent], null),
        ];

        Assert.Equal(0, await RunAsync(providers));
    }

    [Fact]
    public async Task WatchedShowDoesNotGetAvailabilityAlert()
    {
        await fixture.ResetAsync();
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client, fixture.Factory.Services, $"availability-tv-{Guid.NewGuid():N}@example.com");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        (await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds = NetflixProviderIds, region = "tr" }))
            .EnsureSuccessStatusCode();

        var now = DateTime.UtcNow;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userId = await context.Users.Select(user => user.Id).SingleAsync();
            var show = new TvShow
            {
                Id = Guid.NewGuid(),
                Title = "Watched Show",
                TmdbId = 910070,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var season = new Season
            {
                Id = Guid.NewGuid(),
                TvShowId = show.Id,
                SeasonNumber = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var episode = new Episode
            {
                Id = Guid.NewGuid(),
                SeasonId = season.Id,
                EpisodeNumber = 1,
                Name = "Pilot",
                CreatedAt = now,
                UpdatedAt = now,
            };
            var list = Watchlist.Create(userId, "Main", now);
            context.TvShows.Add(show);
            context.Seasons.Add(season);
            context.Episodes.Add(episode);
            context.Watchlists.Add(list);
            context.WatchlistItems.Add(WatchlistItem.CreateForTvShow(list.Id, show.Id, now));
            context.WatchedEpisodes.Add(WatchedEpisode.Create(userId, episode.Id, now));
            await context.SaveChangesAsync();
        }

        var providers = new StubWatchProviders();
        Assert.Equal(0, await RunAsync(providers));
        providers.Offers = [Offer(8, "Netflix")];
        Assert.Equal(0, await RunAsync(providers));
    }

    [Fact]
    public async Task InvalidRegionIsRejectedAndOmittedRegionKeepsTheStoredOne()
    {
        await fixture.ResetAsync();
        await ArrangeWatchlistedMovieAsync(platformIds: [8], region: "TR");

        var invalid = await _client.PutAsJsonAsync(
            "/api/watch-platforms",
            new { providerIds = NetflixProviderIds, region = "T1" });
        await _client.PutAsJsonAsync(
            "/api/watch-platforms",
            new { providerIds = NetflixAndPrimeProviderIds });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("TR", (await context.UserWatchPlatformPreferences.SingleAsync()).Region);
    }

    private static WatchProviderResult Offer(int id, string name) =>
        new(id, name, null, 1, [WatchProviderAvailabilityType.Flatrate], null);

    private async Task ArrangeWatchlistedMovieAsync(int[] platformIds, string region)
    {
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client, fixture.Factory.Services, $"availability-{Guid.NewGuid():N}@example.com");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var saved = await _client.PutAsJsonAsync("/api/watch-platforms", new { providerIds = platformIds, region });
        saved.EnsureSuccessStatusCode();

        var started = await _client.PostAsJsonAsync(
            "/api/library-import/jobs",
            new StartImportRequest(
                [new ImportFileRequest("watchlist.csv", string.Join('\n', LibraryImportApiTests.WatchlistLines()))]));
        started.EnsureSuccessStatusCode();
        var job = (await started.Content.ReadFromJsonAsync<ImportJobResponse>())!;
        (await _client.PostAsync($"/api/library-import/jobs/{job.Id}/confirm", null)).EnsureSuccessStatusCode();

        // The fake catalog has no TMDB ids; availability checks need one.
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var movie = await context.Movies.SingleAsync();
        movie.TmdbId ??= 900060;
        await context.SaveChangesAsync();
    }

    /// <summary>One run, with every snapshot made due again first.</summary>
    private async Task<int> RunAsync(IWatchProviderService providers)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.WatchAvailabilitySnapshots.ExecuteUpdateAsync(update =>
            update.SetProperty(snapshot => snapshot.CheckedAtUtc, DateTime.UtcNow.AddDays(-2)));

        var service = new WatchlistAvailabilityService(
            context, providers, NullLogger<WatchlistAvailabilityService>.Instance);
        var result = await service.RunAsync(10);
        Assert.Equal(0, result.Failed);
        Assert.Equal(1, result.Checked);
        return result.NotificationsCreated;
    }

    private sealed class StubWatchProviders : IWatchProviderService
    {
        public IReadOnlyList<WatchProviderResult> Offers { get; set; } = [];

        public Task<WatchProvidersResult> GetMovieWatchProvidersAsync(
            int tmdbId, string region, CancellationToken cancellationToken = default) =>
            Task.FromResult(new WatchProvidersResult(region, Offers, null));

        public Task<WatchProvidersResult> GetTvShowWatchProvidersAsync(
            int tmdbId, string region, CancellationToken cancellationToken = default) =>
            Task.FromResult(new WatchProvidersResult(region, Offers, null));
    }
}
