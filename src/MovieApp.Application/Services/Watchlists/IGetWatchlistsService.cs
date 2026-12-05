using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

public interface IGetWatchlistsService
{
    /// <summary>Lists the current user owns.</summary>
    Task<IReadOnlyList<WatchlistSummaryResult>> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Owned lists, then, when <paramref name="includeShared"/> is set, lists the user is a member of.</summary>
    Task<IReadOnlyList<WatchlistSummaryResult>> GetAsync(
        bool includeShared,
        CancellationToken cancellationToken = default);
}
