using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Exceptions;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Preferences;

/// <summary>
/// Reads only stored snapshots, so it never calls TMDB. The availability job keeps them current
/// (each title is rechecked after 20 hours; the job runs hourly in batches).
/// </summary>
public sealed class PlatformCoverageService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser) : IPlatformCoverageService
{
    /// <summary>Beyond this the job is behind, and the screen says the data may be out of date.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(3);

    public async Task<PlatformCoverageResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var preference = await dbContext.UserWatchPlatformPreferences.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var region = preference?.Region;
        var platformIds = preference?.ProviderIds.Distinct().ToList() ?? [];

        var (movieIds, showIds) = OwnWatchlistTitles(dbContext, userId);

        var totalTitles = await movieIds.CountAsync(cancellationToken)
            + await showIds.CountAsync(cancellationToken);

        if (region is null || totalTitles == 0)
        {
            return Empty(region, totalTitles, platformIds);
        }

        var snapshots = await dbContext.WatchAvailabilitySnapshots.AsNoTracking()
            .Where(snapshot => snapshot.Region == region
                && ((snapshot.MovieId != null && movieIds.Contains(snapshot.MovieId.Value))
                    || (snapshot.TvShowId != null && showIds.Contains(snapshot.TvShowId.Value))))
            .Select(snapshot => new { snapshot.ProviderIds, snapshot.CheckedAtUtc })
            .ToListAsync(cancellationToken);

        if (snapshots.Count == 0)
        {
            return Empty(region, totalTitles, platformIds);
        }

        var mine = platformIds.ToHashSet();
        var titleCounts = platformIds.ToDictionary(id => id, _ => 0);
        var exclusiveCounts = platformIds.ToDictionary(id => id, _ => 0);
        int onYours = 0, otherOnly = 0, notStreaming = 0;

        foreach (var snapshot in snapshots)
        {
            var yours = snapshot.ProviderIds.Where(mine.Contains).Distinct().ToList();
            foreach (var id in yours)
            {
                titleCounts[id]++;
            }

            if (yours.Count == 1)
            {
                exclusiveCounts[yours[0]]++;
            }

            if (yours.Count > 0)
            {
                onYours++;
            }
            else if (snapshot.ProviderIds.Count > 0)
            {
                otherOnly++;
            }
            else
            {
                notStreaming++;
            }
        }

        var oldest = snapshots.Min(snapshot => snapshot.CheckedAtUtc);
        var newest = snapshots.Max(snapshot => snapshot.CheckedAtUtc);
        var providers = platformIds
            .Select(id => new PlatformCoverageProviderResult(id, titleCounts[id], exclusiveCounts[id]))
            .OrderByDescending(provider => provider.TitleCount)
            .ThenByDescending(provider => provider.ExclusiveTitleCount)
            .ToList();

        return new PlatformCoverageResult(
            region,
            totalTitles,
            snapshots.Count,
            onYours,
            otherOnly,
            notStreaming,
            DateTime.SpecifyKind(oldest, DateTimeKind.Utc),
            DateTime.SpecifyKind(newest, DateTimeKind.Utc),
            DateTime.UtcNow - oldest > StaleAfter,
            providers);
    }

    /// <summary>
    /// The user's own lists. A watched movie cannot be lost by pausing a platform; a show can
    /// still be in progress, so shows stay. Shared with the subscription audit.
    /// </summary>
    internal static (IQueryable<Guid> MovieIds, IQueryable<Guid> ShowIds) OwnWatchlistTitles(
        ApplicationDbContext dbContext,
        Guid userId)
    {
        var ownItems = dbContext.WatchlistItems.Where(item => item.Watchlist.UserId == userId);
        var movieIds = ownItems
            .Where(item => item.MovieId != null
                && !dbContext.WatchedMovies.Any(watched =>
                    watched.UserId == userId && watched.MovieId == item.MovieId))
            .Select(item => item.MovieId!.Value)
            .Distinct();
        var showIds = ownItems
            .Where(item => item.TvShowId != null)
            .Select(item => item.TvShowId!.Value)
            .Distinct();
        return (movieIds, showIds);
    }

    private static PlatformCoverageResult Empty(string? region, int totalTitles, IReadOnlyList<int> platformIds) =>
        new(
            region,
            totalTitles,
            0,
            0,
            0,
            0,
            null,
            null,
            false,
            platformIds.Select(id => new PlatformCoverageProviderResult(id, 0, 0)).ToList());

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
