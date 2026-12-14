using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Infrastructure.Configuration;

namespace MovieApp.Api.BackgroundJobs;

public static class BackgroundJobsServiceCollectionExtensions
{
    public static IServiceCollection AddBackgroundJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<BackgroundJobsOptions>()
            .Bind(configuration.GetSection(BackgroundJobsOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BackgroundJobsOptions>, BackgroundJobsOptionsValidator>();
        services.Configure<CatalogKeywordBackfillOptions>(
            configuration.GetSection(CatalogKeywordBackfillOptions.SectionName));
        services.Configure<MdbListKeywordBackfillOptions>(
            configuration.GetSection(MdbListKeywordBackfillOptions.SectionName));
        services.Configure<CatalogGenreBackfillOptions>(
            configuration.GetSection(CatalogGenreBackfillOptions.SectionName));
        services.Configure<TvUpcomingEpisodeSyncOptions>(
            configuration.GetSection(TvUpcomingEpisodeSyncOptions.SectionName));
        services.Configure<NotificationRetentionOptions>(
            configuration.GetSection(NotificationRetentionOptions.SectionName));
        services.Configure<HotThisWeekTrendingRefreshOptions>(
            configuration.GetSection(HotThisWeekTrendingRefreshOptions.SectionName));
        services.Configure<KeywordCatalogStatisticsOptions>(
            configuration.GetSection(KeywordCatalogStatisticsOptions.SectionName));
        services.Configure<CatalogMetadataFreshnessOptions>(
            configuration.GetSection(CatalogMetadataFreshnessOptions.SectionName));
        services.Configure<SyntheticSocialOptions>(
            configuration.GetSection(SyntheticSocialOptions.SectionName));

        var backgroundJobs = configuration
            .GetSection(BackgroundJobsOptions.SectionName)
            .Get<BackgroundJobsOptions>() ?? new BackgroundJobsOptions();

        if (!backgroundJobs.Enabled)
        {
            services.AddSingleton<IRecurringBackgroundJobRegistrar, NoOpRecurringBackgroundJobRegistrar>();
            return services;
        }

        services.AddSingleton<IRecurringBackgroundJobRegistrar, HangfireRecurringBackgroundJobRegistrar>();

        var postgreSqlOptions = configuration
            .GetSection(PostgreSqlOptions.SectionName)
            .Get<PostgreSqlOptions>() ?? new PostgreSqlOptions();

        var connectionString = postgreSqlOptions.IsConfigured()
            ? postgreSqlOptions.ResolveConnectionString()
            : string.Empty;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "BackgroundJobs.Enabled requires PostgreSql:ConnectionString to be configured.");
        }

        services.AddSingleton<HangfireTerminalFailureLoggingFilter>();

        services.AddHangfire((serviceProvider, config) =>
        {
            config.UseSimpleAssemblyNameTypeSerializer();
            config.UseRecommendedSerializerSettings();
            config.UseFilter(serviceProvider.GetRequiredService<HangfireTerminalFailureLoggingFilter>());
            config.UsePostgreSqlStorage(
                options => options.UseNpgsqlConnection(connectionString),
                new PostgreSqlStorageOptions
                {
                    SchemaName = "hangfire"
                });
        });

        services.AddHangfireServer(options =>
        {
            options.Queues = HangfireServerSettings.Queues;
            options.WorkerCount = HangfireServerSettings.WorkerCount;
        });
        services.AddHostedService<RecurringBackgroundJobsStartup>();

        services.AddScoped<TmdbTvChangesSyncJob>();
        services.AddScoped<TmdbMovieChangesSyncJob>();
        services.AddScoped<HotReleaseCheckJob>();
        services.AddScoped<MovieReleaseCheckJob>();
        services.AddScoped<TrailerCheckJob>();
        services.AddScoped<ReleaseNotificationFanoutJob>();
        services.AddScoped<PushDeliveryPreparationJob>();
        services.AddScoped<PushDispatchJob>();
        services.AddScoped<PushReceiptJob>();
        services.AddScoped<CatalogKeywordBackfillJob>();
        services.AddScoped<ICatalogKeywordBackfillJobEnqueuer, CatalogKeywordBackfillJobEnqueuer>();
        services.AddScoped<MdbListKeywordBackfillJob>();
        services.AddScoped<CatalogGenreBackfillJob>();
        services.AddScoped<TvUpcomingEpisodeSyncJob>();
        services.AddScoped<NotificationInboxCleanupJob>();
        services.AddScoped<WatchRoomCleanupJob>();
        services.AddScoped<AwardLeagueScoringJob>();
        services.AddScoped<HotThisWeekTrendingRefreshJob>();
        services.AddScoped<KeywordCatalogStatisticsRefreshJob>();
        services.AddScoped<CatalogMetadataFreshnessSafetyNetJob>();
        services.AddScoped<SyntheticSocialPlannerJob>();
        services.AddScoped<SyntheticSocialExecutorJob>();

        return services;
    }
}
