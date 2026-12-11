using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Models.WatchProviders;
using MovieApp.Application.Services.WatchlistAvailability;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Preferences;

public sealed partial class WatchlistAvailabilityService(
    ApplicationDbContext dbContext,
    IWatchProviderService watchProviderService,
    ILogger<WatchlistAvailabilityService> logger) : IWatchlistAvailabilityService
{
    private static readonly TimeSpan RecheckAfter = TimeSpan.FromHours(20);

    /// <param name="Watchlisted">
    /// False for a title tracked only because it was watched lately (subscription audit). Such a
    /// title never creates an "available on your platform" notification.
    /// </param>
    private sealed record Target(Guid? MovieId, Guid? TvShowId, int TmdbId, string Title, string Region, bool Watchlisted);

    public async Task<WatchlistAvailabilityRunResult> RunAsync(
        int maxTitles,
        CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;
        var due = await GetDueTargetsAsync(utcNow, maxTitles, cancellationToken);
        var checkedCount = 0;
        var created = 0;
        var failed = 0;

        foreach (var (target, snapshot) in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                created += await CheckAsync(target, snapshot, utcNow, cancellationToken);
                checkedCount++;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The snapshot keeps its old time, so the title is retried on the next run.
                LogCheckFailed(logger, exception);
                dbContext.ChangeTracker.Clear();
                failed++;
            }
        }

        return new WatchlistAvailabilityRunResult(checkedCount, created, failed);
    }

    private async Task<List<(Target Target, WatchAvailabilitySnapshot? Snapshot)>> GetDueTargetsAsync(
        DateTime utcNow,
        int maxTitles,
        CancellationToken cancellationToken)
    {
        // Only titles that could produce a notification: the owner picked platforms and a region.
        var items =
            from item in dbContext.WatchlistItems
            join list in dbContext.Watchlists on item.WatchlistId equals list.Id
            join preference in dbContext.UserWatchPlatformPreferences on list.UserId equals preference.UserId
            where preference.Region != null && preference.ProviderIds.Count > 0
            select new { item.MovieId, item.TvShowId, Region = preference.Region! };

        var movies = await (
                from item in items
                join movie in dbContext.Movies on item.MovieId equals movie.Id
                where movie.TmdbId != null
                select new { movie.Id, TmdbId = movie.TmdbId!.Value, movie.Title, item.Region })
            .Distinct()
            .ToListAsync(cancellationToken);

        var shows = await (
                from item in items
                join show in dbContext.TvShows on item.TvShowId equals show.Id
                where show.TmdbId != null
                select new { show.Id, TmdbId = show.TmdbId!.Value, show.Title, item.Region })
            .Distinct()
            .ToListAsync(cancellationToken);

        // Titles watched lately by the same users feed the subscription audit. The window is in
        // UTC with a spare day; the audit applies each user's own time zone.
        var since = utcNow.AddDays(-SubscriptionAuditWindow.TrackedDays);
        var recentMovies = await (
                from watched in dbContext.WatchedMovies
                join preference in dbContext.UserWatchPlatformPreferences on watched.UserId equals preference.UserId
                join movie in dbContext.Movies on watched.MovieId equals movie.Id
                where preference.Region != null && preference.ProviderIds.Count > 0
                    && watched.WatchedAt >= since
                    && (watched.WatchedAtPrecision == WatchDatePrecision.Exact
                        || watched.WatchedAtPrecision == WatchDatePrecision.Day)
                    && movie.TmdbId != null
                select new { movie.Id, TmdbId = movie.TmdbId!.Value, movie.Title, Region = preference.Region! })
            .Distinct()
            .ToListAsync(cancellationToken);

        var recentShows = await (
                from watched in dbContext.WatchedEpisodes
                join preference in dbContext.UserWatchPlatformPreferences on watched.UserId equals preference.UserId
                join episode in dbContext.Episodes on watched.EpisodeId equals episode.Id
                join season in dbContext.Seasons on episode.SeasonId equals season.Id
                join show in dbContext.TvShows on season.TvShowId equals show.Id
                where preference.Region != null && preference.ProviderIds.Count > 0
                    && watched.WatchedAt >= since
                    && (watched.WatchedAtPrecision == WatchDatePrecision.Exact
                        || watched.WatchedAtPrecision == WatchDatePrecision.Day)
                    && show.TmdbId != null
                select new { show.Id, TmdbId = show.TmdbId!.Value, show.Title, Region = preference.Region! })
            .Distinct()
            .ToListAsync(cancellationToken);

        // One target per title and region; watchlisted wins when both apply.
        var targets = movies
            .Select(row => new Target(row.Id, null, row.TmdbId, row.Title, row.Region, Watchlisted: true))
            .Concat(shows.Select(row => new Target(null, row.Id, row.TmdbId, row.Title, row.Region, Watchlisted: true)))
            .Concat(recentMovies.Select(row => new Target(row.Id, null, row.TmdbId, row.Title, row.Region, Watchlisted: false)))
            .Concat(recentShows.Select(row => new Target(null, row.Id, row.TmdbId, row.Title, row.Region, Watchlisted: false)))
            .GroupBy(target => (target.MovieId, target.TvShowId, target.Region))
            .Select(group => group.OrderByDescending(target => target.Watchlisted).First())
            .ToList();

        var regions = targets.Select(target => target.Region).Distinct().ToList();
        var snapshots = (await dbContext.WatchAvailabilitySnapshots
                .AsNoTracking()
                .Where(snapshot => regions.Contains(snapshot.Region))
                .ToListAsync(cancellationToken))
            .ToDictionary(snapshot => (snapshot.MovieId ?? snapshot.TvShowId!.Value, snapshot.Region));

        return targets
            .Select(target => (
                Target: target,
                Snapshot: snapshots.GetValueOrDefault((target.MovieId ?? target.TvShowId!.Value, target.Region))))
            .Where(pair => pair.Snapshot is null || pair.Snapshot.CheckedAtUtc <= utcNow - RecheckAfter)
            // The batch size stays the TMDB budget. Unchecked titles first, then watchlist titles
            // (they drive notifications), then the longest wait.
            .OrderBy(pair => pair.Snapshot is null ? 0 : 1)
            .ThenBy(pair => pair.Target.Watchlisted ? 0 : 1)
            .ThenBy(pair => pair.Snapshot?.CheckedAtUtc ?? DateTime.MinValue)
            .Take(maxTitles)
            .ToList();
    }

    private async Task<int> CheckAsync(
        Target target,
        WatchAvailabilitySnapshot? snapshot,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var response = target.MovieId is not null
            ? await watchProviderService.GetMovieWatchProvidersAsync(target.TmdbId, target.Region, cancellationToken)
            : await watchProviderService.GetTvShowWatchProvidersAsync(target.TmdbId, target.Region, cancellationToken);
        var providers = TitleWatchProvidersPresentationFilter.Apply(response).Providers;
        var providerIds = providers.Select(provider => provider.ProviderId).Distinct().Order().ToList();

        // The first sighting is only a baseline: nothing "arrived" as far as we know.
        HashSet<int> added = snapshot is null ? [] : providerIds.Except(snapshot.ProviderIds).ToHashSet();

        if (snapshot is null)
        {
            snapshot = new WatchAvailabilitySnapshot
            {
                Id = Guid.NewGuid(),
                MovieId = target.MovieId,
                TvShowId = target.TvShowId,
                Region = target.Region,
            };
            dbContext.WatchAvailabilitySnapshots.Add(snapshot);
        }
        else
        {
            dbContext.WatchAvailabilitySnapshots.Attach(snapshot);
        }

        snapshot.ProviderIds = providerIds;
        snapshot.CheckedAtUtc = utcNow;

        var created = added.Count == 0 || !target.Watchlisted
            ? 0
            : await AddNotificationsAsync(target, providers, added, utcNow, cancellationToken);

        // Snapshot and notifications commit together, so an arrival is never lost or repeated.
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return created;
    }

    private async Task<int> AddNotificationsAsync(
        Target target,
        IReadOnlyList<WatchProviderResult> providers,
        HashSet<int> added,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var movieId = target.MovieId;
        var tvShowId = target.TvShowId;
        var watchlisted = dbContext.WatchlistItems
            .Where(item => movieId != null ? item.MovieId == movieId : item.TvShowId == tvShowId)
            .Select(item => item.Watchlist.UserId);

        // Movies use WatchedMovies. Shows use any watched episode of that title.
        var subscribers = await dbContext.UserWatchPlatformPreferences
            .AsNoTracking()
            .Where(preference => preference.Region == target.Region
                && watchlisted.Contains(preference.UserId)
                && (movieId != null
                    ? !dbContext.WatchedMovies.Any(watched =>
                        watched.UserId == preference.UserId && watched.MovieId == movieId)
                    : !dbContext.WatchedEpisodes.Any(watched =>
                        watched.UserId == preference.UserId
                        && watched.Episode.Season.TvShowId == tvShowId)))
            .ToListAsync(cancellationToken);

        // At most one alert per title and month, so a catalog that flickers does not spam.
        var windowKey = $"available:{utcNow:yyyy-MM}";
        var alreadyNotified = (await dbContext.UserReleaseNotifications
                .Where(notification => notification.NotificationType == UserReleaseNotificationType.WatchlistAvailable
                    && notification.AggregationWindowKey == windowKey
                    && notification.MovieId == movieId
                    && notification.TvShowId == tvShowId)
                .Select(notification => notification.UserId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var created = 0;
        foreach (var subscriber in subscribers)
        {
            var names = providers
                .Where(provider => added.Contains(provider.ProviderId)
                    && subscriber.ProviderIds.Contains(provider.ProviderId))
                .Select(provider => provider.Name)
                .Distinct()
                .ToList();
            if (names.Count == 0 || alreadyNotified.Contains(subscriber.UserId))
            {
                continue;
            }

            dbContext.UserReleaseNotifications.Add(new UserReleaseNotification
            {
                Id = Guid.NewGuid(),
                UserId = subscriber.UserId,
                MovieId = movieId,
                TvShowId = tvShowId,
                NotificationType = UserReleaseNotificationType.WatchlistAvailable,
                Status = UserReleaseNotificationStatus.Pending,
                AggregationWindowKey = windowKey,
                Title = target.Title.Length > 200 ? target.Title[..200] : target.Title,
                // Only the platform names are stored; the sentence is localized when shown or pushed.
                Body = string.Join(", ", names),
                CreatedAtUtc = utcNow,
            });
            created++;
        }

        return created;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A watchlist availability check failed.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
