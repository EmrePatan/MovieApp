using MovieApp.Application.Services.WeeklyDigest;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Services.PushNotifications;

/// <summary>
/// The quiet window the user switched on. It covers every push. A device that reports no time zone
/// is never quiet, because there is no way to tell what time it is there.
/// </summary>
public static class PushQuietHours
{
    /// <summary>When the window the device is in ends, or null when a push may go out now.</summary>
    public static DateTime? EndsAt(DateTime utcNow, string? timeZoneId, UserNotificationPreference? preference)
    {
        if (preference is not { QuietHoursEnabled: true }
            || !WeeklyDigestSchedule.TryGetZone(timeZoneId, out var zone))
        {
            return null;
        }

        var start = preference.QuietHoursStartMinute;
        var end = preference.QuietHoursEndMinute;
        var local = WeeklyDigestSchedule.ToLocal(utcNow, zone);
        var now = (local.Hour * 60) + local.Minute;
        var quiet = start < end
            ? now >= start && now < end
            // The window crosses midnight. Equal times mean an empty window, not a whole day.
            : start > end && (now >= start || now < end);
        if (!quiet)
        {
            return null;
        }

        var day = now >= end ? local.Date.AddDays(1) : local.Date;
        var endsAt = DateTime.SpecifyKind(day.AddMinutes(end), DateTimeKind.Unspecified);

        // A clock change can skip an hour. The end time then does not exist, an hour later does.
        if (zone.IsInvalidTime(endsAt))
        {
            endsAt = endsAt.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(endsAt, zone);
    }

    public static bool IsQuiet(DateTime utcNow, string? timeZoneId, UserNotificationPreference? preference) =>
        EndsAt(utcNow, timeZoneId, preference) is not null;
}
