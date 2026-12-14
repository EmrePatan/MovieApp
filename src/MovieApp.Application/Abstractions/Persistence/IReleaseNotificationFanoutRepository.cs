using MovieApp.Application.Models.ReleaseNotifications;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Persistence;

public interface IReleaseNotificationFanoutRepository
{
    /// <summary>The release region of each user, with the default filled in.</summary>
    Task<IReadOnlyDictionary<Guid, (string Region, DateTime? ChangedAtUtc)>> GetUserRegionsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogReleaseEvent>> GetEventsByIdsAsync(
        IReadOnlyCollection<Guid> catalogReleaseEventIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogFollow>> GetEstablishedFollowsByTvShowIdsAsync(
        IReadOnlyCollection<Guid> tvShowIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogFollow>> GetMovieFollowsByMovieIdsAsync(
        IReadOnlyCollection<Guid> movieIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, string>> GetTvShowTitlesByIdsAsync(
        IReadOnlyCollection<Guid> tvShowIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, string>> GetMovieTitlesByIdsAsync(
        IReadOnlyCollection<Guid> movieIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserReleaseNotification>> GetNotificationsByBucketsAsync(
        IReadOnlyCollection<ReleaseNotificationBucketKey> bucketKeys,
        CancellationToken cancellationToken = default);

    Task<HashSet<(Guid UserId, Guid CatalogReleaseEventId)>> GetExistingEventLinksAsync(
        IReadOnlyCollection<Guid> catalogReleaseEventIds,
        CancellationToken cancellationToken = default);

    Task<(int NotificationsCreated, int EventLinksCreated)> UpsertNotificationsAndLinksAsync(
        IReadOnlyList<UserReleaseNotification> newNotifications,
        IReadOnlyList<UserReleaseNotification> notificationsToUpdate,
        IReadOnlyList<UserReleaseNotificationEvent> newEventLinks,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetPendingFanoutEventIdsAsync(
        int batchSize,
        CancellationToken cancellationToken = default);
}
