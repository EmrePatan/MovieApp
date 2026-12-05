using MovieApp.Application.Models.Watchlists;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Persistence;

public interface IWatchlistRepository
{
    Task<Watchlist?> GetByIdForUserAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default);

    Task<Watchlist?> GetTrackedByIdForUserAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default);

    // The default bodies below describe a store without shared lists (owner-only access).
    // The EF repository overrides all three.

    /// <summary>The list when the user owns it or is an active member of it; null otherwise.</summary>
    async Task<WatchlistAccess?> GetAccessAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default) =>
        await GetByIdForUserAsync(userId, watchlistId, cancellationToken) is { } owned
            ? new WatchlistAccess(owned, WatchlistRoles.Owner, 0)
            : null;

    /// <summary>Lists owned by someone else where the user is an active member, most recently updated first.</summary>
    Task<IReadOnlyList<Watchlist>> GetSharedWithUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Watchlist>>([]);

    /// <summary>Active members per list (the owner not counted). Lists without members are absent.</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetActiveMemberCountsAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());

    Task<IReadOnlyList<Watchlist>> GetUserWatchlistsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsByNormalizedNameAsync(
        Guid userId,
        string normalizedName,
        Guid? excludeWatchlistId = null,
        CancellationToken cancellationToken = default);

    Task<Watchlist> AddAsync(Watchlist watchlist, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid userId, Guid watchlistId, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task TouchAsync(Guid watchlistId, DateTime utcNow, CancellationToken cancellationToken = default);
}
