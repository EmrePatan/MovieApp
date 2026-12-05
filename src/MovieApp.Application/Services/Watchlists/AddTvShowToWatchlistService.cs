using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Services.Watchlists;

public sealed class AddTvShowToWatchlistService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository,
    ITvShowRepository tvShowRepository,
    IUserAnalyticsCacheInvalidator analyticsCacheInvalidator,
    IServiceScopeFactory? analyticsScopeFactory = null,
    IWatchlistCollaborationSupport? collaborationSupport = null) : IAddTvShowToWatchlistService
{
    public async Task<WatchlistItemMutationResult> AddAsync(
        Guid watchlistId,
        Guid tvShowId,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);

        var access = await WatchlistAccessGuard.RequireAccessAsync(
            watchlistRepository,
            userId,
            watchlistId,
            cancellationToken);

        if (await watchlistItemRepository.ExistsForTvShowAsync(watchlistId, tvShowId, cancellationToken))
        {
            return WatchlistItemMutationResult.AlreadyExists;
        }

        if (!await tvShowRepository.ExistsAsync(tvShowId, cancellationToken))
        {
            throw new NotFoundException("The requested TV show was not found.");
        }

        var item = WatchlistItem.CreateForTvShow(watchlistId, tvShowId, DateTime.UtcNow);
        item.AddedByUserId = userId;
        var added = await watchlistItemRepository.TryAddAsync(item, cancellationToken);
        if (added)
        {
            await watchlistRepository.TouchAsync(watchlistId, DateTime.UtcNow, cancellationToken);
            await WatchlistItemSideEffects.AfterChangeAsync(
                access,
                userId,
                itemAdded: true,
                analyticsCacheInvalidator,
                analyticsScopeFactory,
                collaborationSupport,
                cancellationToken);
            return WatchlistItemMutationResult.Created;
        }

        return WatchlistItemMutationResult.AlreadyExists;
    }
}
