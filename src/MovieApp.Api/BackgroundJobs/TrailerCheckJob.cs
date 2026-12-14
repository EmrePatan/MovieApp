using Hangfire;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Services.Trailers;

namespace MovieApp.Api.BackgroundJobs;

public sealed class TrailerCheckJob(
    ITrailerCheckService trailerCheckService,
    ILogger<TrailerCheckJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    [AutomaticRetry(Attempts = 1)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.TrailerCheck,
            async () =>
            {
                var result = await trailerCheckService.RunAsync();

                BackgroundJobLogMessages.LogTrailerCheckCompleted(
                    logger,
                    result.TitlesChecked,
                    result.EventsCreated,
                    result.ProviderFailures);
            });
}
