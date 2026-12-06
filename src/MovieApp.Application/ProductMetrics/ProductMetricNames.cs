namespace MovieApp.Application.ProductMetrics;

public static class ProductMetricNames
{
    public const string DiscoverOpened = "discover_opened";
    public const string AdvancedDiscoverOpened = "advanced_discover_opened";
    public const string StreamingServicesOpened = "streaming_services_opened";
    public const string NowInTheatersOpened = "now_in_theaters_opened";
    public const string OnTvThisWeekOpened = "on_tv_this_week_opened";
    public const string WorldCinemaOpened = "world_cinema_opened";
    public const string ContentDetailOpened = "content_detail_opened";
    public const string PickSomethingOpened = "pick_something_opened";
    public const string PickSomethingGenerated = "pick_something_generated";
    public const string AiRecommendationsOpened = "ai_recommendations_opened";
    public const string AiRecommendationsGenerated = "ai_recommendations_generated";
    public const string SearchSubmitted = "search_submitted";
    public const string WatchlistCreated = "watchlist_created";
    public const string ReviewCreated = "review_created";
    public const string RatingCreated = "rating_created";

    public const string LibraryOpened = "library_opened";
    public const string LibraryFilterSelected = "library_filter_selected";
    public const string InsightsOpened = "insights_opened";
    public const string DetailShareOpened = "detail_share_opened";
    public const string SharedContentLinkOpened = "shared_content_link_opened";
    public const string YearStoryShared = "year_story_shared";
    public const string DnaCardShared = "dna_card_shared";

    /// <summary>The app asked the OS for a store rating after the member's watch count reached a milestone.</summary>
    public const string StoreReviewRequestedWatch = "store_review_requested_watch";

    /// <summary>The app asked the OS for a store rating after a library import finished.</summary>
    public const string StoreReviewRequestedImport = "store_review_requested_import";

    /// <summary>The app asked the OS for a store rating after an achievement celebration.</summary>
    public const string StoreReviewRequestedAchievement = "store_review_requested_achievement";

    /// <summary>New-account onboarding funnel: the flow was shown for the first time.</summary>
    public const string OnboardingStarted = "onboarding_started";

    /// <summary>Onboarding funnel: platforms step saved with at least one platform.</summary>
    public const string OnboardingPlatformsSaved = "onboarding_platforms_saved";

    /// <summary>Onboarding funnel: platforms step skipped or left with none picked.</summary>
    public const string OnboardingPlatformsSkipped = "onboarding_platforms_skipped";

    /// <summary>Onboarding funnel: taste step finished by rating titles.</summary>
    public const string OnboardingTasteRated = "onboarding_taste_rated";

    /// <summary>Onboarding funnel: taste step left for library import.</summary>
    public const string OnboardingTasteImport = "onboarding_taste_import";

    /// <summary>Onboarding funnel: taste step skipped.</summary>
    public const string OnboardingTasteSkipped = "onboarding_taste_skipped";

    /// <summary>Onboarding funnel: the whole flow was skipped at once.</summary>
    public const string OnboardingSkippedAll = "onboarding_skipped_all";

    /// <summary>Onboarding funnel: the flow reached its end, whatever was skipped on the way.</summary>
    public const string OnboardingCompleted = "onboarding_completed";

    /// <summary>Legacy mobile metric retained for backward-compatible increments.</summary>
    public const string PickSomethingUsed = "pick_something_used";

    /// <summary>Legacy mobile metric retained for backward-compatible increments.</summary>
    public const string AiRecommendationsUsed = "ai_recommendations_used";

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        DiscoverOpened,
        AdvancedDiscoverOpened,
        StreamingServicesOpened,
        NowInTheatersOpened,
        OnTvThisWeekOpened,
        WorldCinemaOpened,
        ContentDetailOpened,
        PickSomethingOpened,
        PickSomethingGenerated,
        AiRecommendationsOpened,
        AiRecommendationsGenerated,
        SearchSubmitted,
        WatchlistCreated,
        ReviewCreated,
        RatingCreated,
        LibraryOpened,
        LibraryFilterSelected,
        InsightsOpened,
        DetailShareOpened,
        SharedContentLinkOpened,
        YearStoryShared,
        DnaCardShared,
        StoreReviewRequestedWatch,
        StoreReviewRequestedImport,
        StoreReviewRequestedAchievement,
        OnboardingStarted,
        OnboardingPlatformsSaved,
        OnboardingPlatformsSkipped,
        OnboardingTasteRated,
        OnboardingTasteImport,
        OnboardingTasteSkipped,
        OnboardingSkippedAll,
        OnboardingCompleted,
        PickSomethingUsed,
        AiRecommendationsUsed,
    };

    public static bool IsAllowed(string? metricName) =>
        !string.IsNullOrWhiteSpace(metricName) && Allowed.Contains(metricName.Trim());
}
