namespace MovieApp.Application.Services.DailyGuess;

/// <summary>What a signed-in player has solved so far. Feeds achievements and the streaks card.</summary>
public sealed record DailyGuessPlayerStats(int Wins, int LongestStreak, int CurrentStreak)
{
    public static readonly DailyGuessPlayerStats Empty = new(0, 0, 0);
}

public static class DailyGuessStreaks
{
    /// <summary>
    /// A streak is a run of consecutive puzzle days that were solved; a lost or missed day ends it. The current
    /// streak is still alive if the last win was today or yesterday, so a player who has not played yet today
    /// does not see it drop to zero. <paramref name="today"/> is the UTC date: players are at most a day
    /// ahead of it, and the allowance covers that.
    /// </summary>
    public static DailyGuessPlayerStats Calculate(IReadOnlyList<DateOnly> wonDatesAscending, DateOnly today)
    {
        if (wonDatesAscending.Count == 0)
        {
            return DailyGuessPlayerStats.Empty;
        }

        var longest = 0;
        var run = 0;
        DateOnly? previous = null;
        foreach (var date in wonDatesAscending)
        {
            if (previous is { } last && date == last)
            {
                continue;
            }

            run = previous is { } before && date == before.AddDays(1) ? run + 1 : 1;
            longest = Math.Max(longest, run);
            previous = date;
        }

        var current = previous is { } lastWin && lastWin >= today.AddDays(-1) ? run : 0;
        return new DailyGuessPlayerStats(wonDatesAscending.Distinct().Count(), longest, current);
    }
}
