using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.WatchlistAvailability;

namespace MovieApp.Api.BackgroundJobs;

public sealed partial class WatchlistAvailabilityJob(
    IWatchlistAvailabilityService service,
    IOptions<BackgroundJobsOptions> options,
    ILogger<WatchlistAvailabilityJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 5 * 60)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.WatchlistAvailability,
            async () =>
            {
                var result = await service.RunAsync(Math.Max(1, options.Value.WatchlistAvailabilityBatchSize));
                LogCompleted(logger, result.Checked, result.NotificationsCreated, result.Failed);
            });

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Watchlist availability checked {CheckedCount} titles, created {CreatedCount} notifications, {FailedCount} failed.")]
    private static partial void LogCompleted(ILogger logger, int checkedCount, int createdCount, int failedCount);
}
