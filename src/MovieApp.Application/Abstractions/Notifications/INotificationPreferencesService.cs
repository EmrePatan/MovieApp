using System.ComponentModel.DataAnnotations;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Notifications;

public sealed record NotificationPreferencesResult(
    bool MessagePushEnabled,
    bool ReleasePushEnabled,
    bool WeeklyDigestPushEnabled = true,
    bool EpisodePushEnabled = true,
    bool SeasonPushEnabled = true,
    bool MovieReleasePushEnabled = true,
    bool DigitalReleasePushEnabled = true,
    bool TrailerPushEnabled = true,
    bool DateChangePushEnabled = true,
    bool QuietHoursEnabled = false,
    int QuietHoursStartMinute = UserNotificationPreference.DefaultQuietHoursStartMinute,
    int QuietHoursEndMinute = UserNotificationPreference.DefaultQuietHoursEndMinute);

/// <summary>Null keeps the stored value, so an older app that does not know a switch never resets it.</summary>
public sealed record NotificationPreferencesUpdate(
    bool MessagePushEnabled,
    bool ReleasePushEnabled,
    bool? WeeklyDigestPushEnabled = null,
    bool? EpisodePushEnabled = null,
    bool? SeasonPushEnabled = null,
    bool? MovieReleasePushEnabled = null,
    bool? DigitalReleasePushEnabled = null,
    bool? TrailerPushEnabled = null,
    bool? DateChangePushEnabled = null,
    bool? QuietHoursEnabled = null,
    [Range(0, 1439)] int? QuietHoursStartMinute = null,
    [Range(0, 1439)] int? QuietHoursEndMinute = null);

public sealed record ReleaseRegionUpdate([Required, RegularExpression("^[A-Za-z]{2}$")] string Region);

public interface INotificationPreferencesService
{
    Task SetReleaseRegionAsync(string region, CancellationToken cancellationToken = default);

    Task<NotificationPreferencesResult> GetAsync(CancellationToken cancellationToken = default);

    Task<NotificationPreferencesResult> UpdateAsync(
        NotificationPreferencesUpdate update,
        CancellationToken cancellationToken = default);
}
