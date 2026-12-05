namespace MovieApp.Application.Models.Insights;

public sealed record InsightsV3MonthlyActivityResult(
    int Year,
    int Month,
    int Movies,
    int Episodes,
    int Total);

public sealed record InsightsV3MonthHighlightResult(
    int Year,
    int Month,
    int Movies,
    int Episodes,
    int Total);

public sealed record InsightsV3YourYearResult(
    IReadOnlyList<InsightsV3MonthlyActivityResult> Months,
    int ActiveDays,
    InsightsV3MonthHighlightResult? PeakMonth,
    DayOfWeek? FavoriteWeekday,
    IReadOnlyList<InsightsV3DayCount>? Days = null,
    int YearOnlyCount = 0,
    InsightsV3YearStoryResult? Story = null);

/// <summary>
/// Figures for the shareable year story. Every time-based number counts only watches dated to
/// the day (exact or day precision); year-only and unknown dates are left out.
/// </summary>
public sealed record InsightsV3YearStoryResult(
    int DatedMovies,
    int DatedEpisodes,
    int DatedMinutes,
    int UnknownDateCount,
    InsightsV3RatingOutlierResult? RatingOutlier);

/// <summary>The rating furthest from the TMDB average, among titles dated in the selected year.</summary>
public sealed record InsightsV3RatingOutlierResult(
    string ContentType,
    Guid ContentId,
    string Title,
    int? Year,
    string? PosterPath,
    int Score,
    decimal CommunityAverage);

/// <summary>Watches logged on one day of the year (1-based day of year).</summary>
public sealed record InsightsV3DayCount(int DayOfYear, int Total);

public sealed record InsightsV3WatchingMixResult(
    int MovieTitleCount,
    int SeriesTitleCount,
    decimal MovieSharePercent,
    decimal SeriesSharePercent);

public sealed record InsightsV3MovieDnaResult(
    string IdentityTitle,
    IReadOnlyList<string> IdentityCodes,
    IReadOnlyList<InsightsMovieDnaLabelResult> Labels,
    IReadOnlyList<InsightsTasteGenreResult> TopGenres,
    InsightsV3WatchingMixResult WatchingMix);

public sealed record InsightsV3RisingGenreResult(
    Guid GenreId,
    string Name,
    decimal CurrentYearSharePercent,
    decimal PreviousYearSharePercent,
    decimal ShareDeltaPercent);

public sealed record InsightsV3TasteSectionResult(
    IReadOnlyList<InsightsTasteGenreResult> Genres,
    InsightsV3RisingGenreResult? RisingGenre);

public sealed record InsightsV3TimeInStoriesResult(
    int TotalMinutes,
    int MovieMinutes,
    int EpisodeMinutes,
    int YearMinutes,
    decimal RuntimeCoveragePercent);

public sealed record InsightsV3GenreRatingResult(
    Guid GenreId,
    string Name,
    int RatingCount,
    decimal AverageStars);

public sealed record InsightsV3RatingsSectionResult(
    int Count,
    decimal? AverageStars,
    IReadOnlyList<InsightsRatingsDistributionItemResult> Distribution,
    InsightsV3GenreRatingResult? HighestRatedGenre,
    InsightsV3GenreRatingResult? LowestRatedGenre);

public sealed record InsightsV3OldestTitleResult(
    string ContentType,
    Guid ContentId,
    string Title,
    int? Year,
    string? PosterPath);

public sealed record InsightsV3EraSectionResult(
    IReadOnlyList<InsightsEraBucketResult> Decades,
    string? FavoriteDecade,
    int UnknownCount,
    InsightsV3OldestTitleResult? OldestTitle);

public sealed record InsightsV3WeeklyPeakResult(
    int Year,
    int Week,
    int Count);

public sealed record InsightsV3RecordsRawData(
    int? LongestStreakDays,
    InsightsV3WeeklyPeakResult? BestMovieWeek,
    InsightsV3WeeklyPeakResult? BestEpisodeWeek,
    int? CurrentStreakDays = null,
    IReadOnlyList<DateOnly>? ActivityDates = null);

