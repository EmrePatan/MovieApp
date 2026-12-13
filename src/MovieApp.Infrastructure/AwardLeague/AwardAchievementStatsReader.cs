using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

public sealed class AwardAchievementStatsReader(ApplicationDbContext dbContext) : IAwardAchievementStatsReader
{
    public const int TopTenPercentile = 90;

    public async Task<AwardAchievementStats> GetStatsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        // Same members the leaderboard counts: inactive and synthetic accounts earn nothing.
        var counts = await dbContext.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.IsActive && !user.IsBot)
            .Select(user => new
            {
                CompleteBallots = dbContext.AwardEvents.Count(awardEvent =>
                    awardEvent.Status != AwardEventStatus.Draft
                    && awardEvent.Categories.Count > 0
                    && dbContext.AwardPredictions.Count(prediction =>
                        prediction.EventId == awardEvent.Id && prediction.UserId == userId) == awardEvent.Categories.Count),
                CorrectCalls = dbContext.AwardEventResults
                    .Where(result => result.UserId == userId)
                    .Sum(result => result.CorrectCount),
                TopTenFinishes = dbContext.AwardEventResults.Count(result =>
                    result.UserId == userId && result.Percentile >= TopTenPercentile),
                PerfectBallots = dbContext.AwardEventResults.Count(result =>
                    result.UserId == userId
                    && result.CorrectCount > 0
                    && result.CorrectCount == dbContext.AwardCategories.Count(category => category.EventId == result.EventId)),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return counts is null
            ? AwardAchievementStats.Empty
            : new AwardAchievementStats(
                counts.CompleteBallots,
                counts.CorrectCalls,
                counts.TopTenFinishes,
                counts.PerfectBallots);
    }
}
