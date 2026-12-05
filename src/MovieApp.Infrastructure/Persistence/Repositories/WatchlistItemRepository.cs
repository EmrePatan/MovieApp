using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class WatchlistItemRepository(ApplicationDbContext dbContext) : IWatchlistItemRepository
{
    public async Task<bool> ExistsForMovieAsync(
        Guid watchlistId,
        Guid movieId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.WatchlistItems
            .AsNoTracking()
            .AnyAsync(
                item => item.WatchlistId == watchlistId && item.MovieId == movieId,
                cancellationToken);
    }

    public async Task<bool> ExistsForTvShowAsync(
        Guid watchlistId,
        Guid tvShowId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.WatchlistItems
            .AsNoTracking()
            .AnyAsync(
                item => item.WatchlistId == watchlistId && item.TvShowId == tvShowId,
                cancellationToken);
    }

    public async Task<bool> TryAddAsync(WatchlistItem item, CancellationToken cancellationToken = default)
    {
        item.ValidateInvariants();

        try
        {
            dbContext.WatchlistItems.Add(item);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            return false;
        }
    }

    public async Task<bool> RemoveForMovieAsync(
        Guid watchlistId,
        Guid movieId,
        CancellationToken cancellationToken = default)
    {
        var item = await dbContext.WatchlistItems
            .FirstOrDefaultAsync(
                watchlistItem => watchlistItem.WatchlistId == watchlistId && watchlistItem.MovieId == movieId,
                cancellationToken);

        if (item is null)
        {
            return false;
        }

        dbContext.WatchlistItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RemoveForTvShowAsync(
        Guid watchlistId,
        Guid tvShowId,
        CancellationToken cancellationToken = default)
    {
        var item = await dbContext.WatchlistItems
            .FirstOrDefaultAsync(
                watchlistItem => watchlistItem.WatchlistId == watchlistId && watchlistItem.TvShowId == tvShowId,
                cancellationToken);

        if (item is null)
        {
            return false;
        }

        dbContext.WatchlistItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<(IReadOnlyList<WatchlistItem> Items, int TotalCount)> GetItemsAsync(
        Guid watchlistId,
        SearchContentType mediaType,
        WatchlistItemsSort sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.WatchlistItems
            .AsNoTracking()
            .Where(item => item.WatchlistId == watchlistId);

        query = mediaType switch
        {
            SearchContentType.Movie => query.Where(item => item.MovieId != null),
            SearchContentType.Tv => query.Where(item => item.TvShowId != null),
            _ => query,
        };

        var totalCount = await query.CountAsync(cancellationToken);

        var hydratedQuery = query
            .Include(item => item.Movie)
            .Include(item => item.TvShow);

        var orderedQuery = sort switch
        {
            WatchlistItemsSort.TitleAsc => hydratedQuery
                .OrderBy(item => item.Movie != null ? item.Movie!.Title : item.TvShow!.Title),
            WatchlistItemsSort.RatingDesc => hydratedQuery
                .OrderByDescending(item => item.Movie != null ? item.Movie!.VoteAverage : item.TvShow!.VoteAverage),
            _ => hydratedQuery.OrderByDescending(item => item.CreatedAt),
        };

        var items = await orderedQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IReadOnlyList<WatchlistItem>> GetAllItemsAsync(
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.WatchlistItems
            .AsNoTracking()
            .Where(item => item.WatchlistId == watchlistId)
            .Include(item => item.Movie)
            .Include(item => item.TvShow)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetItemCountAsync(Guid watchlistId, CancellationToken cancellationToken = default)
    {
        return await dbContext.WatchlistItems
            .AsNoTracking()
            .CountAsync(item => item.WatchlistId == watchlistId, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetItemCountsByWatchlistIdsAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        CancellationToken cancellationToken = default)
    {
        if (watchlistIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await dbContext.WatchlistItems
            .AsNoTracking()
            .Where(item => watchlistIds.Contains(item.WatchlistId))
            .GroupBy(item => item.WatchlistId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCoverPosterPathsByWatchlistIdsAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        int perListLimit,
        CancellationToken cancellationToken = default)
    {
        var covers = new Dictionary<Guid, IReadOnlyList<string>>();
        if (watchlistIds.Count == 0 || perListLimit <= 0)
        {
            return covers;
        }

        // One bounded query per list: a list only ever loads its newest few posters, never its full contents.
        foreach (var watchlistId in watchlistIds.Distinct())
        {
            var posterPaths = await dbContext.WatchlistItems
                .AsNoTracking()
                .Where(item => item.WatchlistId == watchlistId &&
                    ((item.Movie != null && item.Movie.PosterPath != null) ||
                     (item.TvShow != null && item.TvShow.PosterPath != null)))
                .OrderByDescending(item => item.CreatedAt)
                .Take(perListLimit)
                .Select(item => item.Movie != null ? item.Movie.PosterPath : item.TvShow!.PosterPath)
                .ToListAsync(cancellationToken);

            var paths = posterPaths.OfType<string>().ToList();
            if (paths.Count > 0)
            {
                covers[watchlistId] = paths;
            }
        }

        return covers;
    }

    public Task<IReadOnlyList<Guid>> GetWatchlistIdsContainingMovieAsync(
        Guid userId,
        Guid movieId,
        CancellationToken cancellationToken = default) =>
        GetWatchlistIdsContainingMovieAsync(userId, movieId, includeShared: false, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetWatchlistIdsContainingMovieAsync(
        Guid userId,
        Guid movieId,
        bool includeShared,
        CancellationToken cancellationToken = default)
    {
        return await VisibleWatchlists(userId, includeShared)
            .SelectMany(watchlist => watchlist.Items)
            .Where(item => item.MovieId == movieId)
            .Select(item => item.WatchlistId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<IReadOnlyList<Guid>> GetWatchlistIdsContainingTvShowAsync(
        Guid userId,
        Guid tvShowId,
        CancellationToken cancellationToken = default) =>
        GetWatchlistIdsContainingTvShowAsync(userId, tvShowId, includeShared: false, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetWatchlistIdsContainingTvShowAsync(
        Guid userId,
        Guid tvShowId,
        bool includeShared,
        CancellationToken cancellationToken = default)
    {
        return await VisibleWatchlists(userId, includeShared)
            .SelectMany(watchlist => watchlist.Items)
            .Where(item => item.TvShowId == tvShowId)
            .Select(item => item.WatchlistId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Watchlist> VisibleWatchlists(Guid userId, bool includeShared) =>
        includeShared
            ? dbContext.Watchlists.AsNoTracking().Where(watchlist => watchlist.UserId == userId
                || watchlist.Members.Any(member => member.UserId == userId
                    && member.Status == WatchlistMemberStatus.Active))
            : dbContext.Watchlists.AsNoTracking().Where(watchlist => watchlist.UserId == userId);

    public async Task<IReadOnlyList<WatchlistItem>> GetDistinctItemsForUserAsync(
        Guid userId,
        int maxItems,
        CancellationToken cancellationToken = default)
    {
        if (maxItems <= 0)
        {
            return [];
        }

        var items = await dbContext.WatchlistItems
            .AsNoTracking()
            .Where(item => item.Watchlist.UserId == userId)
            .Include(item => item.Movie)
            .Include(item => item.TvShow)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);

        var seenMovies = new HashSet<Guid>();
        var seenTv = new HashSet<Guid>();
        var distinct = new List<WatchlistItem>(Math.Min(maxItems, items.Count));

        foreach (var item in items)
        {
            if (item.MovieId is not null)
            {
                if (!seenMovies.Add(item.MovieId.Value))
                {
                    continue;
                }
            }
            else if (item.TvShowId is not null)
            {
                if (!seenTv.Add(item.TvShowId.Value))
                {
                    continue;
                }
            }
            else
            {
                continue;
            }

            distinct.Add(item);
            if (distinct.Count >= maxItems)
            {
                break;
            }
        }

        return distinct;
    }
}
