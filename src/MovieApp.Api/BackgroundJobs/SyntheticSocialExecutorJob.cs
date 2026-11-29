using Hangfire;
using MovieApp.Application.Abstractions.SyntheticSocial;

namespace MovieApp.Api.BackgroundJobs;

public sealed class SyntheticSocialExecutorJob(
    ISyntheticSocialExecutorService executorService,
    ILogger<SyntheticSocialExecutorJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 15 * 60)]
    [AutomaticRetry(Attempts = 1)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.SyntheticSocialExecutor,
            async () =>
            {
                var result = await executorService.ExecuteDueAsync(CancellationToken.None);
                BackgroundJobLogMessages.LogSyntheticSocialExecutorFinished(
                    logger,
                    result.Claimed,
                    result.Succeeded,
                    result.Skipped,
                    result.Failed);
            });
}
