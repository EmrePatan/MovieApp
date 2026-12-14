using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence.Search;

namespace MovieApp.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options), IApplicationDbContext, IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<Movie> Movies => Set<Movie>();

    public DbSet<MovieRegionalRelease> MovieRegionalReleases => Set<MovieRegionalRelease>();

    public DbSet<TvShow> TvShows => Set<TvShow>();

    public DbSet<Genre> Genres => Set<Genre>();

    public DbSet<MovieGenre> MovieGenres => Set<MovieGenre>();

    public DbSet<TvShowGenre> TvShowGenres => Set<TvShowGenre>();

    public DbSet<Keyword> Keywords => Set<Keyword>();

    public DbSet<KeywordDisplayProfile> KeywordDisplayProfiles => Set<KeywordDisplayProfile>();

    public DbSet<MovieKeyword> MovieKeywords => Set<MovieKeyword>();

    public DbSet<TvShowKeyword> TvShowKeywords => Set<TvShowKeyword>();

    public DbSet<KeywordExternalReference> KeywordExternalReferences => Set<KeywordExternalReference>();

    public DbSet<KeywordLocalization> KeywordLocalizations => Set<KeywordLocalization>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<MoviePerson> MoviePeople => Set<MoviePerson>();

    public DbSet<TvShowPerson> TvShowPeople => Set<TvShowPerson>();

    public DbSet<Season> Seasons => Set<Season>();

    public DbSet<Episode> Episodes => Set<Episode>();

    public DbSet<User> Users => Set<User>();

    public DbSet<SyntheticSocialPersona> SyntheticSocialPersonas => Set<SyntheticSocialPersona>();

    public DbSet<SyntheticSocialAction> SyntheticSocialActions => Set<SyntheticSocialAction>();

    public DbSet<UserFollow> UserFollows => Set<UserFollow>();

    public DbSet<UserPrivacySettings> UserPrivacySettings => Set<UserPrivacySettings>();

    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();

    public DbSet<SocialActivity> SocialActivities => Set<SocialActivity>();

    public DbSet<AwardPickPost> AwardPickPosts => Set<AwardPickPost>();

    public DbSet<SocialActivityLike> SocialActivityLikes => Set<SocialActivityLike>();

    public DbSet<SocialComment> SocialComments => Set<SocialComment>();

    public DbSet<SocialCommentLike> SocialCommentLikes => Set<SocialCommentLike>();

    public DbSet<SocialReport> SocialReports => Set<SocialReport>();

    public DbSet<SocialNotification> SocialNotifications => Set<SocialNotification>();

    public DbSet<DirectConversation> DirectConversations => Set<DirectConversation>();

    public DbSet<DirectConversationParticipant> DirectConversationParticipants => Set<DirectConversationParticipant>();

    public DbSet<DirectMessage> DirectMessages => Set<DirectMessage>();


    public DbSet<UserExternalLogin> UserExternalLogins => Set<UserExternalLogin>();

    public DbSet<MediaConnection> MediaConnections => Set<MediaConnection>();

    public DbSet<Favorite> Favorites => Set<Favorite>();

    public DbSet<RecommendationDismissal> RecommendationDismissals => Set<RecommendationDismissal>();

    public DbSet<Watchlist> Watchlists => Set<Watchlist>();

    public DbSet<WatchlistItem> WatchlistItems => Set<WatchlistItem>();

    public DbSet<UserWatchlistShare> UserWatchlistShares => Set<UserWatchlistShare>();

    public DbSet<WatchlistMember> WatchlistMembers => Set<WatchlistMember>();

    public DbSet<Rating> Ratings => Set<Rating>();

    public DbSet<Review> Reviews => Set<Review>();

    public DbSet<WatchedMovie> WatchedMovies => Set<WatchedMovie>();

    public DbSet<WatchedEpisode> WatchedEpisodes => Set<WatchedEpisode>();

    public DbSet<SearchHistory> SearchHistories => Set<SearchHistory>();

    public DbSet<SearchProviderRefresh> SearchProviderRefreshes => Set<SearchProviderRefresh>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();

    public DbSet<CatalogFollow> CatalogFollows => Set<CatalogFollow>();

    public DbSet<CatalogReleaseEvent> CatalogReleaseEvents => Set<CatalogReleaseEvent>();

    public DbSet<UserReleaseNotification> UserReleaseNotifications => Set<UserReleaseNotification>();

    public DbSet<UserReleaseNotificationEvent> UserReleaseNotificationEvents => Set<UserReleaseNotificationEvent>();

    public DbSet<TvShowCatalogSyncState> TvShowCatalogSyncStates => Set<TvShowCatalogSyncState>();

    public DbSet<TmdbTvChangesSyncCheckpoint> TmdbTvChangesSyncCheckpoints => Set<TmdbTvChangesSyncCheckpoint>();

    public DbSet<TmdbChangesFailedTarget> TmdbChangesFailedTargets => Set<TmdbChangesFailedTarget>();

    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<UserNotificationPreference> UserNotificationPreferences => Set<UserNotificationPreference>();
    public DbSet<UserWatchPlatformPreference> UserWatchPlatformPreferences => Set<UserWatchPlatformPreference>();
    public DbSet<UserWatchGoal> UserWatchGoals => Set<UserWatchGoal>();

    public DbSet<WatchAvailabilitySnapshot> WatchAvailabilitySnapshots => Set<WatchAvailabilitySnapshot>();

    public DbSet<WatchRoom> WatchRooms => Set<WatchRoom>();

    public DbSet<WatchRoomParticipant> WatchRoomParticipants => Set<WatchRoomParticipant>();

    public DbSet<WatchRoomCandidate> WatchRoomCandidates => Set<WatchRoomCandidate>();

    public DbSet<WatchRoomVote> WatchRoomVotes => Set<WatchRoomVote>();

    public DbSet<InviteCode> InviteCodes => Set<InviteCode>();

    public DbSet<InviteCodeClaim> InviteCodeClaims => Set<InviteCodeClaim>();

    public DbSet<AwardEvent> AwardEvents => Set<AwardEvent>();

    public DbSet<AwardCategory> AwardCategories => Set<AwardCategory>();

    public DbSet<AwardNominee> AwardNominees => Set<AwardNominee>();

    public DbSet<AwardPrediction> AwardPredictions => Set<AwardPrediction>();

    public DbSet<AwardEventResult> AwardEventResults => Set<AwardEventResult>();

    public DbSet<WatchTogetherPost> WatchTogetherPosts => Set<WatchTogetherPost>();

    public DbSet<WatchTogetherPostFilm> WatchTogetherPostFilms => Set<WatchTogetherPostFilm>();

    public DbSet<WatchTogetherPostMember> WatchTogetherPostMembers => Set<WatchTogetherPostMember>();

    public DbSet<LibraryImportJob> LibraryImportJobs => Set<LibraryImportJob>();

    public DbSet<LibraryImportRow> LibraryImportRows => Set<LibraryImportRow>();

    public DbSet<StreamingLeavingItem> StreamingLeavingItems => Set<StreamingLeavingItem>();

    public DbSet<StreamingLeavingRegion> StreamingLeavingRegions => Set<StreamingLeavingRegion>();

    public DbSet<StreamingApiUsage> StreamingApiUsage => Set<StreamingApiUsage>();

    public DbSet<PushNotificationDelivery> PushNotificationDeliveries => Set<PushNotificationDelivery>();

    public DbSet<ProductMetricDaily> ProductMetricDaily => Set<ProductMetricDaily>();

    public DbSet<ExternalRatingSnapshot> ExternalRatingSnapshots => Set<ExternalRatingSnapshot>();

    public DbSet<ContentSearchTitle> ContentSearchTitles => Set<ContentSearchTitle>();

    public DbSet<ContentLocalizedPoster> ContentLocalizedPosters => Set<ContentLocalizedPoster>();

    public DbSet<CatalogGenreRepairAttempt> CatalogGenreRepairAttempts => Set<CatalogGenreRepairAttempt>();

    public DbSet<DailyPuzzle> DailyPuzzles => Set<DailyPuzzle>();

    public DbSet<DailyPuzzleAttempt> DailyPuzzleAttempts => Set<DailyPuzzleAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        SearchPostgresFunctionMapping.MapSearchPostgresFunctions(modelBuilder);

        base.OnModelCreating(modelBuilder);
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        await Database.ExecuteInRetriableTransactionAsync(
            async ct =>
            {
                await action(ct);
                await SaveChangesAsync(ct);
            },
            cancellationToken);
    }
}
