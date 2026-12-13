using MovieApp.Application.Models.Insights;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Application.Services.DailyGuess;

namespace MovieApp.Application.Services.Insights;

public static class InsightsV3Builder
{
    public static InsightsV3Result Build(
        InsightsV3RawData raw,
        TimeZoneInfo timeZone,
        int year,
        DateTime utcNow,
        DailyGuessPlayerStats? daily = null,
        AwardAchievementStats? awards = null)
    {
        var movieDna = InsightsV3MovieDnaBuilder.Build(raw, utcNow);
        var yourYear = InsightsV3YourYearBuilder.Build(raw, year);
        var yourTaste = InsightsV3TasteBuilder.Build(raw);
        var timeInStories = InsightsV3TimeInStoriesBuilder.Build(raw);
        var yourRatings = InsightsV3RatingsBuilder.Build(raw);
        var yourEra = InsightsV3EraBuilder.Build(raw);
        var yourRecords = InsightsV3RecordsBuilder.Build(raw, timeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            timeZone));
        var activity = ActivityStreaks.Calculate(raw.Records.ActivityDates ?? [], today);
        var achievements = InsightsMilestonesBuilder.Build(raw, utcNow, daily, activity, awards);

        return new InsightsV3Result(
            new InsightsV3MetaResult(raw.MemberSinceUtc, utcNow, timeZone.Id, year),
            movieDna,
            yourYear,
            yourTaste,
            timeInStories,
            yourRatings,
            yourEra,
            yourRecords,
            achievements,
            new InsightsV3StreaksResult(
                raw.Records.CurrentStreakDays ?? 0,
                raw.Records.LongestStreakDays ?? 0,
                daily?.CurrentStreak ?? 0,
                daily?.LongestStreak ?? 0,
                daily?.Wins ?? 0,
                activity.CurrentDays,
                activity.LongestDays,
                activity.CurrentWeeks,
                activity.LongestWeeks,
                activity.ActiveDaysThisWeek));
    }
}
