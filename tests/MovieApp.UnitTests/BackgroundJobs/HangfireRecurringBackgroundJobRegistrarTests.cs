using Hangfire;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MovieApp.Api.BackgroundJobs;
using MovieApp.Application.Configuration;

namespace MovieApp.UnitTests.BackgroundJobs;

public sealed class HangfireRecurringBackgroundJobRegistrarTests
{
    [Fact]
    public void RegisterRecurringJobs_UsesStableJobIdsAndUtcCadences()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true);

        registrar.RegisterRecurringJobs();

        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.TmdbTvChanges && entry.Cron == "20 */6 * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.TmdbMovieChanges && entry.Cron == "5 */6 * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.HotRelease && entry.Cron == "10 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.MovieRelease && entry.Cron == "25 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.ReleaseFanout && entry.Cron == Cron.MinuteInterval(5));
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.PushPreparation && entry.Cron == Cron.MinuteInterval(5));
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.PushDispatch && entry.Cron == Cron.MinuteInterval(5));
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.PushReceipts && entry.Cron == Cron.MinuteInterval(15));
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.NotificationInboxCleanup && entry.Cron == Cron.Daily());
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.WatchRoomCleanup && entry.Cron == Cron.Hourly());
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.AwardLeagueScoring && entry.Cron == Cron.MinuteInterval(10));
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.HotThisWeekTrendingRefresh && entry.Cron == "0 * * * *");
    }

    [Fact]
    public void RegisterRecurringJobs_WhenDisabled_RemovesAllJobs()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(manager, enabled: false, pushEnabled: true);

        registrar.RegisterRecurringJobs();

        Assert.Equal(RecurringJobIds.All.Count, manager.Removed.Count);
        Assert.Empty(manager.AddedOrUpdated);
    }

    [Fact]
    public void RegisterRecurringJobs_WhenPushNotificationsDisabled_OmitsPushJobs()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(manager, enabled: true, pushEnabled: false);

        registrar.RegisterRecurringJobs();

        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.PushPreparation);
        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.PushDispatch);
        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.PushReceipts);
        Assert.Contains(RecurringJobIds.PushPreparation, manager.Removed);
    }

    [Fact]
    public void RegisterRecurringJobs_IsIdempotent()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(manager, enabled: true, pushEnabled: true);

        registrar.RegisterRecurringJobs();
        registrar.RegisterRecurringJobs();

        Assert.Equal(16, manager.AddedOrUpdated.Count);
    }

    [Fact]
    public void RegisterRecurringJobs_WhenKeywordBackfillEnabled_RegistersCatalogKeywordBackfillJob()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            keywordBackfillEnabled: true);

        registrar.RegisterRecurringJobs();

        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.CatalogKeywordBackfill &&
                     entry.Cron == "0 * * * *");
    }

    [Fact]
    public void RegisterRecurringJobs_WhenKeywordBackfillDisabled_RemovesCatalogKeywordBackfillJob()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            keywordBackfillEnabled: false);

        registrar.RegisterRecurringJobs();

        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.CatalogKeywordBackfill);
        Assert.Contains(RecurringJobIds.CatalogKeywordBackfill, manager.Removed);
    }

    [Fact]
    public void RegisterRecurringJobs_WhenTvUpcomingEpisodeSyncEnabled_RegistersTvUpcomingEpisodeSyncJob()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            tvUpcomingEpisodeSyncEnabled: true);

        registrar.RegisterRecurringJobs();

        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.TvUpcomingEpisodeSync &&
                     entry.Cron == Cron.Hourly());
    }

    [Fact]
    public void RegisterRecurringJobs_UsesConfiguredCronValuesOverDefaults()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            tmdbMovieChangesCron: "7 */6 * * *",
            tmdbTvChangesCron: "22 */6 * * *",
            hotReleaseCron: "12 * * * *",
            movieReleaseCron: "27 * * * *");

        registrar.RegisterRecurringJobs();

        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.TmdbMovieChanges && entry.Cron == "7 */6 * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.TmdbTvChanges && entry.Cron == "22 */6 * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.HotRelease && entry.Cron == "12 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.MovieRelease && entry.Cron == "27 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.HotThisWeekTrendingRefresh && entry.Cron == "0 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.CatalogMetadataFreshnessSafetyNet &&
                     entry.Cron == "0 */2 * * *");
    }

    [Fact]
    public void RegisterRecurringJobs_WhenTmdbChangesDisabled_RemovesMovieAndTvChangesJobs()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            tmdbChangesEnabled: false);

        registrar.RegisterRecurringJobs();

        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.TmdbTvChanges);
        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.TmdbMovieChanges);
        Assert.Contains(RecurringJobIds.TmdbTvChanges, manager.Removed);
        Assert.Contains(RecurringJobIds.TmdbMovieChanges, manager.Removed);
    }

    [Fact]
    public void RegisterRecurringJobs_WhenTvUpcomingEpisodeSyncDisabled_RemovesTvUpcomingEpisodeSyncJob()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            tvUpcomingEpisodeSyncEnabled: false);

        registrar.RegisterRecurringJobs();

        Assert.DoesNotContain(manager.AddedOrUpdated, entry => entry.JobId == RecurringJobIds.TvUpcomingEpisodeSync);
        Assert.Contains(RecurringJobIds.TvUpcomingEpisodeSync, manager.Removed);
    }

    private static HangfireRecurringBackgroundJobRegistrar CreateRegistrar(
        FakeRecurringJobManager manager,
        bool enabled,
        bool pushEnabled,
        bool keywordBackfillEnabled = false,
        bool genreBackfillEnabled = false,
        bool tvUpcomingEpisodeSyncEnabled = false,
        bool tmdbChangesEnabled = true,
        bool syntheticSocialEnabled = false,
        string? tmdbMovieChangesCron = null,
        string? tmdbTvChangesCron = null,
        string? hotReleaseCron = null,
        string? movieReleaseCron = null)
    {
        var backgroundJobs = new BackgroundJobsOptions
        {
            Enabled = enabled,
            TmdbChangesEnabled = tmdbChangesEnabled,
            HotReleaseEnabled = true,
            TvUpcomingEpisodeSyncEnabled = tvUpcomingEpisodeSyncEnabled,
            NotificationFanoutEnabled = true,
            PushDeliveryEnabled = true,
            NotificationInboxCleanupEnabled = true
        };

        if (tmdbMovieChangesCron is not null)
        {
            backgroundJobs.TmdbMovieChangesCron = tmdbMovieChangesCron;
        }

        if (tmdbTvChangesCron is not null)
        {
            backgroundJobs.TmdbTvChangesCron = tmdbTvChangesCron;
        }

        if (hotReleaseCron is not null)
        {
            backgroundJobs.HotReleaseCron = hotReleaseCron;
        }

        if (movieReleaseCron is not null)
        {
            backgroundJobs.MovieReleaseCron = movieReleaseCron;
        }

        return new HangfireRecurringBackgroundJobRegistrar(
            manager,
            Options.Create(backgroundJobs),
            Options.Create(new PushNotificationsOptions
            {
                Enabled = pushEnabled
            }),
            Options.Create(new CatalogKeywordBackfillOptions
            {
                Enabled = keywordBackfillEnabled,
                RecurringCron = "0 * * * *"
            }),
            Options.Create(new MdbListKeywordBackfillOptions
            {
                Enabled = false,
                RecurringCron = "0 * * * *"
            }),
            Options.Create(new CatalogGenreBackfillOptions
            {
                Enabled = genreBackfillEnabled,
                RecurringCron = "0 * * * *"
            }),
            Options.Create(new TvUpcomingEpisodeSyncOptions
            {
                Enabled = tvUpcomingEpisodeSyncEnabled
            }),
            Options.Create(new HotThisWeekTrendingRefreshOptions
            {
                Enabled = true,
                RefreshCron = "0 * * * *"
            }),
            Options.Create(new KeywordCatalogStatisticsOptions
            {
                Enabled = true,
                RefreshCron = "0 3 * * *"
            }),
            Options.Create(new CatalogMetadataFreshnessOptions
            {
                SafetyNetEnabled = true,
                SafetyNetRecurringCron = "0 */2 * * *"
            }),
            Options.Create(new SyntheticSocialOptions
            {
                Enabled = syntheticSocialEnabled,
                PlannerCron = "7 * * * *",
                ExecutorCron = "*/5 * * * *"
            }),
            NullLogger<HangfireRecurringBackgroundJobRegistrar>.Instance);
    }

    [Fact]
    public void RegisterRecurringJobs_WhenSyntheticSocialEnabled_RegistersPlannerAndExecutor()
    {
        var manager = new FakeRecurringJobManager();
        var registrar = CreateRegistrar(
            manager,
            enabled: true,
            pushEnabled: true,
            syntheticSocialEnabled: true);

        registrar.RegisterRecurringJobs();

        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.SyntheticSocialPlanner && entry.Cron == "7 * * * *");
        Assert.Contains(
            manager.AddedOrUpdated,
            entry => entry.JobId == RecurringJobIds.SyntheticSocialExecutor && entry.Cron == "*/5 * * * *");
    }
}
