namespace MovieApp.Application.Abstractions.Social;

public sealed record SocialFeedItemResult(
    Guid Id, Guid ActorId, string UserName, string DisplayName, string? AvatarUrl,
    string ActivityType, DateTime CreatedAt,
    Guid TargetContentId, string TargetContentType, string TargetTitle,
    string? TargetOriginalTitle, string? TargetSubtitle, string? PosterPath, int? RatingScore, string? ReviewExcerpt,
    int LikesCount, int CommentsCount, bool IsLikedByMe,
    Guid? CatalogNavigationId, string? CatalogNavigationType,
    int? CatalogSeasonNumber = null,
    int? CatalogEpisodeNumber = null,
    Guid? ReviewId = null, string? ReviewAuthoringLocale = null, DateTime? ReviewUpdatedAt = null,
    SocialCommentResult? HighlightComment = null,
    string? HighlightCommentParentContent = null,
    string? HighlightCommentParentDisplayName = null,
    int? HighlightCommentAuthorRatingScore = null,
    SocialWatchTogetherResult? WatchTogether = null,
    SocialAwardPicksResult? AwardPicks = null);

/// <param name="Picks">The first few picks; <paramref name="TotalPicks"/> counts them all.</param>
public sealed record SocialAwardPicksResult(
    string EventSlug,
    string EventName,
    int TotalPicks,
    int CategoryCount,
    IReadOnlyList<SocialAwardPick> Picks);

public sealed record SocialAwardPick(
    string CategoryKey,
    string CategoryName,
    string NomineeName,
    string? Subtitle,
    string? PosterPath,
    string? ProfilePath);

/// <summary>
/// A shared room result. <paramref name="Members"/> holds only those the viewer may see by name, never
/// the sharer; everyone else is just part of <paramref name="ParticipantCount"/>.
/// </summary>
public sealed record SocialWatchTogetherResult(
    int ParticipantCount,
    IReadOnlyList<SocialWatchTogetherMember> Members,
    IReadOnlyList<SocialWatchTogetherFilm> Films,
    bool IsViewerNamed);

public sealed record SocialWatchTogetherMember(Guid UserId, string UserName, string DisplayName, string? AvatarUrl);

public sealed record SocialWatchTogetherFilm(Guid MovieId, string Title, string? PosterPath);

public sealed record SocialFeedPageResult(IReadOnlyList<SocialFeedItemResult> Items, string? NextCursor);

public interface ISocialFeedService
{
    Task<SocialFeedPageResult> GetFeedAsync(
        string? cursor,
        int pageSize,
        SocialFeedMode mode = SocialFeedMode.Mixed,
        string? contentLocale = null,
        CancellationToken cancellationToken = default);
    Task<SocialFeedPageResult> GetUserActivitiesAsync(
        Guid userId,
        string? cursor,
        int pageSize,
        string? contentLocale = null,
        CancellationToken cancellationToken = default);
    Task<SocialFeedPageResult> GetUserWatchTogetherPostsAsync(
        Guid userId,
        string? cursor,
        int pageSize,
        string? contentLocale = null,
        CancellationToken cancellationToken = default);
    Task<SocialFeedItemResult> GetActivityAsync(
        Guid activityId,
        string? contentLocale = null,
        CancellationToken cancellationToken = default);
}
