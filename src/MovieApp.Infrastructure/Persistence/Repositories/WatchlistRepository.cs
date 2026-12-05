using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class WatchlistRepository(ApplicationDbContext dbContext) : IWatchlistRepository
{
    public async Task<Watchlist?> GetByIdForUserAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Watchlists
            .AsNoTracking()
            .FirstOrDefaultAsync(
                watchlist => watchlist.Id == watchlistId && watchlist.UserId == userId,
                cancellationToken);
    }

    public async Task<Watchlist?> GetTrackedByIdForUserAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Watchlists
            .FirstOrDefaultAsync(
                watchlist => watchlist.Id == watchlistId && watchlist.UserId == userId,
                cancellationToken);
    }

    public async Task<WatchlistAccess?> GetAccessAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        var row = await dbContext.Watchlists
            .AsNoTracking()
            .Where(watchlist => watchlist.Id == watchlistId
                && (watchlist.UserId == userId
                    || watchlist.Members.Any(member => member.UserId == userId
                        && member.Status == WatchlistMemberStatus.Active)))
            .Select(watchlist => new
            {
                Watchlist = watchlist,
                ActiveMemberCount = watchlist.Members.Count(member => member.Status == WatchlistMemberStatus.Active),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var role = row.Watchlist.UserId == userId ? WatchlistRoles.Owner : WatchlistRoles.Member;
        return new WatchlistAccess(row.Watchlist, role, row.ActiveMemberCount);
    }

    public async Task<IReadOnlyList<Watchlist>> GetSharedWithUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Watchlists
            .AsNoTracking()
            .Where(watchlist => watchlist.UserId != userId
                && watchlist.Members.Any(member => member.UserId == userId
                    && member.Status == WatchlistMemberStatus.Active))
            .OrderByDescending(watchlist => watchlist.UpdatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetActiveMemberCountsAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        CancellationToken cancellationToken = default)
    {
        if (watchlistIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await dbContext.WatchlistMembers
            .AsNoTracking()
            .Where(member => watchlistIds.Contains(member.WatchlistId)
                && member.Status == WatchlistMemberStatus.Active)
            .GroupBy(member => member.WatchlistId)
            .Select(group => new { WatchlistId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.WatchlistId, row => row.Count, cancellationToken);
    }

    public async Task<IReadOnlyList<Watchlist>> GetUserWatchlistsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Watchlists
            .AsNoTracking()
            .Where(watchlist => watchlist.UserId == userId)
            .OrderByDescending(watchlist => watchlist.UpdatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ExistsByNormalizedNameAsync(
        Guid userId,
        string normalizedName,
        Guid? excludeWatchlistId = null,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Watchlists
            .AsNoTracking()
            .Where(watchlist => watchlist.UserId == userId && watchlist.NormalizedName == normalizedName);

        if (excludeWatchlistId is not null)
        {
            query = query.Where(watchlist => watchlist.Id != excludeWatchlistId.Value);
        }

        return await query.AnyAsync(cancellationToken);
    }

    public async Task<Watchlist> AddAsync(Watchlist watchlist, CancellationToken cancellationToken = default)
    {
        dbContext.Watchlists.Add(watchlist);
        await dbContext.SaveChangesAsync(cancellationToken);
        return watchlist;
    }

    public async Task<bool> DeleteAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        var watchlist = await dbContext.Watchlists
            .FirstOrDefaultAsync(
                item => item.Id == watchlistId && item.UserId == userId,
                cancellationToken);

        if (watchlist is null)
        {
            return false;
        }

        dbContext.Watchlists.Remove(watchlist);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task TouchAsync(
        Guid watchlistId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var watchlist = await dbContext.Watchlists
            .FirstOrDefaultAsync(item => item.Id == watchlistId, cancellationToken);

        if (watchlist is null)
        {
            return;
        }

        watchlist.Touch(utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
