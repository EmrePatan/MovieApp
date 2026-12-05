using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

public sealed class GetWatchlistMembershipService(
    ICurrentUser currentUser,
    IWatchlistItemRepository watchlistItemRepository) : IGetWatchlistMembershipService
{
    public Task<WatchlistMembershipResult> GetMovieMembershipAsync(
        Guid movieId,
        CancellationToken cancellationToken = default) =>
        GetMovieMembershipAsync(movieId, includeShared: false, cancellationToken);

    public async Task<WatchlistMembershipResult> GetMovieMembershipAsync(
        Guid movieId,
        bool includeShared,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var watchlistIds = await watchlistItemRepository.GetWatchlistIdsContainingMovieAsync(
            userId,
            movieId,
            includeShared,
            cancellationToken);

        return new WatchlistMembershipResult(watchlistIds, watchlistIds.Count > 0);
    }

    public Task<WatchlistMembershipResult> GetTvShowMembershipAsync(
        Guid tvShowId,
        CancellationToken cancellationToken = default) =>
        GetTvShowMembershipAsync(tvShowId, includeShared: false, cancellationToken);

    public async Task<WatchlistMembershipResult> GetTvShowMembershipAsync(
        Guid tvShowId,
        bool includeShared,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var watchlistIds = await watchlistItemRepository.GetWatchlistIdsContainingTvShowAsync(
            userId,
            tvShowId,
            includeShared,
            cancellationToken);

        return new WatchlistMembershipResult(watchlistIds, watchlistIds.Count > 0);
    }
}
