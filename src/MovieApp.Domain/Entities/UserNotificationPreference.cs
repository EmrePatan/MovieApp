namespace MovieApp.Domain.Entities;

/// <summary>
/// Per-user push opt-outs. A missing row means every category is enabled.
/// </summary>
public sealed class UserNotificationPreference
{
    public Guid UserId { get; set; }

    public bool MessagePushEnabled { get; set; } = true;

    public bool ReleasePushEnabled { get; set; } = true;

    public bool WeeklyDigestPushEnabled { get; set; } = true;

    // The switches below narrow ReleasePushEnabled, which stays the master switch.
    public bool EpisodePushEnabled { get; set; } = true;

    public bool SeasonPushEnabled { get; set; } = true;

    public bool MovieReleasePushEnabled { get; set; } = true;

    public bool DigitalReleasePushEnabled { get; set; } = true;

    public bool TrailerPushEnabled { get; set; } = true;

    public bool DateChangePushEnabled { get; set; } = true;

    public const int DefaultQuietHoursStartMinute = 22 * 60;

    public const int DefaultQuietHoursEndMinute = 9 * 60;

    /// <summary>While on, no push of any kind arrives between the two times, in the device's own time zone.</summary>
    public bool QuietHoursEnabled { get; set; }

    /// <summary>Minutes after local midnight.</summary>
    public int QuietHoursStartMinute { get; set; } = DefaultQuietHoursStartMinute;

    public int QuietHoursEndMinute { get; set; } = DefaultQuietHoursEndMinute;

    public DateTime UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;
}
