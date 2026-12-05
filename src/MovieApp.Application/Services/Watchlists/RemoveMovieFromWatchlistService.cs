using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Identity;

namespace MovieApp.Application.Services.Watchlists;

public sealed class RemoveMovieFromWatchlistService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository,
    IUserAnalyticsCacheInvalidator analyticsCacheInvalidator,
    IServiceScopeFactory? analyticsScopeFactory = null) : IRemoveMovieFromWatchlistService
{
    public async Task RemoveAsync(
        Guid watchlistId,
        Guid movieId,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);

        var access = await WatchlistAccessGuard.RequireAccessAsync(
            watchlistRepository,
            userId,
            watchlistId,
            cancellationToken);

        await watchlistItemRepository.RemoveForMovieAsync(watchlistId, movieId, cancellationToken);
        await watchlistRepository.TouchAsync(watchlistId, DateTime.UtcNow, cancellationToken);
        await WatchlistItemSideEffects.AfterChangeAsync(
            access,
            userId,
            itemAdded: false,
            analyticsCacheInvalidator,
            analyticsScopeFactory,
            collaborationSupport: null,
            cancellationToken);
    }
}