/// <summary>
/// Watching, daily-puzzle and activity streaks. Current counts only a run that is still alive today or yesterday
/// (this or last week for weeks). Activity is any day the user watched, rated or played the puzzle.
/// </summary>
public sealed record InsightsV3StreaksResult(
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

public sealed record InsightsV3RecordsSectionResult(
    int? LongestStreakDays,
    InsightsV3WeeklyPeakResult? BestMovieWeek,
    InsightsV3WeeklyPeakResult? BestEpisodeWeek,
    decimal? HighestRatingStars);

public sealed record InsightsV3MetaResult(
    DateTime MemberSinceUtc,
    DateTime GeneratedAtUtc,
    string TimeZone,
    int Year);

public sealed record InsightsV3Result(
    InsightsV3MetaResult Meta,
    InsightsV3MovieDnaResult MovieDna,
    InsightsV3YourYearResult YourYear,
    InsightsV3TasteSectionResult YourTaste,
    InsightsV3TimeInStoriesResult TimeInStories,
    InsightsV3RatingsSectionResult YourRatings,
    InsightsV3EraSectionResult YourEra,
    InsightsV3RecordsSectionResult YourRecords,
    IReadOnlyList<InsightsMilestoneResult> Achievements,
    InsightsV3StreaksResult? Streaks = null);

public sealed record InsightsV3GenreRatingRow(
    Guid GenreId,
    string Name,
    int RatingCount,
    decimal AverageScore);

public sealed record InsightsV3OldestTitleRow(
    string ContentType,
    Guid ContentId,
    string Title,
    int? Year,
    string? PosterPath,
    DateOnly? SortDate);

public sealed record InsightsV3GenreContribution(
    Guid GenreId,
    string Name,
    int GenresOnTitle,
    int TitleCount);

public sealed record InsightsV3ReleaseYearCount(
    int? Year,
    int Count);

public sealed record InsightsV3MonthCount(
    int Month,
    int Movies,
    int Episodes);

public sealed record InsightsV3YearActivityAggregate(
    IReadOnlyList<InsightsV3MonthCount> Months,
    IReadOnlyDictionary<DayOfWeek, int> WeekdayTotals,
    int ActiveDays,
    int YearMinutes,
    IReadOnlyList<InsightsV3DayCount>? DayCounts = null,
    int YearOnlyCount = 0,
    int DatedMovies = 0,
    int DatedEpisodes = 0,
    int DatedMinutes = 0,
    int UnknownDateCount = 0);

public sealed record InsightsV3RawData(
    DateTime MemberSinceUtc,
    int DistinctMovieCount,
    int DistinctSeriesCount,
    int MoviesWatched,
    int EpisodesWatched,
    int ShowsStarted,
    int RatingsCount,
    IReadOnlyList<InsightsV3GenreContribution> AllTimeGenreContributions,
    int AllTimeTitlesWithGenres,
    IReadOnlyList<InsightsV3ReleaseYearCount> AllTimeReleaseYears,
    int DistinctGenreCount,
    IReadOnlyList<InsightsV3GenreContribution> CurrentYearGenreContributions,
    int CurrentYearTitlesWithGenres,
    IReadOnlyList<InsightsV3GenreContribution> PreviousYearGenreContributions,
    int PreviousYearTitlesWithGenres,
    InsightsV3YearActivityAggregate YearActivity,
    InsightsV3RecordsRawData Records,
    int MovieEstimatedMinutes,
    int EpisodeEstimatedMinutes,
    int MoviesWithKnownRuntime,
    int EpisodesWithKnownRuntime,
    IReadOnlyList<(int Score, int Count)> RatingScoreCounts,
    IReadOnlyList<InsightsV3GenreRatingRow> GenreRatings,
    InsightsV3OldestTitleRow? OldestTitle,
    InsightsAnalyticsRawData MilestoneRaw,
    InsightsV3RatingOutlierResult? RatingOutlier = null);

public sealed class InsightsV3QueryMetrics
{
    /// <summary>
    /// Logical repository phases executed by <c>GetV3RawDataAsync</c>.
    /// </summary>
    public int DbRoundTrips { get; set; }

    /// <summary>
    /// Actual PostgreSQL commands issued while loading V3 raw data.
    /// </summary>
    public int PgCommandRoundTrips { get; set; }

    public long DbTotalMs { get; set; }

    public long SummaryMs { get; set; }

    public long DnaMs { get; set; }

    public long YearActivityMs { get; set; }

    public long RecordsMs { get; set; }

    public long RuntimeMs { get; set; }

    public long RatingsMs { get; set; }

    public long MilestonesMs { get; set; }
}
