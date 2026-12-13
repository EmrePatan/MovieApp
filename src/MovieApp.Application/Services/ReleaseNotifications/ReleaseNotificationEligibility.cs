using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.ReleaseNotifications;

internal static class ReleaseNotificationEligibility
{
    public static bool CanFanOutSource(CatalogReleaseEventSource source) =>
        source != CatalogReleaseEventSource.BaselineAbsorb;

    public static bool MatchesPreference(CatalogReleaseEvent releaseEvent, CatalogFollow follow) =>
        releaseEvent.EventType switch
        {
            CatalogReleaseEventType.NewEpisode =>
                follow.ContentType == CatalogContentType.Tv && follow.NotifyNewEpisodes,
            CatalogReleaseEventType.NewSeasonPremiere or CatalogReleaseEventType.SeasonDateAnnounced =>
                follow.ContentType == CatalogContentType.Tv && follow.NotifyNewSeasons,
            CatalogReleaseEventType.MovieReleased
                or CatalogReleaseEventType.MovieInTheaters
                or CatalogReleaseEventType.MovieDigital
                or CatalogReleaseEventType.MovieDateChanged =>
                follow.ContentType == CatalogContentType.Movie && follow.NotifyMovieRelease,
            CatalogReleaseEventType.Trailer =>
                follow.ContentType == CatalogContentType.Tv || follow.NotifyMovieRelease,
            _ => false
        };

    /// <summary>
    /// A dated event belongs to one country. After a user moves, only what happens from then on counts.
    /// </summary>
    public static bool MatchesRegion(
        CatalogReleaseEvent releaseEvent,
        (string Region, DateTime? ChangedAtUtc) user)
    {
        if (releaseEvent.Region != user.Region)
        {
            return false;
        }

        if (user.ChangedAtUtc is not { } changedAt)
        {
            return true;
        }

        return releaseEvent.DetectedAtUtc >= changedAt
            && (releaseEvent.EventType == CatalogReleaseEventType.MovieDateChanged
                || releaseEvent.ReleaseAtUtc.Date >= changedAt.Date.AddDays(-1));
    }

    public static bool IsWithinNotificationBoundary(CatalogReleaseEvent releaseEvent, CatalogFollow follow)
    {
        // News is only news to someone who was already following when it broke.
        if (releaseEvent.EventType is CatalogReleaseEventType.MovieDateChanged
            or CatalogReleaseEventType.SeasonDateAnnounced)
        {
            return releaseEvent.DetectedAtUtc >= follow.CreatedAt;
        }

        // ReleaseAtUtc of a trailer is its publish time.
        if (releaseEvent.EventType == CatalogReleaseEventType.Trailer)
        {
            return releaseEvent.ReleaseAtUtc >= follow.CreatedAt;
        }

        if (releaseEvent.EventType is CatalogReleaseEventType.MovieReleased
            or CatalogReleaseEventType.MovieInTheaters
            or CatalogReleaseEventType.MovieDigital)
        {
            return true;
        }

        if (follow.ContentType != CatalogContentType.Tv || !follow.NotifyFromUtc.HasValue)
        {
            return false;
        }

        var releaseDate = DateOnly.FromDateTime(releaseEvent.ReleaseAtUtc);
        var notifyFromDate = DateOnly.FromDateTime(follow.NotifyFromUtc.Value);
        return releaseDate >= notifyFromDate;
    }

    public static UserReleaseNotificationType MapNotificationType(CatalogReleaseEventType eventType) =>
        eventType switch
        {
            CatalogReleaseEventType.NewEpisode => UserReleaseNotificationType.NewEpisodes,
            CatalogReleaseEventType.NewSeasonPremiere => UserReleaseNotificationType.NewSeason,
            CatalogReleaseEventType.MovieReleased => UserReleaseNotificationType.MovieReleased,
            CatalogReleaseEventType.MovieInTheaters => UserReleaseNotificationType.MovieInTheaters,
            CatalogReleaseEventType.MovieDigital => UserReleaseNotificationType.MovieDigital,
            CatalogReleaseEventType.MovieDateChanged => UserReleaseNotificationType.ReleaseDateChanged,
            CatalogReleaseEventType.SeasonDateAnnounced => UserReleaseNotificationType.SeasonDateAnnounced,
            CatalogReleaseEventType.Trailer => UserReleaseNotificationType.Trailer,
            _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, "Unsupported release event type.")
        };
}
