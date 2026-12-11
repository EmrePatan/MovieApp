using Hangfire;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Services.AwardLeague;

namespace MovieApp.Api.BackgroundJobs;

/// <summary>
/// Locks award events whose pick deadline passed and re-scores events whose winners changed. The ops
/// tool scores at once; this is the safety net when it stopped half-way or winners were corrected.
/// </summary>
public sealed partial class AwardLeagueScoringJob(
    IAwardScoringService scoring,
    ILogger<AwardLeagueScoringJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 10)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.AwardLeagueScoring,
            async () =>
            {
                var sweep = await scoring.RunDueAsync(CancellationToken.None);
                LogSweep(logger, sweep.EventsLocked, sweep.EventsScored);
            });

    [LoggerMessage(Level = LogLevel.Information, Message = "Award league: locked {Locked} events, scored {Scored} events.")]
    private static partial void LogSweep(ILogger logger, int locked, int scored);
}
