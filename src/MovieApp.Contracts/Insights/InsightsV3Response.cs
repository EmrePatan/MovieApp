namespace MovieApp.Contracts.Insights;

public sealed record InsightsV3MetaResponse(
    DateTime MemberSinceUtc,
    DateTime GeneratedAtUtc,
    string TimeZone,
    int Year);

public sealed record InsightsV3WatchingMixResponse(
    int MovieTitleCount,
    int SeriesTitleCount,
    decimal MovieSharePercent,
    decimal SeriesSharePercent);

public sealed record InsightsV3MovieDnaResponse(
    string IdentityTitle,
    IReadOnlyList<string> IdentityCodes,
    IReadOnlyList<InsightsMovieDnaLabelResponse> Labels,
    IReadOnlyList<InsightsTasteGenreResponse> TopGenres,
    InsightsV3WatchingMixResponse WatchingMix);

public sealed record InsightsV3MonthlyActivityResponse(
    int Year,
    int Month,
    int Movies,
    int Episodes,
    int Total);

public sealed record InsightsV3MonthHighlightResponse(
    int Year,
    int Month,
    int Movies,
    int Episodes,
    int Total);

public sealed record InsightsV3YourYearResponse(
    IReadOnlyList<InsightsV3MonthlyActivityResponse> Months,
    int ActiveDays,
    InsightsV3MonthHighlightResponse? PeakMonth,
    DayOfWeek? FavoriteWeekday,
    IReadOnlyList<InsightsV3DayActivityResponse>? Days = null,
    int YearOnlyCount = 0,
    InsightsV3YearStoryResponse? Story = null);

/// <summary>Year story figures; time-based numbers exclude year-only and unknown watch dates.</summary>
public sealed record InsightsV3YearStoryResponse(
    int DatedMovies,
    int DatedEpisodes,
    int DatedMinutes,
    int UnknownDateCount,
    InsightsV3RatingOutlierResponse? RatingOutlier);

public sealed record InsightsV3RatingOutlierResponse(
    string ContentType,
    Guid ContentId,
    string Title,
    int? Year,
    string? PosterPath,
    int Score,
    decimal CommunityAverage);

/// <summary>Watches logged on one day of the selected year (1-based day of year).</summary>
public sealed record InsightsV3DayActivityResponse(int DayOfYear, int Total);

public sealed record InsightsV3RisingGenreResponse(
    Guid GenreId,
    string Name,
    decimal CurrentYearSharePercent,
    decimal PreviousYearSharePercent,
    decimal ShareDeltaPercent);

public sealed record InsightsV3TasteSectionResponse(
    IReadOnlyList<InsightsTasteGenreResponse> Genres,
    InsightsV3RisingGenreResponse? RisingGenre);

public sealed record InsightsV3TimeInStoriesResponse(
    int TotalMinutes,
    int MovieMinutes,
    int EpisodeMinutes,
    int YearMinutes,
    decimal RuntimeCoveragePercent);

public sealed record InsightsV3GenreRatingResponse(
    Guid GenreId,
    string Name,
    int RatingCount,
    decimal AverageStars);

public sealed record InsightsV3RatingsSectionResponse(
    int Count,
    decimal? AverageStars,
    IReadOnlyList<InsightsRatingsDistributionItemResponse> Distribution,
    InsightsV3GenreRatingResponse? HighestRatedGenre,
    InsightsV3GenreRatingResponse? LowestRatedGenre);

public sealed record InsightsV3OldestTitleResponse(
    string ContentType,
    Guid ContentId,
    string Title,
    int? Year,
    string? PosterPath);

public sealed record InsightsV3EraSectionResponse(
    IReadOnlyList<InsightsEraBucketResponse> Decades,
    string? FavoriteDecade,
    int UnknownCount,
    InsightsV3OldestTitleResponse? OldestTitle);

public sealed record InsightsV3WeeklyPeakResponse(
    int Year,
    int Week,
    int Count);

public sealed record InsightsV3RecordsSectionResponse(
    int? LongestStreakDays,
    InsightsV3WeeklyPeakResponse? BestMovieWeek,
    InsightsV3WeeklyPeakResponse? BestEpisodeWeek,
    decimal? HighestRatingStars);

public sealed record InsightsV3StreaksResponse(
    int CurrentWatchStreakDays,
    int LongestWatchStreakDays,
    int CurrentDailyStreakDays,
    int LongestDailyStreakDays,
    int DailyPuzzlesSolved,
    int CurrentActivityStreakDays = 0,
    int LongestActivityStreakDays = 0,
    int CurrentActivityWeeks = 0,
    int LongestActivityWeeks = 0,
    int ActiveDaysThisWeek = 0);

public sealed record InsightsV3Response(
    InsightsV3MetaResponse Meta,
    InsightsV3MovieDnaResponse MovieDna,
    InsightsV3YourYearResponse YourYear,
    InsightsV3TasteSectionResponse YourTaste,
    InsightsV3TimeInStoriesResponse TimeInStories,
    InsightsV3RatingsSectionResponse YourRatings,
    InsightsV3EraSectionResponse YourEra,
    InsightsV3RecordsSectionResponse YourRecords,
    IReadOnlyList<InsightsMilestoneResponse> Achievements,
    InsightsV3StreaksResponse? Streaks = null);
