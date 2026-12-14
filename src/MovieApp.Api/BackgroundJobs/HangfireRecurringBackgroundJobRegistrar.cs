using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;

namespace MovieApp.Api.BackgroundJobs;

public sealed class HangfireRecurringBackgroundJobRegistrar(
    IRecurringJobManager recurringJobManager,
    IOptions<BackgroundJobsOptions> backgroundJobsOptions,
    IOptions<PushNotificationsOptions> pushNotificationsOptions,
    IOptions<CatalogKeywordBackfillOptions> catalogKeywordBackfillOptions,
    IOptions<MdbListKeywordBackfillOptions> mdbListKeywordBackfillOptions,
    IOptions<CatalogGenreBackfillOptions> catalogGenreBackfillOptions,
    IOptions<TvUpcomingEpisodeSyncOptions> tvUpcomingEpisodeSyncOptions,
    IOptions<HotThisWeekTrendingRefreshOptions> hotThisWeekTrendingRefreshOptions,
    IOptions<KeywordCatalogStatisticsOptions> keywordCatalogStatisticsOptions,
    IOptions<CatalogMetadataFreshnessOptions> catalogMetadataFreshnessOptions,
    IOptions<SyntheticSocialOptions> syntheticSocialOptions,
    ILogger<HangfireRecurringBackgroundJobRegistrar> logger) : IRecurringBackgroundJobRegistrar
{
    private static readonly RecurringJobOptions UtcOptions = new()
    {
        TimeZone = TimeZoneInfo.Utc
    };

    public void RegisterRecurringJobs()
    {
        var backgroundJobs = backgroundJobsOptions.Value;
        var pushNotifications = pushNotificationsOptions.Value;

        if (!backgroundJobs.Enabled)
        {
            BackgroundJobLogMessages.LogBackgroundJobsDisabled(logger);
            RemoveAllRecurringJobs();
            return;
        }

        if (backgroundJobs.TmdbChangesEnabled)
        {
            recurringJobManager.AddOrUpdate<TmdbTvChangesSyncJob>(
                RecurringJobIds.TmdbTvChanges,
                job => job.ExecuteAsync(CancellationToken.None),
                backgroundJobs.TmdbTvChangesCron,
                UtcOptions);

            recurringJobManager.AddOrUpdate<TmdbMovieChangesSyncJob>(
                RecurringJobIds.TmdbMovieChanges,
                job => job.ExecuteAsync(CancellationToken.None),
                backgroundJobs.TmdbMovieChangesCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.TmdbTvChanges, "TmdbChangesEnabled=false");
            SkipRecurringJob(RecurringJobIds.TmdbMovieChanges, "TmdbChangesEnabled=false");
        }

        if (backgroundJobs.HotReleaseEnabled)
        {
            recurringJobManager.AddOrUpdate<HotReleaseCheckJob>(
                RecurringJobIds.HotRelease,
                job => job.ExecuteAsync(),
                backgroundJobs.HotReleaseCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.HotRelease, "HotReleaseEnabled=false");
        }

        if (backgroundJobs.MovieReleaseEnabled)
        {
            recurringJobManager.AddOrUpdate<MovieReleaseCheckJob>(
                RecurringJobIds.MovieRelease,
                job => job.ExecuteAsync(),
                backgroundJobs.MovieReleaseCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.MovieRelease, "MovieReleaseEnabled=false");
        }

        if (backgroundJobs.TrailerCheckEnabled)
        {
            recurringJobManager.AddOrUpdate<TrailerCheckJob>(
                RecurringJobIds.TrailerCheck,
                job => job.ExecuteAsync(),
                backgroundJobs.TrailerCheckCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.TrailerCheck, "TrailerCheckEnabled=false");
        }

        if (backgroundJobs.NotificationFanoutEnabled)
        {
            recurringJobManager.AddOrUpdate<ReleaseNotificationFanoutJob>(
                RecurringJobIds.ReleaseFanout,
                job => job.ExecuteAsync(),
                Cron.MinuteInterval(5),
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.ReleaseFanout, "NotificationFanoutEnabled=false");
        }

        if (backgroundJobs.WatchlistAvailabilityEnabled)
        {
            recurringJobManager.AddOrUpdate<WatchlistAvailabilityJob>(
                RecurringJobIds.WatchlistAvailability,
                job => job.ExecuteAsync(),
                "20 * * * *",
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.WatchlistAvailability, "WatchlistAvailabilityEnabled=false");
        }

        if (backgroundJobs.WeeklyDigestEnabled)
        {
            // Hourly, so every time zone meets its Sunday evening. The service decides who is due.
            recurringJobManager.AddOrUpdate<WeeklyDigestJob>(
                RecurringJobIds.WeeklyDigest,
                job => job.ExecuteAsync(),
                "5 * * * *",
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.WeeklyDigest, "WeeklyDigestEnabled=false");
        }

        recurringJobManager.AddOrUpdate<LibraryImportMaintenanceJob>(
            RecurringJobIds.LibraryImportMaintenance,
            job => job.ExecuteAsync(),
            Cron.MinuteInterval(2),
            UtcOptions);

        var pushJobsEnabled = backgroundJobs.PushDeliveryEnabled && pushNotifications.Enabled;

        if (pushJobsEnabled)
        {
            recurringJobManager.AddOrUpdate<PushDeliveryPreparationJob>(
                RecurringJobIds.PushPreparation,
                job => job.ExecuteAsync(),
                Cron.MinuteInterval(5),
                UtcOptions);

            recurringJobManager.AddOrUpdate<PushDispatchJob>(
                RecurringJobIds.PushDispatch,
                job => job.ExecuteAsync(),
                Cron.MinuteInterval(5),
                UtcOptions);

            recurringJobManager.AddOrUpdate<PushReceiptJob>(
                RecurringJobIds.PushReceipts,
                job => job.ExecuteAsync(),
                Cron.MinuteInterval(15),
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.PushPreparation, "PushDeliveryEnabled=false or PushNotifications:Enabled=false");
            SkipRecurringJob(RecurringJobIds.PushDispatch, "PushDeliveryEnabled=false or PushNotifications:Enabled=false");
            SkipRecurringJob(RecurringJobIds.PushReceipts, "PushDeliveryEnabled=false or PushNotifications:Enabled=false");
        }

        if (catalogKeywordBackfillOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<CatalogKeywordBackfillJob>(
                RecurringJobIds.CatalogKeywordBackfill,
                job => job.ExecuteAsync(),
                catalogKeywordBackfillOptions.Value.RecurringCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.CatalogKeywordBackfill, "CatalogKeywordBackfill:Enabled=false");
        }

        if (mdbListKeywordBackfillOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<MdbListKeywordBackfillJob>(
                RecurringJobIds.MdbListKeywordBackfill,
                job => job.ExecuteAsync(),
                mdbListKeywordBackfillOptions.Value.RecurringCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.MdbListKeywordBackfill, "MdbListKeywordBackfill:Enabled=false");
        }

        if (catalogGenreBackfillOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<CatalogGenreBackfillJob>(
                RecurringJobIds.CatalogGenreBackfill,
                job => job.ExecuteAsync(),
                catalogGenreBackfillOptions.Value.RecurringCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(RecurringJobIds.CatalogGenreBackfill, "CatalogGenreBackfill:Enabled=false");
        }

        if (backgroundJobs.TvUpcomingEpisodeSyncEnabled && tvUpcomingEpisodeSyncOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<TvUpcomingEpisodeSyncJob>(
                RecurringJobIds.TvUpcomingEpisodeSync,
                job => job.ExecuteAsync(),
                Cron.Hourly(),
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.TvUpcomingEpisodeSync,
                "TvUpcomingEpisodeSyncEnabled=false or TvUpcomingEpisodeSync:Enabled=false");
        }

        // Always on: deleting expired rooms is part of what the feature promises about their data.
        recurringJobManager.AddOrUpdate<WatchRoomCleanupJob>(
            RecurringJobIds.WatchRoomCleanup,
            job => job.ExecuteAsync(),
            Cron.Hourly(),
            UtcOptions);

        // Always on: cheap when no event is due, and a stuck lock or a stale score is visible to members.
        recurringJobManager.AddOrUpdate<AwardLeagueScoringJob>(
            RecurringJobIds.AwardLeagueScoring,
            job => job.ExecuteAsync(),
            Cron.MinuteInterval(10),
            UtcOptions);

        if (backgroundJobs.NotificationInboxCleanupEnabled)
        {
            recurringJobManager.AddOrUpdate<NotificationInboxCleanupJob>(
                RecurringJobIds.NotificationInboxCleanup,
                job => job.ExecuteAsync(),
                Cron.Daily(),
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.NotificationInboxCleanup,
                "NotificationInboxCleanupEnabled=false");
        }

        if (hotThisWeekTrendingRefreshOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<HotThisWeekTrendingRefreshJob>(
                RecurringJobIds.HotThisWeekTrendingRefresh,
                job => job.ExecuteAsync(),
                hotThisWeekTrendingRefreshOptions.Value.RefreshCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.HotThisWeekTrendingRefresh,
                "HotThisWeekTrendingRefresh:Enabled=false");
        }

        if (keywordCatalogStatisticsOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<KeywordCatalogStatisticsRefreshJob>(
                RecurringJobIds.KeywordCatalogStatisticsRefresh,
                job => job.ExecuteAsync(),
                keywordCatalogStatisticsOptions.Value.RefreshCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.KeywordCatalogStatisticsRefresh,
                "KeywordCatalogStatistics:Enabled=false");
        }

        if (backgroundJobs.CatalogMetadataFreshnessSafetyNetEnabled
            && catalogMetadataFreshnessOptions.Value.SafetyNetEnabled)
        {
            recurringJobManager.AddOrUpdate<CatalogMetadataFreshnessSafetyNetJob>(
                RecurringJobIds.CatalogMetadataFreshnessSafetyNet,
                job => job.ExecuteAsync(),
                catalogMetadataFreshnessOptions.Value.SafetyNetRecurringCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.CatalogMetadataFreshnessSafetyNet,
                "CatalogMetadataFreshnessSafetyNetEnabled=false or CatalogMetadataFreshness:SafetyNetEnabled=false");
        }

        if (syntheticSocialOptions.Value.Enabled)
        {
            recurringJobManager.AddOrUpdate<SyntheticSocialPlannerJob>(
                RecurringJobIds.SyntheticSocialPlanner,
                job => job.ExecuteAsync(),
                syntheticSocialOptions.Value.PlannerCron,
                UtcOptions);

            recurringJobManager.AddOrUpdate<SyntheticSocialExecutorJob>(
                RecurringJobIds.SyntheticSocialExecutor,
                job => job.ExecuteAsync(),
                syntheticSocialOptions.Value.ExecutorCron,
                UtcOptions);
        }
        else
        {
            SkipRecurringJob(
                RecurringJobIds.SyntheticSocialPlanner,
                "SyntheticSocial:Enabled=false");
            SkipRecurringJob(
                RecurringJobIds.SyntheticSocialExecutor,
                "SyntheticSocial:Enabled=false");
        }
    }

    public void RemoveAllRecurringJobs()
    {
        foreach (var jobId in RecurringJobIds.All)
        {
            recurringJobManager.RemoveIfExists(jobId);
        }
    }

    private void SkipRecurringJob(string jobId, string reason)
    {
        BackgroundJobLogMessages.LogRecurringJobRegistrationSkipped(logger, jobId, reason);
        recurringJobManager.RemoveIfExists(jobId);
    }
}
