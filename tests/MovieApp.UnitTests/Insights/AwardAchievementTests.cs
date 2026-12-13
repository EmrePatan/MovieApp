using MovieApp.Application.Models.Insights;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Application.Services.Insights;
using MovieApp.Application.Services.Localization;

namespace MovieApp.UnitTests.Insights;

public sealed class AwardAchievementTests
{
    [Fact]
    public void LaddersUnlockByLeagueRecord()
    {
        var achieved = Build(new AwardAchievementStats(3, 15, 1, 0))
            .Where(item => item.Achieved)
            .Select(item => item.Id)
            .ToList();

        Assert.Equal(
            ["award-ballots-1", "award-ballots-3", "award-winners-5", "award-winners-15", "award-top-1"],
            achieved);
    }

    [Fact]
    public void PerfectBallotIsAPlatinumFeat()
    {
        var perfect = Build(new AwardAchievementStats(1, 2, 0, 1)).Single(item => item.Id == "award-perfect-1");

        Assert.True(perfect.Achieved);
        Assert.Equal(4, perfect.Tier);
        Assert.Equal(5, AchievementPoints.Sum([perfect]));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt-BR")]
    public void EveryAwardTierHasCopy(string locale)
    {
        foreach (var item in Build(AwardAchievementStats.Empty))
        {
            Assert.NotEqual("-", AchievementMilestoneLocalization.GetTitle(item.Id, locale, "-"));
            Assert.NotEqual("-", AchievementMilestoneLocalization.GetDescription(item.Id, locale, "-"));
        }
    }

    private static List<InsightsMilestoneResult> Build(AwardAchievementStats awards)
    {
        var raw = new InsightsAnalyticsRawData(
            DateTime.UtcNow, 0, 0, 0, 0, [], [], [], 0, 0, 0, 0, [], [], null, null, null, null, null, null, null, null);
        var v3 = new InsightsV3RawData(
            raw.MemberSinceUtc, 0, 0, 0, 0, 0, 0, [], 0, [], 0, [], 0, [], 0,
            new InsightsV3YearActivityAggregate([], new Dictionary<DayOfWeek, int>(), 0, 0),
            new InsightsV3RecordsRawData(null, null, null),
            0, 0, 0, 0, [], [], null, raw);

        return InsightsMilestonesBuilder.Build(v3, DateTime.UtcNow, awards: awards)
            .Where(item => item.Category.StartsWith("award", StringComparison.Ordinal))
            .ToList();
    }
}
