using MovieApp.Application.Services.DailyGuess;

namespace MovieApp.UnitTests.DailyGuess;

public sealed class DailyGuessStreaksTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private static DateOnly Day(int day) => new(2026, 12, day);

    [Fact]
    public void NoWins_IsAllZero()
    {
        Assert.Equal(DailyGuessPlayerStats.Empty, DailyGuessStreaks.Calculate([], Today));
    }

    [Fact]
    public void ConsecutiveDays_FormOneRun_AndTheRunIsAliveWhenTheLastWinWasToday()
    {
        var stats = DailyGuessStreaks.Calculate([Day(8), Day(9), Day(10)], Today);

        Assert.Equal(new DailyGuessPlayerStats(3, 3, 3), stats);
    }

    [Fact]
    public void LastWinYesterday_KeepsTheCurrentStreakAlive()
    {
        var stats = DailyGuessStreaks.Calculate([Day(7), Day(8), Day(9)], Today);

        Assert.Equal(3, stats.CurrentStreak);
    }

    [Fact]
    public void LastWinTwoDaysAgo_EndsTheCurrentStreak_ButKeepsTheLongest()
    {
        var stats = DailyGuessStreaks.Calculate([Day(6), Day(7), Day(8)], Today);

        Assert.Equal(0, stats.CurrentStreak);
        Assert.Equal(3, stats.LongestStreak);
    }

    [Fact]
    public void AGap_StartsANewRun_AndLongestIsTheBestRun()
    {
        var stats = DailyGuessStreaks.Calculate([Day(1), Day(2), Day(3), Day(4), Day(6), Day(7)], Today);

        Assert.Equal(6, stats.Wins);
        Assert.Equal(4, stats.LongestStreak);
        Assert.Equal(0, stats.CurrentStreak);
    }

    [Fact]
    public void RepeatedDates_CountOnce()
    {
        var stats = DailyGuessStreaks.Calculate([Day(9), Day(9), Day(10)], Today);

        Assert.Equal(new DailyGuessPlayerStats(2, 2, 2), stats);
    }
}
