using System.Globalization;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.Notifications;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.ReleaseNotifications;

internal static class ReleaseNotificationContentBuilder
{
    public static (string Title, string Body) Build(
        string contentTitle,
        UserReleaseNotificationType notificationType,
        int eventCount,
        DateOnly releaseDate)
    {
        // These two sentences name a date, so the date is stored and the sentence is built when read.
        if (notificationType is UserReleaseNotificationType.ReleaseDateChanged
            or UserReleaseNotificationType.SeasonDateAnnounced)
        {
            return (contentTitle, releaseDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        var body = ReleaseNotificationBodyLocalization.LocalizeBody(
            notificationType,
            eventCount,
            ContentLocaleResolver.EnglishUnitedStates);

        return (contentTitle, body);
    }
}
