using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Identity;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

public sealed class GetWatchlistsService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository,
    IWatchlistCollaborationSupport? collaborationSupport = null) : IGetWatchlistsService
{
    public Task<IReadOnlyList<WatchlistSummaryResult>> GetAsync(
        CancellationToken cancellationToken = default) =>
        GetAsync(includeShared: false, cancellationToken);

    public async Task<IReadOnlyList<WatchlistSummaryResult>> GetAsync(
        bool includeShared,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var owned = await watchlistRepository.GetUserWatchlistsAsync(userId, cancellationToken);
        var shared = includeShared
            ? await watchlistRepository.GetSharedWithUserAsync(userId, cancellationToken)
            : [];

        // Owned lists keep their order first, so a client that ignores the role still sees its own lists on top.
        var watchlists = owned.Concat(shared).ToList();
        var watchlistIds = watchlists.Select(watchlist => watchlist.Id).ToArray();

        var itemCounts = await watchlistItemRepository.GetItemCountsByWatchlistIdsAsync(
            watchlistIds,
            cancellationToken);

        var coverPosterPaths = await watchlistItemRepository.GetCoverPosterPathsByWatchlistIdsAsync(
            watchlistIds,
            WatchlistCoverPosters.MaxPosters,
            cancellationToken);

        var memberCounts = await watchlistRepository.GetActiveMemberCountsAsync(watchlistIds, cancellationToken);

        var owners = shared.Count > 0 && collaborationSupport is not null
            ? await collaborationSupport.GetOwnersAsync(
                shared.Select(watchlist => watchlist.Id).ToArray(),
                cancellationToken)
            : new Dictionary<Guid, WatchlistPersonResult>();

        return watchlists
            .Select(watchlist => WatchlistMapper.ToSummaryResult(
                watchlist,
                itemCounts.GetValueOrDefault(watchlist.Id),
                coverPosterPaths.GetValueOrDefault(watchlist.Id),
                watchlist.UserId == userId ? WatchlistRoles.Owner : WatchlistRoles.Member,
                memberCounts.GetValueOrDefault(watchlist.Id),
                owners.GetValueOrDefault(watchlist.Id)))
            .ToList();
    }
}
