using System.Globalization;

namespace MovieApp.Application.Services.Insights;

/// <summary>
/// Day and week streaks over every day the user did something: watched, rated or played the daily puzzle.
/// A week counts when it holds at least <see cref="ActiveDaysPerStreakWeek"/> active days, so one lazy day
/// does not break it.
/// </summary>
public sealed record ActivityStreakStats(
    int CurrentDays,
    int LongestDays,
    int CurrentWeeks,
    int LongestWeeks,
    int ActiveDaysThisWeek)
{
    public static readonly ActivityStreakStats Empty = new(0, 0, 0, 0, 0);
}

public static class ActivityStreaks
{
    public const int ActiveDaysPerStreakWeek = 3;

    /// <param name="activeDates">Distinct or repeated local dates; order does not matter.</param>
    /// <param name="today">Today in the user's time zone.</param>
    public static ActivityStreakStats Calculate(IEnumerable<DateOnly> activeDates, DateOnly today)
    {
        var days = activeDates.Where(date => date <= today).Distinct().Order().ToList();
        if (days.Count == 0)
        {
            return ActivityStreakStats.Empty;
        }

        var longestDays = 0;
        var run = 0;
        DateOnly? previous = null;
        foreach (var date in days)
        {
            run = previous is { } before && date == before.AddDays(1) ? run + 1 : 1;
            longestDays = Math.Max(longestDays, run);
            previous = date;
        }

        // Alive while the last active day is today or yesterday, so an evening player is not at zero by day.
        var currentDays = previous is { } last && last >= today.AddDays(-1) ? run : 0;

        var weekStarts = days
            .GroupBy(StartOfWeek)
            .Select(group => (Start: group.Key, Count: group.Count()))
            .ToList();
        var qualifying = weekStarts
            .Where(week => week.Count >= ActiveDaysPerStreakWeek)
            .Select(week => week.Start)
            .Order()
            .ToList();

        var longestWeeks = 0;
        var weekRun = 0;
        DateOnly? previousWeek = null;
        foreach (var start in qualifying)
        {
            weekRun = previousWeek is { } before && start == before.AddDays(7) ? weekRun + 1 : 1;
            longestWeeks = Math.Max(longestWeeks, weekRun);
            previousWeek = start;
        }

        // The running week may still reach the target, so a streak ending last week stays alive.
        var thisWeek = StartOfWeek(today);
        var currentWeeks = previousWeek is { } lastWeek && lastWeek >= thisWeek.AddDays(-7) ? weekRun : 0;
        var activeThisWeek = weekStarts.Where(week => week.Start == thisWeek).Select(week => week.Count).FirstOrDefault();

        return new ActivityStreakStats(currentDays, longestDays, currentWeeks, longestWeeks, activeThisWeek);
    }

    /// <summary>Monday of the ISO week, the same week the insights records use.</summary>
    private static DateOnly StartOfWeek(DateOnly date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(-offset);
    }
}
