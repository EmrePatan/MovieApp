using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Models.Insights;

namespace MovieApp.Infrastructure.Persistence.Repositories;

internal static class InsightsV3SqlQueries
{
    internal sealed class V3SummarySqlRow
    {
        public DateTime MemberSince { get; init; }

        public int MoviesWatched { get; init; }

        public int EpisodesWatched { get; init; }

        public int ShowsStarted { get; init; }

        public int RatingsCount { get; init; }

        public int DistinctMovieCount { get; init; }

        public int DistinctSeriesCount { get; init; }
    }

    internal static async Task<V3SummarySqlRow> GetV3SummaryAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<V3SummarySqlRow>($"""
                WITH distinct_tv_shows AS (
                    SELECT COUNT(DISTINCT s."TvShowId")::integer AS distinct_series_count
                    FROM watched_episodes AS we
                    INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                    INNER JOIN seasons AS s ON s."Id" = e."SeasonId"
                    WHERE we."UserId" = {userId}
                )
                SELECT
                    u."CreatedAt" AS "MemberSince",
                    (
                        SELECT COUNT(*)::integer
                        FROM watched_movies AS wm
                        WHERE wm."UserId" = {userId}
                    ) AS "MoviesWatched",
                    (
                        SELECT COUNT(*)::integer
                        FROM watched_episodes AS we
                        WHERE we."UserId" = {userId}
                    ) AS "EpisodesWatched",
                    COALESCE(tv.distinct_series_count, 0) AS "ShowsStarted",
                    (
                        SELECT COUNT(*)::integer
                        FROM ratings AS r
                        WHERE r."UserId" = {userId}
                    ) AS "RatingsCount",
                    (
                        SELECT COUNT(DISTINCT wm."MovieId")::integer
                        FROM watched_movies AS wm
                        WHERE wm."UserId" = {userId}
                    ) AS "DistinctMovieCount",
                    COALESCE(tv.distinct_series_count, 0) AS "DistinctSeriesCount"
                FROM users AS u
                CROSS JOIN distinct_tv_shows AS tv
                WHERE u."Id" = {userId}
                """)
            .SingleAsync(cancellationToken);

