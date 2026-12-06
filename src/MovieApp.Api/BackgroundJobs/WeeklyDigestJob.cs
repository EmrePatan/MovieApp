using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.WeeklyDigest;

namespace MovieApp.Api.BackgroundJobs;

public sealed partial class WeeklyDigestJob(
    IWeeklyDigestService service,
    IOptions<BackgroundJobsOptions> options,
    ILogger<WeeklyDigestJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 5 * 60)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.WeeklyDigest,
            async () =>
            {
                var result = await service.RunAsync(
                    DateTime.UtcNow,
                    Math.Max(1, options.Value.WeeklyDigestBatchSize));
                LogCompleted(logger, result.Candidates, result.Created, result.Skipped);
            });

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Weekly digest looked at {CandidateCount} users in their send window, created {CreatedCount}, skipped {SkippedCount}.")]
    private static partial void LogCompleted(ILogger logger, int candidateCount, int createdCount, int skippedCount);
}
