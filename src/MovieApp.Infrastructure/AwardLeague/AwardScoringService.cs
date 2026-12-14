using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

public sealed partial class AwardScoringService(
    ApplicationDbContext dbContext,
    IInsightsCache insightsCache,
    ILogger<AwardScoringService> logger) : IAwardScoringService
{
    /// <summary>Same key the winners update takes, so scoring never reads half-entered winners.</summary>
    public static string EventLockKey(Guid eventId) => $"award-event:{eventId:N}";

    public async Task<int> ScoreEventAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var scored = 0;
        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            var lockKey = EventLockKey(eventId);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                ct);

            await dbContext.AwardEventResults.Where(result => result.EventId == eventId).ExecuteDeleteAsync(ct);

            // Only members who are active and not synthetic count. Private profiles count too: the
            // leaderboard hides who they are, not that they played.
            // RANK() gives 1, 1, 3 for ties; RANK() over ascending score minus one is the number of
            // players with a strictly lower score.
            scored = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                WITH picks AS (
                    SELECT p."UserId" AS user_id,
                           COALESCE(SUM(c."Points") FILTER (WHERE n."IsWinner"), 0)::int AS score,
                           COUNT(*) FILTER (WHERE n."IsWinner")::int AS correct,
                           COUNT(*)::int AS picks
                    FROM award_predictions p
                    JOIN award_nominees n ON n."Id" = p."NomineeId"
                    JOIN award_categories c ON c."Id" = p."CategoryId"
                    JOIN users u ON u."Id" = p."UserId"
                    WHERE p."EventId" = {eventId} AND u."IsActive" AND NOT u."IsBot"
                    GROUP BY p."UserId"
                ), ranked AS (
                    SELECT user_id, score, correct, picks,
                           RANK() OVER (ORDER BY score DESC)::int AS rank,
                           (RANK() OVER (ORDER BY score ASC) - 1)::bigint AS below,
                           COUNT(*) OVER ()::bigint AS total
                    FROM picks
                )
                INSERT INTO award_event_results
                    ("EventId", "UserId", "Score", "CorrectCount", "PickCount", "Rank", "Percentile", "ComputedAtUtc")
                SELECT {eventId}, user_id, score, correct, picks, rank, (below * 100 / total)::int, clock_timestamp()
                FROM ranked
                """,
                ct);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE award_events SET "ScoredAtUtc" = clock_timestamp(), "UpdatedAtUtc" = clock_timestamp()
                WHERE "Id" = {eventId}
                """,
                ct);
        }, cancellationToken);

        // Achievements are cached with the insights; a new or changed result must show up now.
        var players = await dbContext.AwardPredictions.AsNoTracking()
            .Where(prediction => prediction.EventId == eventId)
            .Select(prediction => prediction.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var userId in players)
        {
            await insightsCache.InvalidateForUserAsync(userId, cancellationToken);
        }

        LogScored(logger, eventId, scored);
        return scored;
    }

    public async Task<AwardScoringSweep> RunDueAsync(CancellationToken cancellationToken = default)
    {
        var locked = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE award_events SET "Status" = {(int)AwardEventStatus.Locked}, "UpdatedAtUtc" = now()
            WHERE "Status" = {(int)AwardEventStatus.Open} AND "PredictionsLockAtUtc" <= now()
            """,
            cancellationToken);

        var due = await dbContext.AwardEvents.AsNoTracking()
            .Where(awardEvent => awardEvent.Status == AwardEventStatus.Scored
                && awardEvent.ScoringRequestedAtUtc != null
                && (awardEvent.ScoredAtUtc == null || awardEvent.ScoredAtUtc < awardEvent.ScoringRequestedAtUtc))
            .Select(awardEvent => awardEvent.Id)
            .ToListAsync(cancellationToken);

        foreach (var eventId in due)
        {
            await ScoreEventAsync(eventId, cancellationToken);
        }

        return new AwardScoringSweep(locked, due.Count);
    }

    [LoggerMessage(EventId = 7461, Level = LogLevel.Information, Message = "Scored award event {EventId}: {Players} players")]
    private static partial void LogScored(ILogger logger, Guid eventId, int players);
}
