namespace MovieApp.Application.Services.AwardLeague;

/// <summary>A member's prediction league record, as counted by achievements.</summary>
/// <param name="CompleteBallots">Ceremonies where every category has a pick.</param>
/// <param name="CorrectCalls">Winners called right, over all scored ceremonies.</param>
/// <param name="TopTenFinishes">Scored ceremonies finished ahead of at least 90% of players.</param>
/// <param name="PerfectBallots">Scored ceremonies with every category called right.</param>
public sealed record AwardAchievementStats(
    int CompleteBallots,
    int CorrectCalls,
    int TopTenFinishes,
    int PerfectBallots)
{
    public static AwardAchievementStats Empty { get; } = new(0, 0, 0, 0);
}

public interface IAwardAchievementStatsReader
{
    Task<AwardAchievementStats> GetStatsAsync(Guid userId, CancellationToken cancellationToken = default);
}
