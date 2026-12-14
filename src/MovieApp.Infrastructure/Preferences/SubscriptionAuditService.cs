using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.Identity;
using MovieApp.Application.Services.StreamingLeaving;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Preferences;

/// <summary>
/// Reads only stored data, so it never calls TMDB. The availability job keeps snapshots for
/// watchlist titles and for titles watched in the window; the leaving job keeps leaving lists.
/// </summary>
public sealed class SubscriptionAuditService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IPlatformCoverageService coverageService) : ISubscriptionAuditService
{
    private const int LeavingShown = 3;

    private sealed record SnapshotRow(List<int> ProviderIds, DateTime CheckedAtUtc);

    private sealed record LeavingRow(int Count, IReadOnlyList<SubscriptionAuditLeavingTitle> Next);

    public async Task<SubscriptionAuditResult> GetAsync(
        string? timeZoneId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var timeZone = ResolveTimeZone(timeZoneId);
        var utcNow = DateTime.UtcNow;

        // Watchlist counts, exclusives and freshness come from coverage, so both screens agree.
        var coverage = await coverageService.GetAsync(cancellationToken);
        var region = coverage.Region;
        var platformIds = coverage.Providers.Select(provider => provider.ProviderId).ToList();
        var watchlistByProvider = coverage.Providers.ToDictionary(provider => provider.ProviderId);

        var (recentMovieIds, recentShowIds) = await GetRecentTitlesAsync(userId, timeZone, utcNow, cancellationToken);
        var recentTitles = recentMovieIds.Count + recentShowIds.Count;

        List<SnapshotRow> recentSnapshots = region is null || recentTitles == 0
            ? []
            : await dbContext.WatchAvailabilitySnapshots.AsNoTracking()
                .Where(snapshot => snapshot.Region == region
                    && ((snapshot.MovieId != null && recentMovieIds.Contains(snapshot.MovieId.Value))
                        || (snapshot.TvShowId != null && recentShowIds.Contains(snapshot.TvShowId.Value))))
                .Select(snapshot => new SnapshotRow(snapshot.ProviderIds, snapshot.CheckedAtUtc))
                .ToListAsync(cancellationToken);

        var recentCounts = platformIds.ToDictionary(
            id => id,
            id => recentSnapshots.Count(snapshot => snapshot.ProviderIds.Contains(id)));

        var leavingState = region is null
            ? null
            : await dbContext.StreamingLeavingRegions.AsNoTracking()
                .FirstOrDefaultAsync(state => state.Region == region, cancellationToken);
        var hasLeavingData = leavingState?.LastSuccessAtUtc is not null;
        var leaving = hasLeavingData
            ? await GetLeavingAsync(userId, region!, platformIds, utcNow, cancellationToken)
            : platformIds.ToDictionary(id => id, _ => new LeavingRow(0, []));

        var checkedTimes = recentSnapshots.Select(snapshot => snapshot.CheckedAtUtc).ToList();
        if (coverage.OldestCheckedAtUtc is { } coverageOldest)
        {
            checkedTimes.Add(coverageOldest);
        }

        if (coverage.NewestCheckedAtUtc is { } coverageNewest)
        {
            checkedTimes.Add(coverageNewest);
        }

        DateTime? oldest = checkedTimes.Count == 0 ? null : AsUtc(checkedTimes.Min());
        DateTime? newest = checkedTimes.Count == 0 ? null : AsUtc(checkedTimes.Max());

        var providers = platformIds
            .Select(id => new SubscriptionAuditProviderResult(
                id,
                recentCounts[id],
                watchlistByProvider[id].TitleCount,
                watchlistByProvider[id].ExclusiveTitleCount,
                leaving[id].Count,
                leaving[id].Next))
            .OrderByDescending(provider => provider.RecentWatchedCount)
            .ThenByDescending(provider => provider.WatchlistTitleCount)
            .ThenByDescending(provider => provider.ExclusiveTitleCount)
            .ToList();

        return new SubscriptionAuditResult(
            region,
            timeZone.Id,
            SubscriptionAuditWindow.Days,
            recentTitles,
            recentSnapshots.Count,
            coverage.TotalTitles,
            coverage.CheckedTitles,
            oldest,
            newest,
            oldest is { } oldestValue && utcNow - oldestValue > PlatformCoverageService.StaleAfter,
            hasLeavingData,
            leavingState?.LastSuccessAtUtc is { } leavingAt ? AsUtc(leavingAt) : null,
            providers);
    }

