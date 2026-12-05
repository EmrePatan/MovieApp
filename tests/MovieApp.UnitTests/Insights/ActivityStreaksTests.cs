using MovieApp.Application.Services.Insights;

namespace MovieApp.UnitTests.Insights;

public sealed class ActivityStreaksTests
{
    // 2026-12-02 is a Wednesday; its ISO week starts Monday 2026-11-30.
    private static readonly DateOnly Today = new(2026, 12, 2);

    private static DateOnly Day(int offsetFromToday) => Today.AddDays(offsetFromToday);

    [Fact]
    public void Calculate_WithNoActivity_ReturnsEmpty()
    {
        Assert.Equal(ActivityStreakStats.Empty, ActivityStreaks.Calculate([], Today));
    }

    [Fact]
    public void Calculate_CountsConsecutiveDaysAndKeepsYesterdayAlive()
    {
        var stats = ActivityStreaks.Calculate([Day(-3), Day(-2), Day(-1), Day(-1)], Today);

        Assert.Equal(3, stats.CurrentDays);
        Assert.Equal(3, stats.LongestDays);
    }

    [Fact]
    public void Calculate_DropsCurrentStreakAfterAMissedDay_ButKeepsTheLongest()
    {
        var stats = ActivityStreaks.Calculate([Day(-6), Day(-5), Day(-4), Day(-2)], Today);

        Assert.Equal(0, stats.CurrentDays);
        Assert.Equal(3, stats.LongestDays);
    }

    [Fact]
    public void Calculate_IgnoresDatesAfterToday()
    {
        var stats = ActivityStreaks.Calculate([Day(0), Day(1), Day(2)], Today);

        Assert.Equal(1, stats.CurrentDays);
        Assert.Equal(1, stats.LongestDays);
    }

    [Fact]
    public void Calculate_AWeekNeedsThreeActiveDays()
    {
        // Two days in each of two weeks: no week qualifies.
        var stats = ActivityStreaks.Calculate([Day(0), Day(-1), Day(-7), Day(-8)], Today);

        Assert.Equal(0, stats.CurrentWeeks);
        Assert.Equal(0, stats.LongestWeeks);
    }

    [Fact]
    public void Calculate_CountsConsecutiveQualifyingWeeks()
    {
        // This week (Mon-Wed) and the two before it, three days each.
        DateOnly[] dates =
        [
            Day(0), Day(-1), Day(-2),
            Day(-7), Day(-8), Day(-9),
            Day(-14), Day(-15), Day(-16),
        ];

        var stats = ActivityStreaks.Calculate(dates, Today);

        Assert.Equal(3, stats.CurrentWeeks);
        Assert.Equal(3, stats.LongestWeeks);
        Assert.Equal(3, stats.ActiveDaysThisWeek);
    }

    [Fact]
    public void Calculate_KeepsAWeekStreakAliveWhileThisWeekIsStillShort()
    {
        // Last week and the one before qualify; this week has one day so far.
        DateOnly[] dates =
        [
            Day(0),
            Day(-7), Day(-8), Day(-9),
            Day(-14), Day(-15), Day(-16),
        ];

        var stats = ActivityStreaks.Calculate(dates, Today);

        Assert.Equal(2, stats.CurrentWeeks);
        Assert.Equal(1, stats.ActiveDaysThisWeek);
    }

    [Fact]
    public void Calculate_EndsTheWeekStreakAfterAFullyMissedWeek()
    {
        // Qualifying weeks two and three weeks back, nothing last week or this week.
        DateOnly[] dates =
        [
            Day(-14), Day(-15), Day(-16),
            Day(-21), Day(-22), Day(-23),
        ];

        var stats = ActivityStreaks.Calculate(dates, Today);

        Assert.Equal(0, stats.CurrentWeeks);
        Assert.Equal(2, stats.LongestWeeks);
        Assert.Equal(0, stats.ActiveDaysThisWeek);
    }

    [Fact]
    public void Calculate_TreatsSundayAsTheLastDayOfTheWeek()
    {
        var sunday = new DateOnly(2026, 12, 6);
        DateOnly[] dates = [new(2026, 11, 30), new(2026, 12, 3), sunday];

        var stats = ActivityStreaks.Calculate(dates, sunday);

        Assert.Equal(1, stats.CurrentWeeks);
        Assert.Equal(3, stats.ActiveDaysThisWeek);
    }
}
