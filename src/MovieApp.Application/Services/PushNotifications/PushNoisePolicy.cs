using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.PushNotifications;

/// <summary>Rules that keep release pushes from becoming noise.</summary>
public static class PushNoisePolicy
{
    /// <summary>Most "news" pushes one user gets within <see cref="DailyCapWindow"/>.</summary>
    public const int LowPriorityDailyCap = 2;

    /// <summary>Marks a delivery held back by the cap. The weekly digest counts these.</summary>
    public const string DailyCapCode = "DailyCap";

    public static readonly TimeSpan DailyCapWindow = TimeSpan.FromHours(24);

    /// <summary>News about a title can wait. Something becoming watchable cannot.</summary>
    public static readonly IReadOnlyList<UserReleaseNotificationType> LowPriorityTypes =
    [
        UserReleaseNotificationType.Trailer,
        UserReleaseNotificationType.ReleaseDateChanged,
        UserReleaseNotificationType.SeasonDateAnnounced
    ];

    public static bool IsLowPriority(UserReleaseNotificationType type) => LowPriorityTypes.Contains(type);

    /// <summary>Marks a delivery dropped because the user switched its type off before it went out.</summary>
    public const string SwitchedOffCode = "SwitchedOff";

    /// <summary>
    /// A notification older than this is no longer news. Without the limit a newly installed device would
    /// receive the user's whole history at once.
    /// </summary>
    public static readonly TimeSpan MaxPreparationAge = TimeSpan.FromHours(24);

    /// <summary>Whether the user's switches allow a push of this type. No row means everything is on.</summary>
    public static bool IsAllowed(UserReleaseNotificationType type, UserNotificationPreference? preference)
    {
        if (preference is null)
        {
            return true;
        }

        // The digest has its own switch and does not hang under the release switch.
        if (type == UserReleaseNotificationType.WeeklyDigest)
        {
            return preference.WeeklyDigestPushEnabled;
        }

        return preference.ReleasePushEnabled && type switch
        {
            UserReleaseNotificationType.NewEpisodes => preference.EpisodePushEnabled,
            UserReleaseNotificationType.NewSeason or UserReleaseNotificationType.SeasonDateAnnounced =>
                preference.SeasonPushEnabled,
            UserReleaseNotificationType.MovieReleased or UserReleaseNotificationType.MovieInTheaters =>
                preference.MovieReleasePushEnabled,
            UserReleaseNotificationType.MovieDigital => preference.DigitalReleasePushEnabled,
            UserReleaseNotificationType.Trailer => preference.TrailerPushEnabled,
            UserReleaseNotificationType.ReleaseDateChanged => preference.DateChangePushEnabled,
            _ => true
        };
    }

}
