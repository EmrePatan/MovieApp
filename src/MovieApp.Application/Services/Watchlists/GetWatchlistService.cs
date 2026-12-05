using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Identity;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

public sealed class GetWatchlistService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository,
    IWatchlistCollaborationSupport? collaborationSupport = null) : IGetWatchlistService
{
    public async Task<WatchlistDetailResult> GetAsync(
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);

        var access = await WatchlistAccessGuard.RequireAccessAsync(
            watchlistRepository,
            userId,
            watchlistId,
            cancellationToken);
        var watchlist = access.Watchlist;

        var items = await watchlistItemRepository.GetAllItemsAsync(watchlistId, cancellationToken);

        // Lists nobody else is on keep their old shape: no adders, no owner block.
        if (!access.IsShared || collaborationSupport is null)
        {
            return WatchlistMapper.ToDetailResult(watchlist, items, access);
        }

        var adders = await collaborationSupport.GetItemAddersAsync(
            userId,
            items.Select(item => WatchlistMapper.AdderIdOf(item, watchlist.UserId)).Distinct().ToArray(),
            cancellationToken);
        var owners = await collaborationSupport.GetOwnersAsync([watchlistId], cancellationToken);

        return WatchlistMapper.ToDetailResult(watchlist, items, access, adders, owners.GetValueOrDefault(watchlistId));
    }
}