        return row;
    }

    private sealed class RecordsRow
    {
        public int? LongestStreakDays { get; init; }

        public int? CurrentStreakDays { get; init; }

        public int? BestMovieWeekYear { get; init; }

        public int? BestMovieWeekNumber { get; init; }

        public int? BestMovieWeekCount { get; init; }

        public int? BestEpisodeWeekYear { get; init; }

        public int? BestEpisodeWeekNumber { get; init; }

        public int? BestEpisodeWeekCount { get; init; }
    }

    internal sealed class MilestoneTimestampRow
    {
        public DateTime? FirstMovieWatchedAt { get; init; }

        public DateTime? TenthMovieWatchedAt { get; init; }

        public DateTime? FiftiethMovieWatchedAt { get; init; }

        public DateTime? HundredthEpisodeWatchedAt { get; init; }

        public DateTime? FiveHundredthEpisodeWatchedAt { get; init; }

        public DateTime? TenthRatingAt { get; init; }

        public DateTime? TwentyFifthRatingAt { get; init; }

        public DateTime? FiftiethRatingAt { get; init; }
    }

    internal static async Task<InsightsV3RecordsRawData> GetRecordsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        string timeZoneId,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<RecordsRow>($"""
                WITH distinct_dates AS (
                    SELECT DISTINCT (timezone({timeZoneId}, watched_at))::date AS local_date
                    FROM (
                        SELECT wm."WatchedAt" AS watched_at
                        FROM watched_movies AS wm
                        WHERE wm."UserId" = {userId}
                          AND wm."WatchedAtPrecision" IN (0, 1)
                        UNION ALL
                        SELECT we."WatchedAt" AS watched_at
                        FROM watched_episodes AS we
                        WHERE we."UserId" = {userId}
                          AND we."WatchedAtPrecision" IN (0, 1)
                    ) AS all_watches
                ),
                streak_groups AS (
                    SELECT
                        local_date,
                        local_date - (ROW_NUMBER() OVER (ORDER BY local_date))::int AS grp
                    FROM distinct_dates
                ),
                streak_lengths AS (
                    SELECT COUNT(*)::int AS streak_length
                    FROM streak_groups
                    GROUP BY grp
                ),
                -- Alive only if the last watch day is today or yesterday in the user's time zone.
                current_streak AS (
                    SELECT COUNT(*)::int AS streak_length
                    FROM streak_groups
                    WHERE grp = (SELECT grp FROM streak_groups ORDER BY local_date DESC LIMIT 1)
                      AND (SELECT MAX(local_date) FROM streak_groups) >= (timezone({timeZoneId}, now()))::date - 1
                ),
                movie_weeks AS (
                    SELECT
                        CAST(to_char(timezone({timeZoneId}, wm."WatchedAt"), 'IYYY') AS integer) AS iso_year,
                        CAST(to_char(timezone({timeZoneId}, wm."WatchedAt"), 'IW') AS integer) AS iso_week,
                        COUNT(*)::integer AS watch_count
                    FROM watched_movies AS wm
                    WHERE wm."UserId" = {userId}
                      AND wm."WatchedAtPrecision" IN (0, 1)
                    GROUP BY 1, 2
                ),
                episode_weeks AS (
                    SELECT
                        CAST(to_char(timezone({timeZoneId}, we."WatchedAt"), 'IYYY') AS integer) AS iso_year,
                        CAST(to_char(timezone({timeZoneId}, we."WatchedAt"), 'IW') AS integer) AS iso_week,
                        COUNT(*)::integer AS watch_count
                    FROM watched_episodes AS we
                    WHERE we."UserId" = {userId}
                      AND we."WatchedAtPrecision" IN (0, 1)
                    GROUP BY 1, 2
                ),
                best_movie_week AS (
                    SELECT iso_year, iso_week, watch_count
                    FROM movie_weeks
                    ORDER BY watch_count DESC, iso_year DESC, iso_week DESC
                    LIMIT 1
                ),
                best_episode_week AS (
                    SELECT iso_year, iso_week, watch_count
                    FROM episode_weeks
                    ORDER BY watch_count DESC, iso_year DESC, iso_week DESC
                    LIMIT 1
                )
                SELECT
                    (SELECT MAX(streak_length) FROM streak_lengths) AS "LongestStreakDays",
                    (SELECT MAX(streak_length) FROM current_streak) AS "CurrentStreakDays",
                    (SELECT iso_year FROM best_movie_week) AS "BestMovieWeekYear",
                    (SELECT iso_week FROM best_movie_week) AS "BestMovieWeekNumber",
                    (SELECT watch_count FROM best_movie_week) AS "BestMovieWeekCount",
                    (SELECT iso_year FROM best_episode_week) AS "BestEpisodeWeekYear",
                    (SELECT iso_week FROM best_episode_week) AS "BestEpisodeWeekNumber",
                    (SELECT watch_count FROM best_episode_week) AS "BestEpisodeWeekCount"
                """)
            .SingleRowOrDefaultAsync(cancellationToken);

        var activityDates = await GetActivityDatesAsync(dbContext, userId, timeZoneId, cancellationToken);

        if (row is null)
        {
            return new InsightsV3RecordsRawData(null, null, null, null, activityDates);
        }

        var bestMovieWeek = row.BestMovieWeekCount is > 0
            ? new InsightsV3WeeklyPeakResult(
                row.BestMovieWeekYear ?? 0,
                row.BestMovieWeekNumber ?? 0,
                row.BestMovieWeekCount ?? 0)
            : null;
        var bestEpisodeWeek = row.BestEpisodeWeekCount is > 0
            ? new InsightsV3WeeklyPeakResult(
                row.BestEpisodeWeekYear ?? 0,
                row.BestEpisodeWeekNumber ?? 0,
                row.BestEpisodeWeekCount ?? 0)
            : null;

        return new InsightsV3RecordsRawData(
            row.LongestStreakDays is > 0 ? row.LongestStreakDays : null,
            bestMovieWeek,
            bestEpisodeWeek,
            row.CurrentStreakDays is > 0 ? row.CurrentStreakDays : null,
            activityDates);
    }

    /// <summary>
    /// Every local day the user watched, rated or played the daily puzzle. The puzzle date is already the
    /// player's own calendar day, so it is not converted.
    /// </summary>
    internal static async Task<IReadOnlyList<DateOnly>> GetActivityDatesAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        string timeZoneId,
        CancellationToken cancellationToken) =>
        await dbContext.Database
            .SqlQuery<DateOnly>($"""
                SELECT activity_date AS "Value"
                FROM (
                    SELECT (timezone({timeZoneId}, wm."WatchedAt"))::date AS activity_date
                    FROM watched_movies AS wm
                    WHERE wm."UserId" = {userId} AND wm."WatchedAtPrecision" IN (0, 1)
                    UNION ALL
                    SELECT (timezone({timeZoneId}, we."WatchedAt"))::date
                    FROM watched_episodes AS we
                    WHERE we."UserId" = {userId} AND we."WatchedAtPrecision" IN (0, 1)
                    UNION ALL
                    SELECT (timezone({timeZoneId}, r."CreatedAt"))::date
                    FROM ratings AS r
                    WHERE r."UserId" = {userId}
                    UNION ALL
                    SELECT dpa."PuzzleDate"
                    FROM daily_puzzle_attempts AS dpa
                    WHERE dpa."UserId" = {userId}
                ) AS all_activity
                GROUP BY activity_date
                ORDER BY activity_date
                """)
            .ToListAsync(cancellationToken);

    internal static async Task<MilestoneTimestampRow> GetMilestoneTimestampsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<MilestoneTimestampRow>($"""
                WITH ranked_movies AS (
                    SELECT
                        wm."WatchedAt" AS watched_at,
                        ROW_NUMBER() OVER (ORDER BY wm."WatchedAt") AS row_number
                    FROM watched_movies AS wm
                    WHERE wm."UserId" = {userId}
                      AND wm."WatchedAtPrecision" IN (0, 1)
                ),
                ranked_episodes AS (
                    SELECT
                        we."WatchedAt" AS watched_at,
                        ROW_NUMBER() OVER (ORDER BY we."WatchedAt") AS row_number
                    FROM watched_episodes AS we
                    WHERE we."UserId" = {userId}
                      AND we."WatchedAtPrecision" IN (0, 1)
                ),
                ranked_ratings AS (
                    SELECT
                        r."CreatedAt" AS created_at,
                        ROW_NUMBER() OVER (ORDER BY r."CreatedAt") AS row_number
                    FROM ratings AS r
                    WHERE r."UserId" = {userId}
                )
                SELECT
                    (SELECT watched_at FROM ranked_movies WHERE row_number = 1) AS "FirstMovieWatchedAt",
                    (SELECT watched_at FROM ranked_movies WHERE row_number = 10) AS "TenthMovieWatchedAt",
                    (SELECT watched_at FROM ranked_movies WHERE row_number = 50) AS "FiftiethMovieWatchedAt",
                    (SELECT watched_at FROM ranked_episodes WHERE row_number = 100) AS "HundredthEpisodeWatchedAt",
                    (SELECT watched_at FROM ranked_episodes WHERE row_number = 500) AS "FiveHundredthEpisodeWatchedAt",
                    (SELECT created_at FROM ranked_ratings WHERE row_number = 10) AS "TenthRatingAt",
                    (SELECT created_at FROM ranked_ratings WHERE row_number = 25) AS "TwentyFifthRatingAt",
                    (SELECT created_at FROM ranked_ratings WHERE row_number = 50) AS "FiftiethRatingAt"
                """)
            .SingleRowOrDefaultAsync(cancellationToken);

        return row ?? new MilestoneTimestampRow();
    }

    internal sealed class ShowCompletionSqlRow
    {
        public int TotalEpisodes { get; init; }

        public int WatchedEpisodes { get; init; }

        public DateTime? LastWatchedAtUtc { get; init; }

        public bool IsConcluded { get; init; }
    }

    internal static async Task<IReadOnlyList<InsightsShowCompletionData>> GetShowCompletionsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.Database
            .SqlQuery<ShowCompletionSqlRow>($"""
                WITH watched_counts AS (
                    SELECT
                        s."TvShowId" AS tv_show_id,
                        COUNT(*)::integer AS watched_count,
                        MAX(we."WatchedAt") FILTER (WHERE we."WatchedAtPrecision" IN (0, 1)) AS last_watched_at
                    FROM watched_episodes AS we
                    INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                    INNER JOIN seasons AS s ON s."Id" = e."SeasonId"
                    WHERE we."UserId" = {userId}
                      AND s."SeasonNumber" >= 1
                    GROUP BY s."TvShowId"
                ),
                episode_totals AS (
                    SELECT
                        s."TvShowId" AS tv_show_id,
                        SUM(
                            CASE
                                WHEN ingested.episode_count > 0 THEN ingested.episode_count
                                ELSE GREATEST(COALESCE(s."EpisodeCount", 0), 0)
                            END
                        )::integer AS total_episodes
                    FROM seasons AS s
                    INNER JOIN watched_counts AS wc ON wc.tv_show_id = s."TvShowId"
                    CROSS JOIN LATERAL (
                        SELECT COUNT(*)::integer AS episode_count
                        FROM episodes AS e
                        WHERE e."SeasonId" = s."Id"
                    ) AS ingested
                    WHERE s."SeasonNumber" >= 1
                    GROUP BY s."TvShowId"
                )
                SELECT
                    et.total_episodes AS "TotalEpisodes",
                    wc.watched_count AS "WatchedEpisodes",
                    wc.last_watched_at AS "LastWatchedAtUtc",
                    (t."Status" IN ('Ended', 'Canceled')) AS "IsConcluded"
                FROM watched_counts AS wc
                INNER JOIN episode_totals AS et ON et.tv_show_id = wc.tv_show_id
                INNER JOIN tv_shows AS t ON t."Id" = wc.tv_show_id
                """)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new InsightsShowCompletionData(
                row.TotalEpisodes,
                row.WatchedEpisodes,
                row.LastWatchedAtUtc,
                row.IsConcluded))
            .ToList();
    }

    internal sealed class V3RuntimeTotalsSqlRow
    {
        public int MovieTotalMinutes { get; init; }

        public int MovieKnownCount { get; init; }

        public int EpisodeTotalMinutes { get; init; }

        public int EpisodeKnownCount { get; init; }
    }

    internal sealed class V3GenreRatingSqlRow
    {
        public Guid GenreId { get; init; }

        public string Name { get; init; } = string.Empty;

        public int Score { get; init; }
    }

    internal sealed class V3OldestTitleSqlRow
    {
        public string ContentType { get; init; } = string.Empty;

        public Guid ContentId { get; init; }

        public string Title { get; init; } = string.Empty;

        public int? Year { get; init; }

        public string? PosterPath { get; init; }

        public DateOnly? SortDate { get; init; }
    }

    internal static async Task<V3RuntimeTotalsSqlRow> GetRuntimeTotalsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<V3RuntimeTotalsSqlRow>($"""
                SELECT
                    COALESCE((
                        SELECT SUM(m."RuntimeMinutes")
                        FROM watched_movies AS wm
                        INNER JOIN movies AS m ON m."Id" = wm."MovieId"
                        WHERE wm."UserId" = {userId} AND m."RuntimeMinutes" > 0
                    ), 0)::integer AS "MovieTotalMinutes",
                    COALESCE((
                        SELECT COUNT(*)::integer
                        FROM watched_movies AS wm
                        INNER JOIN movies AS m ON m."Id" = wm."MovieId"
                        WHERE wm."UserId" = {userId} AND m."RuntimeMinutes" > 0
                    ), 0) AS "MovieKnownCount",
                    COALESCE((
                        SELECT SUM(e."RuntimeMinutes")
                        FROM watched_episodes AS we
                        INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                        WHERE we."UserId" = {userId} AND e."RuntimeMinutes" > 0
                    ), 0)::integer AS "EpisodeTotalMinutes",
                    COALESCE((
                        SELECT COUNT(*)::integer
                        FROM watched_episodes AS we
                        INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                        WHERE we."UserId" = {userId} AND e."RuntimeMinutes" > 0
                    ), 0) AS "EpisodeKnownCount"
                """)
            .SingleRowOrDefaultAsync(cancellationToken);

        return row ?? new V3RuntimeTotalsSqlRow();
    }

    internal static async Task<IReadOnlyList<InsightsV3GenreRatingRow>> GetGenreRatingsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.Database
            .SqlQuery<V3GenreRatingSqlRow>($"""
                SELECT
                    mg."GenreId" AS "GenreId",
                    g."Name" AS "Name",
                    r."Score" AS "Score"
                FROM ratings AS r
                INNER JOIN movies AS m ON m."Id" = r."MovieId"
                INNER JOIN movie_genres AS mg ON mg."MovieId" = m."Id"
                INNER JOIN genres AS g ON g."Id" = mg."GenreId"
                WHERE r."UserId" = {userId} AND r."MovieId" IS NOT NULL
                UNION ALL
                SELECT
                    tg."GenreId" AS "GenreId",
                    g."Name" AS "Name",
                    r."Score" AS "Score"
                FROM ratings AS r
                INNER JOIN tv_shows AS t ON t."Id" = r."TvShowId"
                INNER JOIN tv_show_genres AS tg ON tg."TvShowId" = t."Id"
                INNER JOIN genres AS g ON g."Id" = tg."GenreId"
                WHERE r."UserId" = {userId} AND r."TvShowId" IS NOT NULL
                """)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(item => new { item.GenreId, item.Name })
            .Select(group => new InsightsV3GenreRatingRow(
                group.Key.GenreId,
                group.Key.Name,
                group.Count(),
                group.Average(item => (decimal)item.Score)))
            .ToList();
    }

    /// <summary>Below this many TMDB votes the average is too noisy to call a rating an outlier.</summary>
    internal const int MinimumOutlierVoteCount = 50;

    internal static async Task<InsightsV3RatingOutlierResult?> GetRatingOutlierAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        DateTime yearStartUtc,
        DateTime yearEndUtc,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<V3RatingOutlierSqlRow>($"""
                SELECT
                    candidate."ContentType",
                    candidate."ContentId",
                    candidate."Title",
                    candidate."Year",
                    candidate."PosterPath",
                    candidate."Score",
                    candidate."CommunityAverage"
                FROM (
                    SELECT
                        'movie' AS "ContentType",
                        m."Id" AS "ContentId",
                        m."Title" AS "Title",
                        EXTRACT(YEAR FROM m."ReleaseDate")::integer AS "Year",
                        m."PosterPath" AS "PosterPath",
                        r."Score" AS "Score",
                        m."VoteAverage" AS "CommunityAverage",
                        m."VoteCount" AS vote_count
                    FROM ratings AS r
                    INNER JOIN movies AS m ON m."Id" = r."MovieId"
                    WHERE r."UserId" = {userId}
                      AND m."VoteCount" >= {MinimumOutlierVoteCount}
                      AND m."VoteAverage" > 0
                      AND EXISTS (
                          SELECT 1
                          FROM watched_movies AS wm
                          WHERE wm."UserId" = {userId}
                            AND wm."MovieId" = m."Id"
                            AND wm."WatchedAtPrecision" IN (0, 1)
                            AND wm."WatchedAt" >= {yearStartUtc}
                            AND wm."WatchedAt" < {yearEndUtc})
                    UNION ALL
                    SELECT
                        'tv' AS "ContentType",
                        t."Id" AS "ContentId",
                        t."Title" AS "Title",
                        EXTRACT(YEAR FROM t."FirstAirDate")::integer AS "Year",
                        t."PosterPath" AS "PosterPath",
                        r."Score" AS "Score",
                        t."VoteAverage" AS "CommunityAverage",
                        t."VoteCount" AS vote_count
                    FROM ratings AS r
                    INNER JOIN tv_shows AS t ON t."Id" = r."TvShowId"
                    WHERE r."UserId" = {userId}
                      AND t."VoteCount" >= {MinimumOutlierVoteCount}
                      AND t."VoteAverage" > 0
                      AND EXISTS (
                          SELECT 1
                          FROM watched_episodes AS we
                          INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                          INNER JOIN seasons AS s ON s."Id" = e."SeasonId"
                          WHERE we."UserId" = {userId}
                            AND s."TvShowId" = t."Id"
                            AND we."WatchedAtPrecision" IN (0, 1)
                            AND we."WatchedAt" >= {yearStartUtc}
                            AND we."WatchedAt" < {yearEndUtc})
                ) AS candidate
                ORDER BY
                    ABS(candidate."Score" - candidate."CommunityAverage") DESC,
                    candidate.vote_count DESC,
                    candidate."ContentId"
                LIMIT 1
                """)
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new InsightsV3RatingOutlierResult(
                row.ContentType,
                row.ContentId,
                row.Title,
                row.Year,
                row.PosterPath,
                row.Score,
                row.CommunityAverage);
    }

    private sealed class V3RatingOutlierSqlRow
    {
        public string ContentType { get; init; } = string.Empty;

        public Guid ContentId { get; init; }

        public string Title { get; init; } = string.Empty;

        public int? Year { get; init; }

        public string? PosterPath { get; init; }

        public int Score { get; init; }

        public decimal CommunityAverage { get; init; }
    }

    internal static async Task<InsightsV3OldestTitleRow?> GetOldestTitleAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Database
            .SqlQuery<V3OldestTitleSqlRow>($"""
                WITH watched_tv_shows AS MATERIALIZED (
                    SELECT DISTINCT s."TvShowId"
                    FROM watched_episodes AS we
                    INNER JOIN episodes AS e ON e."Id" = we."EpisodeId"
                    INNER JOIN seasons AS s ON s."Id" = e."SeasonId"
                    WHERE we."UserId" = {userId}
                )
                SELECT
                    candidate."ContentType",
                    candidate."ContentId",
                    candidate."Title",
                    candidate."Year",
                    candidate."PosterPath",
                    candidate."SortDate"
                FROM (
                    (
                        SELECT
                            'movie' AS "ContentType",
                            wm."MovieId" AS "ContentId",
                            m."Title" AS "Title",
                            EXTRACT(YEAR FROM m."ReleaseDate")::integer AS "Year",
                            m."PosterPath" AS "PosterPath",
                            m."ReleaseDate" AS "SortDate",
                            0 AS content_rank
                        FROM watched_movies AS wm
                        INNER JOIN movies AS m ON m."Id" = wm."MovieId"
                        WHERE wm."UserId" = {userId} AND m."ReleaseDate" IS NOT NULL
                        ORDER BY m."ReleaseDate" ASC
                        LIMIT 1
                    )
                    UNION ALL
                    (
                        SELECT
                            'tv' AS "ContentType",
                            t."Id" AS "ContentId",
                            t."Title" AS "Title",
                            EXTRACT(YEAR FROM t."FirstAirDate")::integer AS "Year",
                            t."PosterPath" AS "PosterPath",
                            t."FirstAirDate" AS "SortDate",
                            1 AS content_rank
                        FROM watched_tv_shows AS w
                        INNER JOIN tv_shows AS t ON t."Id" = w."TvShowId"
                        WHERE t."FirstAirDate" IS NOT NULL
                        ORDER BY t."FirstAirDate" ASC, t."Id" ASC
                        LIMIT 1
                    )
                ) AS candidate
                ORDER BY candidate."SortDate" ASC, candidate.content_rank ASC
                LIMIT 1
                """)
            .SingleRowOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        return new InsightsV3OldestTitleRow(
            row.ContentType,
            row.ContentId,
            row.Title,
            row.Year,
            row.PosterPath,
            row.SortDate);
    }

}
