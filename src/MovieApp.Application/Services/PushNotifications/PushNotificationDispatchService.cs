using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.PushNotifications;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.PushNotifications;
using MovieApp.Application.Services.WeeklyDigest;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.PushNotifications;

public sealed class PushNotificationDispatchService(
    IPushNotificationDeliveryRepository deliveryRepository,
    IExpoPushClient expoPushClient,
    IOptions<PushNotificationsOptions> options) : IPushNotificationDispatchService
{
    private const string DeviceOwnershipMismatchCode = "DeviceOwnershipMismatch";
    private const string DeviceInactiveCode = "DeviceInactive";
    private const string DigestExpiredCode = "DigestExpired";
    private const string DigestQuietHoursCode = "DigestQuietHours";
    private const string DigestInvalidCode = "DigestInvalid";

    public async Task<PushNotificationDispatchResult> DispatchDueAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return new PushNotificationDispatchResult(0, 0, 0, 0, 0);
        }

        var utcNow = DateTime.UtcNow;
        var claimToken = Guid.NewGuid();
        var claimUntilUtc = utcNow.AddMinutes(settings.ClaimLeaseMinutes);

        var claimedDeliveries = await deliveryRepository.ClaimDueDeliveriesAsync(
            settings.DispatchBatchSize,
            utcNow,
            claimUntilUtc,
            claimToken,
            cancellationToken);

        if (claimedDeliveries.Count == 0)
        {
            return new PushNotificationDispatchResult(0, 0, 0, 0, 0);
        }

        var messages = new List<PushNotificationMessage>();
        var skipped = 0;
        var permanentFailures = 0;
        var notificationIds = new HashSet<Guid>();
        var releaseDeliveries = new List<PushNotificationDelivery>();
        var preferences = await deliveryRepository.GetPreferencesAsync(
            claimedDeliveries.Select(delivery => delivery.UserReleaseNotification.UserId).Distinct().ToList(),
            cancellationToken);

        foreach (var delivery in claimedDeliveries)
        {
            notificationIds.Add(delivery.UserReleaseNotificationId);

            if (!delivery.PushDevice.IsActive)
            {
                MarkPermanentFailure(delivery, DeviceInactiveCode, "Push device is inactive.", utcNow);
                permanentFailures++;
                skipped++;
                continue;
            }

            if (delivery.UserReleaseNotification.UserId != delivery.PushDevice.UserId)
            {
                MarkPermanentFailure(
                    delivery,
                    DeviceOwnershipMismatchCode,
                    "Push device ownership no longer matches notification user.",
                    utcNow);
                permanentFailures++;
                skipped++;
                continue;
            }

            var preference = preferences.GetValueOrDefault(delivery.UserReleaseNotification.UserId);
            if (PushQuietHours.EndsAt(utcNow, delivery.PushDevice.TimeZone, preference) is { } quietEnd)
            {
                Defer(delivery, quietEnd, utcNow);
                skipped++;
                continue;
            }

            if (delivery.UserReleaseNotification.NotificationType == UserReleaseNotificationType.WeeklyDigest)
            {
                if (TryGetDigestSkipReason(delivery, utcNow) is { } digestSkip)
                {
                    MarkPermanentFailure(delivery, digestSkip.Code, digestSkip.Message, utcNow);
                    permanentFailures++;
                    skipped++;
                    continue;
                }

                messages.Add(Compose(delivery));
                continue;
            }

            releaseDeliveries.Add(delivery);
        }

        // Deliveries that ride along inside another message and share its outcome.
        var merged = new Dictionary<Guid, List<PushNotificationDelivery>>();
        var capped = await ApplyDailyCapAsync(releaseDeliveries, utcNow, cancellationToken);
        permanentFailures += capped;
        skipped += capped;

        // One title, one buzz: everything about it that is due for a device goes out as one message.
        foreach (var group in releaseDeliveries
                     .Where(delivery => delivery.Status != PushNotificationDeliveryStatus.PermanentFailure)
                     .GroupBy(delivery => (
                         delivery.PushDeviceId,
                         delivery.UserReleaseNotification.TvShowId,
                         delivery.UserReleaseNotification.MovieId)))
        {
            var ordered = group
                .OrderBy(delivery => PushNoisePolicy.IsLowPriority(delivery.UserReleaseNotification.NotificationType))
                .ThenBy(delivery => delivery.CreatedAtUtc)
                .ToList();
            var primary = ordered[0];
            var message = Compose(primary);
            if (ordered.Count > 1)
            {
                message = message with
                {
                    Body = string.Join(" · ", ordered.Select(delivery => Compose(delivery).Body).Distinct())
                };
                merged[primary.Id] = ordered.Skip(1).ToList();
            }

            messages.Add(message);
        }

        var sent = 0;
        var retryableFailures = 0;

        if (messages.Count > 0)
        {
            var sendResults = await expoPushClient.SendAsync(messages, cancellationToken);
            if (sendResults.Count != messages.Count)
            {
                throw new InvalidOperationException(
                    "Expo push send response count does not match requested message count.");
            }

            var resultsByDeliveryId = sendResults.ToDictionary(result => result.DeliveryId);
            var deliveriesById = claimedDeliveries.ToDictionary(delivery => delivery.Id);

            foreach (var message in messages)
            {
                if (!resultsByDeliveryId.TryGetValue(message.DeliveryId, out var result))
                {
                    throw new InvalidOperationException(
                        $"Expo push send response missing delivery {message.DeliveryId}.");
                }

                if (!deliveriesById.TryGetValue(message.DeliveryId, out var delivery))
                {
                    throw new InvalidOperationException(
                        $"Claimed push delivery {message.DeliveryId} was not found.");
                }
                ApplySendResult(delivery, result, settings.MaxAttempts, utcNow);
                foreach (var passenger in merged.GetValueOrDefault(delivery.Id) ?? [])
                {
                    ApplySendResult(passenger, result, settings.MaxAttempts, utcNow);
                    // Only the carrier holds the ticket, so one receipt is checked once.
                    passenger.ExpoTicketId = null;
                }

                if (result.IsSuccess)
                {
                    sent++;
                }
                else if (result.IsPermanentFailure)
                {
                    permanentFailures++;
                    if (ExpoPushErrorClassifier.IsPermanentDeviceError(result.ErrorCode))
                    {
                        delivery.PushDevice.IsActive = false;
                        delivery.PushDevice.UpdatedAtUtc = utcNow;
                    }
                }
                else if (result.IsRetryableFailure)
                {
                    retryableFailures++;
                }
            }
        }

        await deliveryRepository.SaveDeliveryUpdatesAsync(claimedDeliveries, cancellationToken);
        await deliveryRepository.UpdateNotificationStatusesAsync(notificationIds, utcNow, cancellationToken);

        return new PushNotificationDispatchResult(
            claimedDeliveries.Count,
            sent,
            skipped,
            retryableFailures,
            permanentFailures);
    }

    private static PushNotificationMessage Compose(PushNotificationDelivery delivery) =>
        PushNotificationMessageComposer.Compose(
            delivery,
            delivery.UserReleaseNotification.NotificationEvents.Count);

    /// <summary>
    /// Holds back low-priority news past the daily cap. The inbox still has it. News about a title that
    /// already gets a push in this batch rides along free.
    /// </summary>
    private async Task<int> ApplyDailyCapAsync(
        IReadOnlyList<PushNotificationDelivery> deliveries,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var lowPriority = deliveries
            .Where(delivery => PushNoisePolicy.IsLowPriority(delivery.UserReleaseNotification.NotificationType))
            .OrderBy(delivery => delivery.CreatedAtUtc)
            .ToList();
        if (lowPriority.Count == 0)
        {
            return 0;
        }

        var alreadySent = await deliveryRepository.GetSentLowPriorityNotificationsAsync(
            lowPriority.Select(delivery => delivery.UserReleaseNotification.UserId).Distinct().ToList(),
            utcNow - PushNoisePolicy.DailyCapWindow,
            cancellationToken);
        var countedByUser = alreadySent
            .GroupBy(row => row.UserId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.NotificationId).ToHashSet());

        var capped = 0;
        foreach (var delivery in lowPriority)
        {
            var notification = delivery.UserReleaseNotification;
            var ridesAlong = deliveries.Any(other =>
                other.PushDeviceId == delivery.PushDeviceId
                && other.UserReleaseNotification.TvShowId == notification.TvShowId
                && other.UserReleaseNotification.MovieId == notification.MovieId
                && !PushNoisePolicy.IsLowPriority(other.UserReleaseNotification.NotificationType));
            if (ridesAlong)
            {
                continue;
            }

            if (!countedByUser.TryGetValue(notification.UserId, out var counted))
            {
                countedByUser[notification.UserId] = counted = [];
            }

            // The same notification on a second device is not a second alert.
            if (counted.Contains(notification.Id))
            {
                continue;
            }

            if (counted.Count >= PushNoisePolicy.LowPriorityDailyCap)
            {
                MarkPermanentFailure(
                    delivery,
                    PushNoisePolicy.DailyCapCode,
                    "Daily limit for low-priority alerts reached.",
                    utcNow);
                capped++;
                continue;
            }

            counted.Add(notification.Id);
        }

        return capped;
    }

    private static void Defer(PushNotificationDelivery delivery, DateTime untilUtc, DateTime utcNow)
    {
        delivery.NextAttemptAtUtc = untilUtc;
        delivery.ClaimedUntilUtc = null;
        delivery.ClaimToken = null;
        delivery.UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// The recap is only worth sending soon after it was made and while the user is awake. Retries that
    /// drift past either limit end here instead of buzzing a phone at night or showing last week's news.
    /// </summary>
    private static (string Code, string Message)? TryGetDigestSkipReason(
        PushNotificationDelivery delivery,
        DateTime utcNow)
    {
        if (utcNow - delivery.UserReleaseNotification.CreatedAtUtc > WeeklyDigestSchedule.MaxAge)
        {
            return (DigestExpiredCode, "Weekly digest is too old to send.");
        }

        if (!WeeklyDigestSchedule.TryGetZone(delivery.PushDevice.TimeZone, out var zone)
            || WeeklyDigestSchedule.IsQuietHours(utcNow, zone))
        {
            return (DigestQuietHoursCode, "Weekly digest is not sent outside the user's waking hours.");
        }

        if (WeeklyDigestPayload.TryParse(delivery.UserReleaseNotification.Body) is not { HasContent: true })
        {
            return (DigestInvalidCode, "Weekly digest has no readable content.");
        }

        return null;
    }

    private static void ApplySendResult(
        PushNotificationDelivery delivery,
        ExpoPushSendResult result,
        int maxAttempts,
        DateTime utcNow)
    {
        delivery.AttemptCount++;
        delivery.UpdatedAtUtc = utcNow;
        delivery.ClaimedUntilUtc = null;
        delivery.ClaimToken = null;
        delivery.LastErrorCode = result.ErrorCode;
        delivery.LastErrorMessage = result.ErrorMessage;

        if (result.IsSuccess)
        {
            delivery.Status = PushNotificationDeliveryStatus.Sent;
            delivery.ExpoTicketId = result.TicketId;
            delivery.SentAtUtc = utcNow;
            delivery.NextAttemptAtUtc = null;
            return;
        }

        delivery.ExpoTicketId = null;
        delivery.SentAtUtc = null;

        if (result.IsPermanentFailure ||
            PushNotificationRetryPolicy.HasExceededMaxAttempts(delivery.AttemptCount, maxAttempts))
        {
            delivery.Status = PushNotificationDeliveryStatus.PermanentFailure;
            delivery.NextAttemptAtUtc = null;
            return;
        }

        delivery.Status = PushNotificationDeliveryStatus.RetryableFailure;
        delivery.NextAttemptAtUtc = PushNotificationRetryPolicy.CalculateNextAttemptUtc(
            delivery.AttemptCount,
            utcNow,
            maxAttempts);
    }

    private static void MarkPermanentFailure(
        PushNotificationDelivery delivery,
        string errorCode,
        string errorMessage,
        DateTime utcNow)
    {
        delivery.Status = PushNotificationDeliveryStatus.PermanentFailure;
        delivery.LastErrorCode = errorCode;
        delivery.LastErrorMessage = errorMessage;
        delivery.NextAttemptAtUtc = null;
        delivery.ClaimedUntilUtc = null;
        delivery.ClaimToken = null;
        delivery.UpdatedAtUtc = utcNow;
    }
}
