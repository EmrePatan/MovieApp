using Hangfire;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Services.WatchRooms;

namespace MovieApp.Api.BackgroundJobs;

/// <summary>Expired rooms already answer 404; this removes their data.</summary>
public sealed partial class WatchRoomCleanupJob(
    IWatchRoomService rooms,
    ILogger<WatchRoomCleanupJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 10)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.WatchRoomCleanup,
            async () =>
            {
                var deleted = await rooms.DeleteExpiredAsync(CancellationToken.None);
                LogDeleted(logger, deleted);
            });

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired watch rooms.")]
    private static partial void LogDeleted(ILogger logger, int count);
}
