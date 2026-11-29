using Hangfire;
using MovieApp.Application.Abstractions.SyntheticSocial;

namespace MovieApp.Api.BackgroundJobs;

public sealed class SyntheticSocialPlannerJob(
    ISyntheticSocialPlannerService plannerService,
    ILogger<SyntheticSocialPlannerJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 30 * 60)]
    [AutomaticRetry(Attempts = 1)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.SyntheticSocialPlanner,
            async () =>
            {
                var result = await plannerService.PlanAsync(CancellationToken.None);
                logger.LogInformation(
                    "SyntheticSocialPlanner finished. Enqueued={Enqueued} Bots={Bots}",
                    result.ActionsEnqueued,
                    result.BotsConsidered);
            });
}
