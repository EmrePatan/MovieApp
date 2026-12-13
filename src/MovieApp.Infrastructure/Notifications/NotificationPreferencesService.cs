using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Notifications;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Application.Validation;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Notifications;

public sealed class NotificationPreferencesService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IOptions<ReleaseRegionOptions> releaseRegionOptions) : INotificationPreferencesService
{
    public async Task SetReleaseRegionAsync(string region, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var normalized = WatchProviderRegionValidator.Normalize(region);
        var user = await dbContext.Users.FirstOrDefaultAsync(item => item.Id == userId, cancellationToken)
            ?? throw new AuthenticationException("Authentication is required.");
        if (user.ReleaseRegion == normalized)
        {
            return;
        }

        var current = user.ReleaseRegion
            ?? WatchProviderRegionValidator.Normalize(releaseRegionOptions.Value.DefaultRegion);
        if (current != normalized)
        {
            user.ReleaseRegionChangedAtUtc = DateTime.UtcNow;
        }

        user.ReleaseRegion = normalized;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<NotificationPreferencesResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var preference = await dbContext.UserNotificationPreferences.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        return preference is null
            ? new NotificationPreferencesResult(true, true)
            : ToResult(preference);
    }

    public async Task<NotificationPreferencesResult> UpdateAsync(
        NotificationPreferencesUpdate update,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var preference = await dbContext.UserNotificationPreferences
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var allowedBefore = AllowedTypes(preference);
        var quietBefore = Quiet(preference);
        if (preference is null)
        {
            preference = new UserNotificationPreference { UserId = userId };
            dbContext.UserNotificationPreferences.Add(preference);
        }

        preference.MessagePushEnabled = update.MessagePushEnabled;
        preference.ReleasePushEnabled = update.ReleasePushEnabled;
        preference.WeeklyDigestPushEnabled = update.WeeklyDigestPushEnabled ?? preference.WeeklyDigestPushEnabled;
        preference.EpisodePushEnabled = update.EpisodePushEnabled ?? preference.EpisodePushEnabled;
        preference.SeasonPushEnabled = update.SeasonPushEnabled ?? preference.SeasonPushEnabled;
        preference.MovieReleasePushEnabled = update.MovieReleasePushEnabled ?? preference.MovieReleasePushEnabled;
        preference.DigitalReleasePushEnabled =
            update.DigitalReleasePushEnabled ?? preference.DigitalReleasePushEnabled;
        preference.TrailerPushEnabled = update.TrailerPushEnabled ?? preference.TrailerPushEnabled;
        preference.DateChangePushEnabled = update.DateChangePushEnabled ?? preference.DateChangePushEnabled;

        preference.QuietHoursEnabled = update.QuietHoursEnabled ?? preference.QuietHoursEnabled;
        preference.QuietHoursStartMinute = update.QuietHoursStartMinute ?? preference.QuietHoursStartMinute;
        preference.QuietHoursEndMinute = update.QuietHoursEndMinute ?? preference.QuietHoursEndMinute;

        var utcNow = DateTime.UtcNow;
        preference.UpdatedAtUtc = utcNow;

        // These run before the switches are saved: preparation still sees the old state while they work.
        var allowedAfter = AllowedTypes(preference);
        await SuppressWhatPiledUpAsync(userId, allowedAfter.Except(allowedBefore).ToList(), utcNow, cancellationToken);
        await DropWaitingDeliveriesAsync(userId, allowedBefore.Except(allowedAfter).ToList(), utcNow, cancellationToken);
        if (Quiet(preference) != quietBefore)
        {
            await ReleaseDeferredDeliveriesAsync(userId, utcNow, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResult(preference);
    }

    private static List<UserReleaseNotificationType> AllowedTypes(UserNotificationPreference? preference) =>
        Enum.GetValues<UserReleaseNotificationType>()
            .Where(type => PushNoisePolicy.IsAllowed(type, preference))
            .ToList();

    private static (bool Enabled, int Start, int End) Quiet(UserNotificationPreference? preference)
    {
        var current = preference ?? new UserNotificationPreference();
        return (current.QuietHoursEnabled, current.QuietHoursStartMinute, current.QuietHoursEndMinute);
    }

    /// <summary>Switching a type on is about what comes next, not about what was missed.</summary>
    private async Task SuppressWhatPiledUpAsync(
        Guid userId,
        List<UserReleaseNotificationType> types,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (types.Count == 0)
        {
            return;
        }

        await dbContext.UserReleaseNotifications
            .Where(notification => notification.UserId == userId
                && types.Contains(notification.NotificationType)
                && notification.PushSuppressedAtUtc == null
                && !dbContext.PushNotificationDeliveries.Any(
                    delivery => delivery.UserReleaseNotificationId == notification.Id))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(notification => notification.PushSuppressedAtUtc, utcNow),
                cancellationToken);
    }

    private async Task DropWaitingDeliveriesAsync(
        Guid userId,
        List<UserReleaseNotificationType> types,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (types.Count == 0)
        {
            return;
        }

        await dbContext.PushNotificationDeliveries
            .Where(delivery => delivery.UserReleaseNotification.UserId == userId
                && types.Contains(delivery.UserReleaseNotification.NotificationType)
                && (delivery.Status == PushNotificationDeliveryStatus.Pending
                    || delivery.Status == PushNotificationDeliveryStatus.RetryableFailure))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(delivery => delivery.Status, PushNotificationDeliveryStatus.PermanentFailure)
                    .SetProperty(delivery => delivery.LastErrorCode, PushNoisePolicy.SwitchedOffCode)
                    .SetProperty(delivery => delivery.NextAttemptAtUtc, (DateTime?)null)
                    .SetProperty(delivery => delivery.UpdatedAtUtc, utcNow),
                cancellationToken);
    }

    /// <summary>Deliveries waiting for the old window to end are looked at again under the new one.</summary>
    private async Task ReleaseDeferredDeliveriesAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken) =>
        await dbContext.PushNotificationDeliveries
            .Where(delivery => delivery.UserReleaseNotification.UserId == userId
                && delivery.Status == PushNotificationDeliveryStatus.Pending
                && delivery.NextAttemptAtUtc != null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(delivery => delivery.NextAttemptAtUtc, (DateTime?)null)
                    .SetProperty(delivery => delivery.UpdatedAtUtc, utcNow),
                cancellationToken);

    private static NotificationPreferencesResult ToResult(UserNotificationPreference preference) =>
        new(
            preference.MessagePushEnabled,
            preference.ReleasePushEnabled,
            preference.WeeklyDigestPushEnabled,
            preference.EpisodePushEnabled,
            preference.SeasonPushEnabled,
            preference.MovieReleasePushEnabled,
            preference.DigitalReleasePushEnabled,
            preference.TrailerPushEnabled,
            preference.DateChangePushEnabled,
            preference.QuietHoursEnabled,
            preference.QuietHoursStartMinute,
            preference.QuietHoursEndMinute);

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
