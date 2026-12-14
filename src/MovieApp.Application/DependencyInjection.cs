using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Abstractions.TvShows;
using MovieApp.Application.Caching;
using MovieApp.Application.Services.Home;
using MovieApp.Application.Services.Library;
using MovieApp.Application.Services.Favorites;
using MovieApp.Application.Services.Identity;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.People;
using MovieApp.Application.Services.Ratings;
using MovieApp.Application.Services.Recommendations;
using MovieApp.Application.Services.Discovery;
using MovieApp.Application.Services.Search;
using MovieApp.Application.Services.Reviews;
using MovieApp.Application.Services.TvShows;
using MovieApp.Application.Services.MediaConnections;
using MovieApp.Application.Services.WatchHistory;
using MovieApp.Application.Abstractions.ReleaseDetection;
using MovieApp.Application.Services.ReleaseDetection;
using MovieApp.Application.Services.PushDevices;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Application.Services.ReleaseNotifications;
using MovieApp.Application.Services.HotRelease;
using MovieApp.Application.Services.TvShowChanges;
using MovieApp.Application.Services.Catalog;
using MovieApp.Application.Services.MovieChanges;
using MovieApp.Application.Services.TvShowFollows;
using MovieApp.Application.Services.MovieFollows;
using MovieApp.Application.Services.CatalogFollows;
using MovieApp.Application.Services.MovieRelease;
using MovieApp.Application.Services.Watchlists;
using MovieApp.Application.Services.WatchlistShare;
using MovieApp.Application.Services.Collections;
using MovieApp.Application.Services.Notifications;
using MovieApp.Application.Services.Keywords;
using MovieApp.Application.Services.RegionalRelease;
using MovieApp.Application.Services.TvUpcomingEpisodes;
using MovieApp.Application.Services.ProductMetrics;
using MovieApp.Application.Services.Insights;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.ExternalRatings;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ISearchMoviesService, SearchMoviesService>();
        services.AddScoped<IDetailKeywordOverlayService, DetailKeywordOverlayService>();
        services.AddScoped<IGetMovieByIdService, GetMovieByIdService>();
        services.AddScoped<IGetMovieByTmdbIdService, GetMovieByTmdbIdService>();
        services.AddScoped<IGetMovieCreditsService, GetMovieCreditsService>();
        services.AddScoped<IGetMovieWatchProvidersService, GetMovieWatchProvidersService>();
        services.AddScoped<IGetMovieVideosService, GetMovieVideosService>();
        services.AddScoped<IGetMovieImagesService, GetMovieImagesService>();
        services.AddScoped<IGetPersonByTmdbIdService, GetPersonByTmdbIdService>();
        services.AddScoped<IGetPersonImagesService, GetPersonImagesService>();
        services.AddScoped<IGetCollectionService, GetCollectionService>();
        services.AddScoped<IDetailLocalizationOverlayService, DetailLocalizationOverlayService>();
        services.AddScoped<ISummaryLocalizationOverlayService, SummaryLocalizationOverlayService>();
        services.AddScoped<SearchItemCatalogMetadataEnricher>();
        services.AddScoped<CatalogSearchItemDisplayTitleEnricher>();
        services.AddScoped<IContentLocalizedPosterSynchronizer, ContentLocalizedPosterSynchronizer>();
        services.AddScoped<IContentLocalizedPosterBackfillService, ContentLocalizedPosterBackfillService>();
        services.AddScoped<IKeywordLocalizationBackfillService, KeywordLocalizationBackfillService>();
        services.AddScoped<IKeywordLocalizationCoverageService, KeywordLocalizationCoverageService>();

        services.AddScoped<ISearchTvShowsService, SearchTvShowsService>();
        services.AddScoped<IGetTvShowByIdService>(static sp => new GetTvShowByIdService(
            sp.GetRequiredService<ITvShowSeasonSummaryHydrator>(),
            sp.GetRequiredService<ITvShowCatalogSyncStateService>(),
            sp.GetRequiredService<ICacheService>(),
            sp.GetRequiredService<IContentLocalizedPosterRepository>(),
            sp.GetRequiredService<IContentLocalizedPosterSynchronizer>(),
            sp.GetRequiredService<ITvShowDataProvider>(),
            sp.GetRequiredService<ITvShowExternalIdLookup>(),
            sp.GetRequiredService<IDetailLocalizationOverlayService>(),
            sp.GetRequiredService<IDetailKeywordOverlayService>()));
        services.AddScoped<ITvShowExternalIdLookup, TvShowExternalIdLookup>();
        services.AddScoped<IGetTvShowByTmdbIdService, GetTvShowByTmdbIdService>();
        services.AddScoped<ITvShowSeasonSummaryHydrator, TvShowSeasonSummaryHydrator>();
        services.AddScoped<ITvShowCatalogSyncStateService, TvShowCatalogSyncStateService>();
        services.AddScoped<IGetTvShowCreditsService, GetTvShowCreditsService>();
        services.AddScoped<IGetTvShowWatchProvidersService, GetTvShowWatchProvidersService>();
        services.AddScoped<IGetTvShowVideosService, GetTvShowVideosService>();
        services.AddScoped<IGetTvShowImagesService, GetTvShowImagesService>();
        services.AddScoped<IGetSeasonService, GetSeasonService>();
        services.AddScoped<IRegularSeasonEpisodeIngestionService, RegularSeasonEpisodeIngestionService>();
        services.AddScoped<IGetEpisodeService, GetEpisodeService>();

        services.AddScoped<IRegisterUserService, RegisterUserService>();
        services.AddScoped<IAuthenticationSessionService, AuthenticationSessionService>();
        services.AddScoped<ILoginUserService, LoginUserService>();
        services.AddScoped<ISocialAuthService, SocialAuthService>();
        services.AddScoped<IGetCurrentUserService, GetCurrentUserService>();
        services.AddScoped<IProfileStatisticsCache, ProfileStatisticsCache>();
        services.AddScoped<IInsightsCache, InsightsCache>();
        services.AddSingleton<InsightsV3LoadCoordinator>();
        services.AddSingleton<HomeRecommendationLoadCoordinator>();
        services.AddSingleton<PersonalizedHomeLoadCoordinator>();
        services.AddSingleton<LibrarySearchLoadCoordinator>();
        services.AddSingleton<KeywordDiscoverSearchLoadCoordinator>();
        services.AddScoped<IUserAnalyticsCacheInvalidator, UserAnalyticsCacheInvalidator>();
        services.AddScoped<IInsightsV3Service, InsightsV3Service>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IAccountReauthenticationService, AccountReauthenticationService>();
        services.AddScoped<IUserCredentialMethodsService, UserCredentialMethodsService>();
        services.AddScoped<IUserAvatarPresentationService, UserAvatarPresentationService>();
        services.AddScoped<IUserAvatarService, UserAvatarService>();
        services.AddScoped<IForgotPasswordService, ForgotPasswordService>();
        services.AddScoped<IResetPasswordService, ResetPasswordService>();
        services.AddScoped<IVerifyEmailService, VerifyEmailService>();
        services.AddScoped<IResendVerificationService, ResendVerificationService>();

        services.AddScoped<IRecommendationDismissalService, RecommendationDismissalService>();
        services.AddScoped<IAddMovieFavoriteService, AddMovieFavoriteService>();
        services.AddScoped<IRemoveMovieFavoriteService, RemoveMovieFavoriteService>();
        services.AddScoped<IAddTvShowFavoriteService, AddTvShowFavoriteService>();
        services.AddScoped<IRemoveTvShowFavoriteService, RemoveTvShowFavoriteService>();
        services.AddScoped<IGetFavoritesService, GetFavoritesService>();
        services.AddScoped<IGetFavoriteStatusService, GetFavoriteStatusService>();

        services.AddScoped<IGetTvShowFollowStatusService, GetTvShowFollowStatusService>();
        services.AddScoped<IUpsertTvShowFollowService, UpsertTvShowFollowService>();
        services.AddScoped<IRemoveTvShowFollowService, RemoveTvShowFollowService>();
        services.AddScoped<IGetTvShowFollowsService, GetTvShowFollowsService>();
        services.AddScoped<ITvShowFollowBaselineService, TvShowFollowBaselineService>();

        services.AddScoped<IGetMovieFollowStatusService, GetMovieFollowStatusService>();
        services.AddScoped<IUpsertMovieFollowService, UpsertMovieFollowService>();
        services.AddScoped<IRemoveMovieFollowService, RemoveMovieFollowService>();
        services.AddScoped<IGetCatalogFollowsService, GetCatalogFollowsService>();
        services.AddScoped<IGetCatalogUpcomingService, GetCatalogUpcomingService>();
        services.AddScoped<ITvUpcomingEpisodeSyncService, TvUpcomingEpisodeSyncService>();

        services.AddScoped<IReleaseDetector, ReleaseDetector>();
        services.AddScoped<IReleaseNotificationFanoutService, ReleaseNotificationFanoutService>();
        services.AddScoped<IMovieReleaseFollowCleanupService, MovieReleaseFollowCleanupService>();
        services.AddScoped<IRegionalEffectiveReleaseResolver, RegionalEffectiveReleaseResolver>();
        services.AddScoped<IMovieReleaseCheckService, MovieReleaseCheckService>();
        services.AddScoped<Services.Trailers.ITrailerCheckService, Services.Trailers.TrailerCheckService>();

        services.AddScoped<IRegisterPushDeviceService, RegisterPushDeviceService>();
        services.AddScoped<IUnregisterPushDeviceService, UnregisterPushDeviceService>();

        services.AddScoped<IPushNotificationDeliveryPreparationService, PushNotificationDeliveryPreparationService>();
        services.AddScoped<IPushNotificationDispatchService, PushNotificationDispatchService>();
        services.AddScoped<IPushNotificationReceiptService, PushNotificationReceiptService>();

        services.AddScoped<ITmdbTvChangesSyncService, TmdbTvChangesSyncService>();
        services.AddScoped<ITvShowChangesTargetedRefreshService, TvShowChangesTargetedRefreshService>();
        services.AddScoped<ITmdbMovieChangesSyncService, TmdbMovieChangesSyncService>();
        services.AddScoped<IMovieChangesTargetedRefreshService, MovieChangesTargetedRefreshService>();
        services.AddScoped<ICatalogMetadataFreshnessSafetyNetService, CatalogMetadataFreshnessSafetyNetService>();
        services.AddScoped<ICatalogMetadataFreshnessDiagnosticsService, CatalogMetadataFreshnessDiagnosticsService>();
        services.AddScoped<ITvShowCatalogDetailsCacheInvalidator, TvShowCatalogDetailsCacheInvalidator>();
        services.AddScoped<IMovieCatalogDetailsCacheInvalidator, MovieCatalogDetailsCacheInvalidator>();

        services.AddScoped<IHotReleaseCheckService, HotReleaseCheckService>();
        services.AddScoped<IHotReleaseCandidateProcessor, HotReleaseCandidateProcessor>();

        services.AddScoped<ICreateWatchlistService, CreateWatchlistService>();
        services.AddScoped<IUpdateWatchlistService, UpdateWatchlistService>();
        services.AddScoped<IDeleteWatchlistService, DeleteWatchlistService>();
        services.AddScoped<IGetWatchlistsService, GetWatchlistsService>();
        services.AddScoped<IGetWatchlistService, GetWatchlistService>();
        services.AddScoped<IAddMovieToWatchlistService, AddMovieToWatchlistService>();
        services.AddScoped<IRemoveMovieFromWatchlistService, RemoveMovieFromWatchlistService>();
        services.AddScoped<IAddTvShowToWatchlistService, AddTvShowToWatchlistService>();
        services.AddScoped<IRemoveTvShowFromWatchlistService, RemoveTvShowFromWatchlistService>();
        services.AddScoped<IGetWatchlistItemsService, GetWatchlistItemsService>();
        services.AddScoped<IGetWatchlistMembershipService, GetWatchlistMembershipService>();
        services.AddScoped<IWatchlistShareService, WatchlistShareService>();
        services.AddScoped<MovieApp.Application.Services.WatchRooms.IWatchRoomDeckBuilder, MovieApp.Application.Services.WatchRooms.WatchRoomDeckBuilder>();

        services.AddScoped<IRatingService, RatingService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IReviewTranslationService, ReviewTranslationService>();

        services.AddScoped<IWatchHistoryService, WatchHistoryService>();
        services.AddScoped<IWatchDateService, WatchDateService>();
        services.AddScoped<MovieApp.Application.Services.LibraryImports.ILibraryImportRowProcessor, MovieApp.Application.Services.LibraryImports.LibraryImportRowProcessor>();
        services.AddScoped<MovieApp.Application.Services.LibraryImports.ILibraryImportJobRunner, MovieApp.Application.Services.LibraryImports.LibraryImportJobRunner>();
        services.AddScoped<MovieApp.Application.Services.LibraryImports.ILibraryImportJobService, MovieApp.Application.Services.LibraryImports.LibraryImportJobService>();
        services.AddScoped<MovieApp.Application.Services.ShareIntake.ISharedLinkResolver, MovieApp.Application.Services.ShareIntake.SharedLinkResolver>();
        services.AddScoped<IWatchStatusBatchService, WatchStatusBatchService>();

        services.AddScoped<IMediaConnectionService, MediaConnectionService>();
        services.AddScoped<IPlexWebhookService, PlexWebhookService>();

        services.AddScoped<IUnifiedSearchProviderIngestionService, UnifiedSearchProviderIngestionService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IAutocompleteService, AutocompleteService>();
        services.AddSingleton<DiscoveryCacheLoadCoordinator>();
        services.AddSingleton<ExplorePreviewLoadCoordinator>();
        services.AddSingleton<HomeLoadCoordinator>();
        services.AddSingleton<HotThisWeekLoadCoordinator>();
        services.AddScoped<IDiscoveryService, DiscoveryService>();
        services.AddScoped<ITrendingWeekListService, TrendingWeekListService>();
        services.AddScoped<IDiscoverBrowseService, DiscoverBrowseService>();
        services.AddScoped<ITransactionalStreamOfferFilter, TransactionalStreamOfferFilter>();
        services.AddScoped<IAdvancedDiscoverService, AdvancedDiscoverService>();
        services.AddScoped<IDiscoveryWatchProvidersService, DiscoveryWatchProvidersService>();
        services.AddScoped<INowInTheatersService, NowInTheatersService>();
        services.AddScoped<IOnTvThisWeekService, OnTvThisWeekService>();
        services.AddScoped<IWorldCinemaService, WorldCinemaService>();
        services.AddScoped<IPickSomethingService, PickSomethingService>();
        services.AddScoped<IExplorePreviewService, ExplorePreviewService>();
        services.AddScoped<IKeywordDiscoverSearchService, KeywordDiscoverSearchService>();
        services.AddScoped<ICatalogKeywordIngestionService, CatalogKeywordIngestionService>();
        services.AddSingleton<ICatalogKeywordReadPathScheduler, BackgroundCatalogKeywordReadPathScheduler>();
        services.AddScoped<ICatalogKeywordBackfillItemProcessor, CatalogKeywordBackfillItemProcessor>();
        services.AddScoped<ICatalogKeywordBackfillService, CatalogKeywordBackfillService>();
        services.AddScoped<IMdbListKeywordIngestionService, MdbListKeywordIngestionService>();
        services.AddScoped<IMdbListKeywordBackfillItemProcessor, MdbListKeywordBackfillItemProcessor>();
        services.AddScoped<IMdbListKeywordBackfillService, MdbListKeywordBackfillService>();
        services.AddScoped<ICatalogGenreBackfillItemProcessor, CatalogGenreBackfillItemProcessor>();
        services.AddScoped<ICatalogGenreBackfillService, CatalogGenreBackfillService>();
        services.AddScoped<ICatalogProviderUpsertService, CatalogProviderUpsertService>();
        services.AddScoped<IContentSearchTitleProviderEnrichmentService, ContentSearchTitleProviderEnrichmentService>();
        services.AddScoped<IGenreService, GenreService>();
        services.AddScoped<ISearchHistoryService, SearchHistoryService>();
        services.AddSingleton<IKeywordAffinityPreferenceBuilder, KeywordAffinityPreferenceBuilder>();
        services.AddScoped<IRecommendationService, RecommendationService>();
        services.AddScoped<IHomeGlobalSectionsProvider, HomeGlobalSectionsProvider>();
        services.AddScoped<IHotThisWeekTrendingSnapshotService, HotThisWeekTrendingSnapshotService>();
        services.AddScoped<IHotThisWeekService, HotThisWeekService>();
        services.AddScoped<IHomeWeeklyTrendingSectionService, HomeWeeklyTrendingSectionService>();
        services.AddScoped<IHomeTopRatedService, HomeTopRatedService>();
        services.AddScoped<IGetHomeComingUpService, GetHomeComingUpService>();
        services.AddScoped<IHomeService, HomeService>();

        services.AddScoped<IGetNotificationsService, GetNotificationsService>();
        services.AddScoped<IGetUnreadNotificationCountService, GetUnreadNotificationCountService>();
        services.AddScoped<IMarkNotificationReadService, MarkNotificationReadService>();
        services.AddScoped<IMarkAllNotificationsReadService, MarkAllNotificationsReadService>();
        services.AddScoped<IDeleteNotificationService, DeleteNotificationService>();
        services.AddScoped<INotificationInboxCleanupService, NotificationInboxCleanupService>();
        services.AddScoped<IIncrementProductMetricService, IncrementProductMetricService>();
        services.AddScoped<ICatalogPublicSharePageService, CatalogPublicSharePageService>();
        services.AddScoped<IPublicWebLandingService, PublicWebLandingService>();
        services.AddScoped<IPublicWatchlistSharePageService, PublicWatchlistSharePageService>();
        services.AddScoped<IPublicProfilePageService, PublicProfilePageService>();
        services.AddSingleton<PublicWebSiteRenderer>();
        services.AddSingleton<CatalogPublicSharePageRenderer>();
        services.AddScoped<Services.DailyGuess.IDailyGuessService, Services.DailyGuess.DailyGuessService>();
        services.AddScoped<Services.DailyGuess.IDailyGuessAccountService, Services.DailyGuess.DailyGuessAccountService>();
        services.AddScoped<ILibraryService, LibraryService>();
        services.AddScoped<ILibraryActionStatusService, LibraryActionStatusService>();

        services.AddScoped<ExternalRatingsAccessService>();
        services.AddScoped<Services.StreamingLeaving.IStreamingLeavingFetchService,
            Services.StreamingLeaving.StreamingLeavingFetchService>();
        services.AddScoped<Services.StreamingLeaving.IStreamingLeavingQueryService,
            Services.StreamingLeaving.StreamingLeavingQueryService>();
        services.AddScoped<IGetMovieExternalRatingsService, GetMovieExternalRatingsService>();
        services.AddScoped<IGetTvShowExternalRatingsService, GetTvShowExternalRatingsService>();
        services.AddScoped<IExternalRatingsRefreshService, ExternalRatingsRefreshService>();

        return services;
    }
}
