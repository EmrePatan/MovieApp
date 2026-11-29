using Microsoft.Extensions.Logging;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.SyntheticSocial;

internal static partial class SyntheticSocialLogMessages
{
    [LoggerMessage(
        EventId = 7501,
        Level = LogLevel.Information,
        Message = "Synthetic social bootstrap ready. Active={Active} Lurkers={Lurkers} Follows={Follows} Lists={Lists}")]
    public static partial void LogBootstrapReady(
        ILogger logger,
        int active,
        int lurkers,
        int follows,
        int lists);

    [LoggerMessage(
        EventId = 7502,
        Level = LogLevel.Debug,
        Message = "Skipping synthetic plan action {ActionType}")]
    public static partial void LogPlanActionSkipped(
        ILogger logger,
        Exception exception,
        SyntheticSocialActionType actionType);

    [LoggerMessage(
        EventId = 7503,
        Level = LogLevel.Information,
        Message = "Synthetic social planner enqueued {Count} actions for {Bots} active bots")]
    public static partial void LogPlannerFinished(ILogger logger, int count, int bots);

    [LoggerMessage(
        EventId = 7504,
        Level = LogLevel.Warning,
        Message = "Synthetic action {ActionId} failed")]
    public static partial void LogActionFailed(ILogger logger, Exception exception, Guid actionId);

    [LoggerMessage(
        EventId = 7505,
        Level = LogLevel.Information,
        Message = "Synthetic executor claimed={Claimed} ok={Ok} skipped={Skipped} failed={Failed}")]
    public static partial void LogExecutorFinished(
        ILogger logger,
        int claimed,
        int ok,
        int skipped,
        int failed);

    [LoggerMessage(
        EventId = 7506,
        Level = LogLevel.Warning,
        Message = "Synthetic LLM review generation failed; falling back to templates.")]
    public static partial void LogLlmReviewFailed(ILogger logger, Exception exception);
}