    /// <summary>
    /// Distinct titles watched on a known day within the window, counted in the user's time zone.
    /// Year and Unknown dates are left out: they cannot say "lately".
    /// </summary>
    private async Task<(List<Guid> MovieIds, List<Guid> ShowIds)> GetRecentTitlesAsync(
        Guid userId,
        TimeZoneInfo timeZone,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone));
        var firstDay = today.AddDays(-(SubscriptionAuditWindow.Days - 1));
        // Coarse filter in SQL; the exact day test runs below in the user's time zone.
        var since = utcNow.AddDays(-SubscriptionAuditWindow.TrackedDays);

        var movies = await dbContext.WatchedMovies.AsNoTracking()
            .Where(watched => watched.UserId == userId
                && watched.WatchedAt >= since
                && (watched.WatchedAtPrecision == WatchDatePrecision.Exact
                    || watched.WatchedAtPrecision == WatchDatePrecision.Day))
            .Select(watched => new { Id = watched.MovieId, watched.WatchedAt })
            .ToListAsync(cancellationToken);
        var episodes = await dbContext.WatchedEpisodes.AsNoTracking()
            .Where(watched => watched.UserId == userId
                && watched.WatchedAt >= since
                && (watched.WatchedAtPrecision == WatchDatePrecision.Exact
                    || watched.WatchedAtPrecision == WatchDatePrecision.Day))
            .Select(watched => new { Id = watched.Episode.Season.TvShowId, watched.WatchedAt })
            .ToListAsync(cancellationToken);

        bool InWindow(DateTime watchedAt)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(AsUtc(watchedAt), timeZone));
            return day >= firstDay && day <= today;
        }

        return (
            movies.Where(row => InWindow(row.WatchedAt)).Select(row => row.Id).Distinct().ToList(),
            episodes.Where(row => InWindow(row.WatchedAt)).Select(row => row.Id).Distinct().ToList());
    }

    private async Task<Dictionary<int, LeavingRow>> GetLeavingAsync(
        Guid userId,
        string region,
        IReadOnlyList<int> platformIds,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var (movieIds, showIds) = PlatformCoverageService.OwnWatchlistTitles(dbContext, userId);
        var items = await dbContext.StreamingLeavingItems.AsNoTracking()
            .Where(item => item.Region == region
                && item.LeavesAtUtc > utcNow
                && ((item.MediaType == CatalogContentType.Movie && movieIds.Contains(item.ContentId))
                    || (item.MediaType == CatalogContentType.Tv && showIds.Contains(item.ContentId))))
            .Select(item => new { item.ServiceId, item.MediaType, item.ContentId, item.LeavesAtUtc })
            .ToListAsync(cancellationToken);

        var movieTitleIds = items.Where(item => item.MediaType == CatalogContentType.Movie)
            .Select(item => item.ContentId).Distinct().ToList();
        var showTitleIds = items.Where(item => item.MediaType == CatalogContentType.Tv)
            .Select(item => item.ContentId).Distinct().ToList();
        var titles = (await dbContext.Movies.AsNoTracking()
                .Where(movie => movieTitleIds.Contains(movie.Id))
                .Select(movie => new { movie.Id, movie.Title, movie.PosterPath })
                .ToListAsync(cancellationToken))
            .Select(movie => (Type: CatalogContentType.Movie, movie.Id, movie.Title, movie.PosterPath))
            .Concat((await dbContext.TvShows.AsNoTracking()
                    .Where(show => showTitleIds.Contains(show.Id))
                    .Select(show => new { show.Id, show.Title, show.PosterPath })
                    .ToListAsync(cancellationToken))
                .Select(show => (Type: CatalogContentType.Tv, show.Id, show.Title, show.PosterPath)))
            .ToDictionary(title => (title.Type, title.Id));

        var result = new Dictionary<int, LeavingRow>();
        foreach (var providerId in platformIds)
        {
            int[] provider = [providerId];
            // A title can leave one platform under two service ids; the earliest date counts.
            var leavingHere = items
                .Where(item => StreamingPlatformMap.Matches(item.ServiceId, provider)
                    && titles.ContainsKey((item.MediaType, item.ContentId)))
                .GroupBy(item => (item.MediaType, item.ContentId))
                .Select(group => group.MinBy(item => item.LeavesAtUtc)!)
                .OrderBy(item => item.LeavesAtUtc)
                .ToList();
            var next = leavingHere
                .Take(LeavingShown)
                .Select(item =>
                {
                    var title = titles[(item.MediaType, item.ContentId)];
                    return new SubscriptionAuditLeavingTitle(
                        item.MediaType == CatalogContentType.Movie ? "movie" : "tv",
                        item.ContentId,
                        title.Title,
                        title.PosterPath,
                        AsUtc(item.LeavesAtUtc));
                })
                .ToList();
            result[providerId] = new LeavingRow(leavingHere.Count, next);
        }

        return result;
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        return ProfileWatchDateHelper.TryGetTimeZone(timeZoneId, out var timeZone)
            ? timeZone
            : throw new ValidationException("timeZone is not a known time zone.");
    }

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
