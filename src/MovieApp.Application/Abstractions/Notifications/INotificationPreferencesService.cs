namespace MovieApp.Application.Abstractions.Notifications;

public sealed record NotificationPreferencesResult(
    bool MessagePushEnabled,
    bool ReleasePushEnabled,
    bool WeeklyDigestPushEnabled = true);

public interface INotificationPreferencesService
{
    Task<NotificationPreferencesResult> GetAsync(CancellationToken cancellationToken = default);

    /// <param name="weeklyDigestPushEnabled">
    /// Null keeps the stored value, so an older app that does not know the switch never resets it.
    /// </param>
    Task<NotificationPreferencesResult> UpdateAsync(
        bool messagePushEnabled,
        bool releasePushEnabled,
        bool? weeklyDigestPushEnabled = null,
        CancellationToken cancellationToken = default);
}
