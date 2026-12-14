namespace MovieApp.Api.BackgroundJobs;

public static class RecurringJobIds
{
    public const string TmdbTvChanges = "movieapp:tmdb-tv-changes";

    public const string TmdbMovieChanges = "movieapp:tmdb-movie-changes";
    public const string HotRelease = "movieapp:hot-release";
    public const string MovieRelease = "movieapp:movie-release";
    public const string ReleaseFanout = "movieapp:release-fanout";
    public const string TrailerCheck = "movieapp:trailer-check";
    public const string PushPreparation = "movieapp:push-preparation";
    public const string PushDispatch = "movieapp:push-dispatch";
    public const string PushReceipts = "movieapp:push-receipts";
    public const string WatchlistAvailability = "movieapp:watchlist-availability";
    public const string WeeklyDigest = "movieapp:weekly-digest";
    public const string LibraryImportMaintenance = "movieapp:library-import-maintenance";
    public const string CatalogKeywordBackfill = "movieapp:catalog-keyword-backfill";

    public const string MdbListKeywordBackfill = "movieapp:mdblist-keyword-backfill";

    public const string CatalogGenreBackfill = "movieapp:catalog-genre-backfill";
    public const string TvUpcomingEpisodeSync = "movieapp:tv-upcoming-episode-sync";
    public const string NotificationInboxCleanup = "movieapp:notification-inbox-cleanup";
    public const string WatchRoomCleanup = "movieapp:watch-room-cleanup";
    public const string AwardLeagueScoring = "movieapp:award-league-scoring";

    public const string HotThisWeekTrendingRefresh = "movieapp:hot-this-week-trending-refresh";

    public const string KeywordCatalogStatisticsRefresh = "movieapp:keyword-catalog-statistics-refresh";

    public const string CatalogMetadataFreshnessSafetyNet = "movieapp:catalog-metadata-freshness-safety-net";

    public const string SyntheticSocialPlanner = "movieapp:synthetic-social-planner";

    public const string SyntheticSocialExecutor = "movieapp:synthetic-social-executor";

    public static IReadOnlyList<string> All =>
    [
        TmdbTvChanges,
        TmdbMovieChanges,
        HotRelease,
        MovieRelease,
        ReleaseFanout,
        TrailerCheck,
        PushPreparation,
        PushDispatch,
        PushReceipts,
        WatchlistAvailability,
        WeeklyDigest,
        LibraryImportMaintenance,
        CatalogKeywordBackfill,
        MdbListKeywordBackfill,
        CatalogGenreBackfill,
        TvUpcomingEpisodeSync,
        NotificationInboxCleanup,
        WatchRoomCleanup,
        AwardLeagueScoring,
        HotThisWeekTrendingRefresh,
        KeywordCatalogStatisticsRefresh,
        CatalogMetadataFreshnessSafetyNet,
        SyntheticSocialPlanner,
        SyntheticSocialExecutor
    ];
}
