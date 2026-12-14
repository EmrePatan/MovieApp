using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Application.Services.StreamingLeaving;
using MovieApp.Application.Services.WeeklyDigest;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Preferences;

public sealed partial class WeeklyDigestService(
    ApplicationDbContext dbContext,
    ILogger<WeeklyDigestService> logger) : IWeeklyDigestService
{
    private const int LeavingLookaheadDays = 9;
    private const int LookbackDays = 7;

    private sealed record DueUser(Guid UserId, TimeZoneInfo Zone);

    private sealed record LeavingCandidate(CatalogContentType Type, Guid ContentId, string ServiceName, DateTime LeavesAtUtc);

    public async Task<WeeklyDigestRunResult> RunAsync(
        DateTime utcNow,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        utcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var due = await GetDueUsersAsync(utcNow, cancellationToken);
        var created = 0;
        var skipped = 0;

        foreach (var chunk in due.Chunk(Math.Max(1, batchSize)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var chunkCreated = await ProcessAsync(chunk, utcNow, cancellationToken);
                created += chunkCreated;
                skipped += chunk.Length - chunkCreated;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Nothing was stored for this chunk, so the next hourly run inside the window retries it.
                LogChunkFailed(logger, exception);
                dbContext.ChangeTracker.Clear();
                skipped += chunk.Length;
            }
        }

        return new WeeklyDigestRunResult(due.Count, created, skipped);
    }

    /// <summary>
    /// Users with a device that reports a time zone, the switch on, no digest in the last six days, and a
    /// local clock inside the send window. The zone comes from the device seen most recently.
    /// </summary>
    private async Task<List<DueUser>> GetDueUsersAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var recentCutoff = utcNow.AddDays(-6);
        var devices = await dbContext.PushDevices
            .AsNoTracking()
            .Where(device => device.IsActive && device.TimeZone != null)
            .Where(device => !dbContext.UserNotificationPreferences.Any(preference =>
                preference.UserId == device.UserId && !preference.WeeklyDigestPushEnabled))
            .Where(device => !dbContext.UserReleaseNotifications.Any(notification =>
                notification.UserId == device.UserId
                && notification.NotificationType == UserReleaseNotificationType.WeeklyDigest
                && notification.CreatedAtUtc > recentCutoff))
            .Select(device => new { device.UserId, device.TimeZone, device.LastSeenAtUtc, device.UpdatedAtUtc })
            .ToListAsync(cancellationToken);

        var due = new List<DueUser>();
        foreach (var group in devices.GroupBy(device => device.UserId))
        {
            var latest = group
                .OrderByDescending(device => device.LastSeenAtUtc ?? device.UpdatedAtUtc)
                .First();
            if (WeeklyDigestSchedule.TryGetZone(latest.TimeZone, out var zone)
                && WeeklyDigestSchedule.IsSendWindow(utcNow, zone))
            {
                due.Add(new DueUser(group.Key, zone));
            }
        }

        return due;
    }

    private async Task<int> ProcessAsync(
        IReadOnlyList<DueUser> users,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var userIds = users.Select(user => user.UserId).ToList();
        var since = utcNow.AddDays(-LookbackDays);

        var platformPreferences = await dbContext.UserWatchPlatformPreferences
            .AsNoTracking()
            .Where(preference => userIds.Contains(preference.UserId))
            .ToDictionaryAsync(preference => preference.UserId, cancellationToken);

        var watchedMovies = await dbContext.WatchedMovies
            .AsNoTracking()
            .Where(watched => userIds.Contains(watched.UserId) && watched.WatchedAt >= since && watched.WatchedAt <= utcNow)
            .GroupBy(watched => watched.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.UserId, row => row.Count, cancellationToken);
        var watchedEpisodes = await dbContext.WatchedEpisodes
            .AsNoTracking()
            .Where(watched => userIds.Contains(watched.UserId) && watched.WatchedAt >= since && watched.WatchedAt <= utcNow)
            .GroupBy(watched => watched.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.UserId, row => row.Count, cancellationToken);

        var heldBack = await dbContext.PushNotificationDeliveries
            .AsNoTracking()
            .Where(delivery => delivery.LastErrorCode == PushNoisePolicy.DailyCapCode
                && delivery.CreatedAtUtc >= since
                && userIds.Contains(delivery.UserReleaseNotification.UserId))
            .Select(delivery => new { delivery.UserReleaseNotification.UserId, delivery.UserReleaseNotificationId })
            .Distinct()
            .ToListAsync(cancellationToken);
        var newsByUser = heldBack.GroupBy(row => row.UserId).ToDictionary(group => group.Key, group => group.Count());

        var leavingByUser = await FindLeavingAsync(userIds, platformPreferences, utcNow, cancellationToken);
        var episodesByUser = await FindNewEpisodesAsync(users, utcNow, cancellationToken);

        var movieNameIds = leavingByUser.Values
            .Where(list => list.Count > 0 && list[0].Type == CatalogContentType.Movie)
            .Select(list => list[0].ContentId)
            .Distinct()
            .ToList();
        var tvNameIds = leavingByUser.Values
            .Where(list => list.Count > 0 && list[0].Type == CatalogContentType.Tv)
            .Select(list => list[0].ContentId)
            .Concat(episodesByUser.Values
                .Where(shows => shows.Count == 1)
                .Select(shows => shows.Keys.Single()))
            .Distinct()
            .ToList();
        var movieNames = await dbContext.Movies
            .AsNoTracking()
            .Where(movie => movieNameIds.Contains(movie.Id))
            .ToDictionaryAsync(movie => movie.Id, movie => movie.Title, cancellationToken);
        var tvNames = await dbContext.TvShows
            .AsNoTracking()
            .Where(show => tvNameIds.Contains(show.Id))
            .ToDictionaryAsync(show => show.Id, show => show.Title, cancellationToken);

        var created = 0;
        foreach (var user in users)
        {
            var leaving = leavingByUser.GetValueOrDefault(user.UserId) ?? [];
            var episodes = episodesByUser.GetValueOrDefault(user.UserId) ?? [];

            WeeklyDigestLeaving? soonest = null;
            if (leaving.Count > 0)
            {
                var first = leaving[0];
                var names = first.Type == CatalogContentType.Movie ? movieNames : tvNames;
                if (names.TryGetValue(first.ContentId, out var name))
                {
                    soonest = new WeeklyDigestLeaving(
                        WeeklyDigestPayload.TrimName(name),
                        WeeklyDigestPayload.TrimName(first.ServiceName),
                        Math.Max(1, (int)Math.Ceiling((first.LeavesAtUtc - utcNow).TotalDays)),
                        first.Type == CatalogContentType.Movie ? "movie" : "tv",
                        first.ContentId);
                }
            }

            WeeklyDigestShow? show = null;
            if (episodes.Count == 1)
            {
                var showId = episodes.Keys.Single();
                if (tvNames.TryGetValue(showId, out var showName))
                {
                    show = new WeeklyDigestShow(WeeklyDigestPayload.TrimName(showName), showId);
                }
            }

            // A title that vanished from the catalog since the check cannot be named, so it is not counted.
            var leavingCount = soonest is null ? 0 : leaving.Count;
            var payload = new WeeklyDigestPayload(
                watchedMovies.GetValueOrDefault(user.UserId) + watchedEpisodes.GetValueOrDefault(user.UserId),
                leavingCount,
                soonest,
                episodes.Values.Sum(),
                episodes.Count,
                show,
                newsByUser.GetValueOrDefault(user.UserId));

            if (!payload.HasContent)
            {
                continue;
            }

            created += await InsertAsync(user, payload, utcNow, cancellationToken);
        }

        return created;
    }

    /// <summary>
    /// Per user, the titles of their own lists that leave a platform in their region within the next days,
    /// soonest first. Titles they already watched are left out.
    /// </summary>
    private async Task<Dictionary<Guid, List<LeavingCandidate>>> FindLeavingAsync(
        List<Guid> userIds,
        Dictionary<Guid, Domain.Entities.UserWatchPlatformPreference> platformPreferences,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, List<LeavingCandidate>>();
        var regions = platformPreferences.Values
            .Where(preference => !string.IsNullOrEmpty(preference.Region))
            .Select(preference => preference.Region!)
            .Distinct()
            .ToList();
        if (regions.Count == 0)
        {
            return result;
        }

        var until = utcNow.AddDays(LeavingLookaheadDays);
        var leavingItems = await dbContext.StreamingLeavingItems
            .AsNoTracking()
            .Where(item => regions.Contains(item.Region) && item.LeavesAtUtc > utcNow && item.LeavesAtUtc <= until)
            .ToListAsync(cancellationToken);
        if (leavingItems.Count == 0)
        {
            return result;
        }

        var movieIds = leavingItems.Where(item => item.MediaType == CatalogContentType.Movie)
            .Select(item => item.ContentId).Distinct().ToList();
        var tvIds = leavingItems.Where(item => item.MediaType == CatalogContentType.Tv)
            .Select(item => item.ContentId).Distinct().ToList();

        var listed = await (
                from item in dbContext.WatchlistItems.AsNoTracking()
                join list in dbContext.Watchlists.AsNoTracking() on item.WatchlistId equals list.Id
                where userIds.Contains(list.UserId)
                    && ((item.MovieId != null && movieIds.Contains(item.MovieId.Value))
                        || (item.TvShowId != null && tvIds.Contains(item.TvShowId.Value)))
                select new { list.UserId, item.MovieId, item.TvShowId })
            .Distinct()
            .ToListAsync(cancellationToken);
        if (listed.Count == 0)
        {
            return result;
        }

        var watchedMovieKeys = (await dbContext.WatchedMovies
                .AsNoTracking()
                .Where(watched => userIds.Contains(watched.UserId) && movieIds.Contains(watched.MovieId))
                .Select(watched => new { watched.UserId, watched.MovieId })
                .ToListAsync(cancellationToken))
            .Select(row => (row.UserId, row.MovieId))
            .ToHashSet();
        // A show counts as started when any of its episodes was watched, as in the availability alerts.
        var watchedShowKeys = (await dbContext.WatchedEpisodes
                .AsNoTracking()
                .Where(watched => userIds.Contains(watched.UserId) && tvIds.Contains(watched.Episode.Season.TvShowId))
                .Select(watched => new { watched.UserId, TvShowId = watched.Episode.Season.TvShowId })
                .Distinct()
                .ToListAsync(cancellationToken))
            .Select(row => (row.UserId, row.TvShowId))
            .ToHashSet();

        var listedMovies = listed.Where(row => row.MovieId != null)
            .Select(row => (row.UserId, MovieId: row.MovieId!.Value)).ToHashSet();
        var listedShows = listed.Where(row => row.TvShowId != null)
            .Select(row => (row.UserId, TvShowId: row.TvShowId!.Value)).ToHashSet();

        foreach (var userId in userIds)
        {
            if (!platformPreferences.TryGetValue(userId, out var preference) || string.IsNullOrEmpty(preference.Region))
            {
                continue;
            }

            var candidates = leavingItems
                .Where(item => item.Region == preference.Region)
                // No platforms picked means every service counts: the list is the filter.
                .Where(item => preference.ProviderIds.Count == 0
                    || StreamingPlatformMap.Matches(item.ServiceId, preference.ProviderIds))
                .Where(item => item.MediaType == CatalogContentType.Movie
                    ? listedMovies.Contains((userId, item.ContentId)) && !watchedMovieKeys.Contains((userId, item.ContentId))
                    : listedShows.Contains((userId, item.ContentId)) && !watchedShowKeys.Contains((userId, item.ContentId)))
                .GroupBy(item => (item.MediaType, item.ContentId))
                .Select(group => group.MinBy(item => item.LeavesAtUtc)!)
                .OrderBy(item => item.LeavesAtUtc)
                .Select(item => new LeavingCandidate(item.MediaType, item.ContentId, item.ServiceName, item.LeavesAtUtc))
                .ToList();

            if (candidates.Count > 0)
            {
                result[userId] = candidates;
            }
        }

        return result;
    }

    /// <summary>
    /// Per user and followed show, the episodes that aired in the user's last seven local days and were not
    /// watched. Shows whose new-episode alerts the user turned off are left out.
    /// </summary>
    private async Task<Dictionary<Guid, Dictionary<Guid, int>>> FindNewEpisodesAsync(
        IReadOnlyList<DueUser> users,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, Dictionary<Guid, int>>();
        var userIds = users.Select(user => user.UserId).ToList();

        var follows = await dbContext.CatalogFollows
            .AsNoTracking()
            .Where(follow => userIds.Contains(follow.UserId)
                && follow.ContentType == CatalogContentType.Tv
                && follow.NotifyNewEpisodes)
            .Select(follow => new { follow.UserId, ShowId = follow.ContentId })
            .ToListAsync(cancellationToken);
        if (follows.Count == 0)
        {
            return result;
        }

        var showIds = follows.Select(follow => follow.ShowId).Distinct().ToList();
        var widest = DateOnly.FromDateTime(utcNow.AddDays(-LookbackDays - 1));
        var latest = DateOnly.FromDateTime(utcNow.AddDays(1));
        var episodes = await dbContext.Episodes
            .AsNoTracking()
            .Where(episode => episode.AirDate != null
                && episode.AirDate >= widest
                && episode.AirDate <= latest
                && episode.Season.SeasonNumber > 0
                && showIds.Contains(episode.Season.TvShowId))
            .Select(episode => new { episode.Id, ShowId = episode.Season.TvShowId, AirDate = episode.AirDate!.Value })
            .ToListAsync(cancellationToken);
        if (episodes.Count == 0)
        {
            return result;
        }

        var episodeIds = episodes.Select(episode => episode.Id).ToList();
        var watched = (await dbContext.WatchedEpisodes
                .AsNoTracking()
                .Where(row => userIds.Contains(row.UserId) && episodeIds.Contains(row.EpisodeId))
                .Select(row => new { row.UserId, row.EpisodeId })
                .ToListAsync(cancellationToken))
            .Select(row => (row.UserId, row.EpisodeId))
            .ToHashSet();

        foreach (var user in users)
        {
            var localToday = DateOnly.FromDateTime(WeeklyDigestSchedule.ToLocal(utcNow, user.Zone));
            var from = localToday.AddDays(-LookbackDays);
            var followed = follows.Where(follow => follow.UserId == user.UserId)
                .Select(follow => follow.ShowId).ToHashSet();

            var perShow = episodes
                .Where(episode => followed.Contains(episode.ShowId)
                    && episode.AirDate >= from
                    && episode.AirDate <= localToday
                    && !watched.Contains((user.UserId, episode.Id)))
                .GroupBy(episode => episode.ShowId)
                .ToDictionary(group => group.Key, group => group.Count());

            if (perShow.Count > 0)
            {
                result[user.UserId] = perShow;
            }
        }

        return result;
    }

    /// <summary>
    /// A conflict means this user already has the digest for this local week, so a repeated run adds nothing.
    /// The row is born read: it is push-only and must not count as an unread inbox item.
    /// </summary>
    private async Task<int> InsertAsync(
        DueUser user,
        WeeklyDigestPayload payload,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var type = UserReleaseNotificationType.WeeklyDigest.ToString();
        var status = UserReleaseNotificationStatus.Pending.ToString();
        var windowKey = WeeklyDigestSchedule.WindowKey(utcNow, user.Zone);
        var body = payload.ToJson();

        return await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO user_release_notifications (
                 "Id", "UserId", "TvShowId", "MovieId", "NotificationType", "Status",
                 "AggregationWindowKey", "Title", "Body", "CreatedAtUtc", "ReadAtUtc")
             VALUES ({id}, {user.UserId}, NULL, NULL, {type}, {status}, {windowKey}, NULL, {body}, {utcNow}, {utcNow})
             ON CONFLICT DO NOTHING
             """,
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A weekly digest chunk failed.")]
    private static partial void LogChunkFailed(ILogger logger, Exception exception);
}
