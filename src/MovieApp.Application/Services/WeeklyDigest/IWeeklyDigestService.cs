namespace MovieApp.Application.Services.WeeklyDigest;

public sealed record WeeklyDigestRunResult(int Candidates, int Created, int Skipped);

/// <summary>Builds the Sunday-evening recap for users whose local time is inside the send window.</summary>
public interface IWeeklyDigestService
{
    /// <summary>
    /// Creates at most one digest per user and local week. A second run finds the first one and adds nothing.
    /// The caller passes the clock so tests and operators can replay a moment.
    /// </summary>
    Task<WeeklyDigestRunResult> RunAsync(
        DateTime utcNow,
        int batchSize,
        CancellationToken cancellationToken = default);
}
