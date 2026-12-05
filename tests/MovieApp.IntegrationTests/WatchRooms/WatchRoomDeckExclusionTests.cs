using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.AiRecommendations;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.Search;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchRooms;

public sealed class WatchRoomDeckExclusionTests(WatchRoomsApiFixture fixture) : IClassFixture<WatchRoomsApiFixture>
{
    [Fact]
    public async Task AFilmIsLeftOutEvenWhenItIsTheOnlyThingAParticipantEverMarked()
    {
        await fixture.ResetAsync();
        await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            fixture.Factory.CreateClient(), fixture.Factory.Services, $"deck-{Guid.NewGuid():N}@example.com");

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = await context.Users.Select(user => user.Id).SingleAsync();
        var now = DateTime.UtcNow;
        var watched = new Movie { Id = Guid.NewGuid(), Title = "Seen", CreatedAt = now, UpdatedAt = now };
        var listed = new Movie { Id = Guid.NewGuid(), Title = "Listed", CreatedAt = now, UpdatedAt = now };
        var unseen = new Movie { Id = Guid.NewGuid(), Title = "Unseen", CreatedAt = now, UpdatedAt = now };
        context.Movies.AddRange(watched, listed, unseen);
        var watchlist = Watchlist.Create(userId, "Main", now);
        context.Watchlists.Add(watchlist);
        context.WatchlistItems.Add(WatchlistItem.CreateForMovie(watchlist.Id, listed.Id, now));
        context.WatchedMovies.Add(WatchedMovie.Create(userId, watched.Id, now));
        await context.SaveChangesAsync();

        var builder = CreateBuilder(scope.ServiceProvider, [watched.Id, unseen.Id, listed.Id]);

        var deck = await builder.BuildAsync("TR", [new WatchRoomDeckMember(userId, [8])], "en-US");

        // The watched film is gone; the watchlisted one stays and moves to the front.
        Assert.Equal([listed.Id, unseen.Id], deck.Select(item => item.Id));
    }

    [Fact]
    public async Task AWatchedFilmStaysOutEvenWhileItIsStillOnAWatchlist()
    {
        await fixture.ResetAsync();
        await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            fixture.Factory.CreateClient(), fixture.Factory.Services, $"deck-a-{Guid.NewGuid():N}@example.com");
        await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            fixture.Factory.CreateClient(), fixture.Factory.Services, $"deck-b-{Guid.NewGuid():N}@example.com");

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userIds = await context.Users.Select(user => user.Id).ToListAsync();
        var now = DateTime.UtcNow;
        var seenButListed = new Movie { Id = Guid.NewGuid(), Title = "Seen, still listed", CreatedAt = now, UpdatedAt = now };
        var seenByOther = new Movie { Id = Guid.NewGuid(), Title = "Other has seen it", CreatedAt = now, UpdatedAt = now };
        var unseen = new Movie { Id = Guid.NewGuid(), Title = "Unseen", CreatedAt = now, UpdatedAt = now };
        context.Movies.AddRange(seenButListed, seenByOther, unseen);
        var watchlist = Watchlist.Create(userIds[0], "Main", now);
        context.Watchlists.Add(watchlist);
        context.WatchlistItems.Add(WatchlistItem.CreateForMovie(watchlist.Id, seenButListed.Id, now));
        context.WatchlistItems.Add(WatchlistItem.CreateForMovie(watchlist.Id, seenByOther.Id, now));
        context.WatchedMovies.Add(WatchedMovie.Create(userIds[0], seenButListed.Id, now));
        context.WatchedMovies.Add(WatchedMovie.Create(userIds[1], seenByOther.Id, now));
        await context.SaveChangesAsync();

        var deck = await CreateBuilder(scope.ServiceProvider, [seenButListed.Id, seenByOther.Id, unseen.Id])
            .BuildAsync("TR", userIds.Select(id => new WatchRoomDeckMember(id, [8])).ToList(), "en-US");

        Assert.Equal([unseen.Id], deck.Select(item => item.Id));
    }

    private static WatchRoomDeckBuilder CreateBuilder(IServiceProvider services, IReadOnlyList<Guid> catalog) =>
        new(
            new FixedDiscover(catalog),
            services.GetRequiredService<IRecommendationRepository>(),
            services.GetRequiredService<IAiTasteProfileDataSource>(),
            services.GetRequiredService<ISummaryLocalizationOverlayService>(),
            services.GetRequiredService<IOptions<RecommendationOptions>>());

    private sealed class FixedDiscover(IReadOnlyList<Guid> ids) : IAdvancedDiscoverService
    {
        public Task<PaginatedResult<SearchItem>> DiscoverAsync(
            AdvancedDiscoverCriteria criteria,
            string contentLocale,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaginatedResult<SearchItem>(
                ids.Select(id => new SearchItem(id, "movie", "Film", null, null, null, null, null, 7m, 500, 2020))
                    .ToList(),
                criteria.Page, criteria.PageSize, ids.Count, 1));
    }
}
