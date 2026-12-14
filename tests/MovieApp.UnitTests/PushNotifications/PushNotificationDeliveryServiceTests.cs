using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.PushNotifications;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.PushNotifications;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.UnitTests.PushNotifications;

public sealed class PushNotificationDeliveryServiceTests
{
    private static readonly DateTime UtcNow = new(2026, 9, 14, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Preparation_CreatesOneDeliveryPerActiveDevice()
    {
        var repository = new FakeDeliveryRepository { CreatedCount = 2 };
        var service = new PushNotificationDeliveryPreparationService(repository);

        var result = await service.PrepareAsync([Guid.NewGuid(), Guid.NewGuid()]);

        Assert.Equal(2, result.NotificationsProcessed);
        Assert.Equal(2, result.DeliveriesCreated);
    }

    [Fact]
    public async Task Preparation_IsIdempotentWhenRepositoryReturnsZero()
    {
        var repository = new FakeDeliveryRepository { CreatedCount = 0 };
        var service = new PushNotificationDeliveryPreparationService(repository);

        var notificationId = Guid.NewGuid();
        await service.PrepareAsync([notificationId]);
        var second = await service.PrepareAsync([notificationId]);

        Assert.Equal(0, second.DeliveriesCreated);
        Assert.Equal(2, repository.CreateCalls);
    }

    [Fact]
    public async Task Preparation_WithZeroDevices_IsNotAnError()
    {
        var repository = new FakeDeliveryRepository { CreatedCount = 0 };
        var service = new PushNotificationDeliveryPreparationService(repository);

        var result = await service.PrepareAsync([Guid.NewGuid()]);

        Assert.Equal(1, result.NotificationsProcessed);
        Assert.Equal(0, result.DeliveriesCreated);
    }

    [Fact]
    public async Task Dispatch_TicketSuccess_MarksSentNotDelivered()
    {
        var delivery = CreateDelivery();
        var repository = new FakeDeliveryRepository
        {
            ClaimedDeliveries = [delivery]
        };
        var expo = new FakeExpoPushClient
        {
            SendResults =
            [
                new ExpoPushSendResult(delivery.Id, true, "ticket-1", null, null, false, false)
            ]
        };

        var service = CreateDispatchService(repository, expo);
        var result = await service.DispatchDueAsync();

        Assert.Equal(1, result.SentCount);
        Assert.Equal(PushNotificationDeliveryStatus.Sent, delivery.Status);
        Assert.Equal("ticket-1", delivery.ExpoTicketId);
        Assert.Null(delivery.DeliveredAtUtc);
        Assert.Equal(1, delivery.AttemptCount);
    }

    [Fact]
    public async Task Dispatch_InvalidToken_MarksPermanentFailureAndDeactivatesDevice()
    {
        var delivery = CreateDelivery();
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            SendResults =
            [
                new ExpoPushSendResult(
                    delivery.Id,
                    false,
                    null,
                    "DeviceNotRegistered",
                    "Device not registered",
                    true,
                    false)
            ]
        };

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
        Assert.False(delivery.PushDevice.IsActive);
    }

    [Fact]
    public async Task Dispatch_TransientError_SchedulesRetry()
    {
        var delivery = CreateDelivery();
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            SendResults =
            [
                new ExpoPushSendResult(
                    delivery.Id,
                    false,
                    null,
                    "ProviderError",
                    "Temporary",
                    false,
                    true)
            ]
        };

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Equal(PushNotificationDeliveryStatus.RetryableFailure, delivery.Status);
        Assert.NotNull(delivery.NextAttemptAtUtc);
        Assert.Equal(1, delivery.AttemptCount);
    }

    [Fact]
    public async Task Dispatch_MaxAttempts_MarksPermanentFailure()
    {
        var delivery = CreateDelivery();
        delivery.AttemptCount = 4;
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            SendResults =
            [
                new ExpoPushSendResult(
                    delivery.Id,
                    false,
                    null,
                    "ProviderError",
                    "Temporary",
                    false,
                    true)
            ]
        };

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
        Assert.Equal(5, delivery.AttemptCount);
        Assert.Null(delivery.NextAttemptAtUtc);
    }

    [Fact]
    public async Task Dispatch_OwnershipMismatch_DoesNotSend()
    {
        var delivery = CreateDelivery();
        delivery.PushDevice.UserId = Guid.NewGuid();
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient();

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Empty(expo.SentMessages);
        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
        Assert.Equal("DeviceOwnershipMismatch", delivery.LastErrorCode);
    }

    [Fact]
    public async Task Dispatch_InactiveDevice_IsExcluded()
    {
        var delivery = CreateDelivery();
        delivery.PushDevice.IsActive = false;
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient();

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Empty(expo.SentMessages);
        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
    }

    [Fact]
    public async Task Dispatch_MalformedExpoResponse_ThrowsWithoutMarkingSent()
    {
        var delivery = CreateDelivery();
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient { ThrowOnSend = true, SendResults = [] };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateDispatchService(repository, expo).DispatchDueAsync());

        Assert.Equal(PushNotificationDeliveryStatus.Pending, delivery.Status);
    }

    [Fact]
    public async Task Dispatch_WhenDisabled_DoesNotCallExpo()
    {
        var delivery = CreateDelivery();
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [delivery] };
        var expo = new FakeExpoPushClient();

        await CreateDispatchService(repository, expo, enabled: false).DispatchDueAsync();

        Assert.Empty(expo.SentMessages);
        Assert.Equal(0, repository.ClaimCalls);
    }

    [Fact]
    public async Task Receipt_Success_MarksDelivered()
    {
        var delivery = CreateDelivery();
        delivery.Status = PushNotificationDeliveryStatus.Sent;
        delivery.ExpoTicketId = "ticket-1";
        var repository = new FakeDeliveryRepository { SentDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            ReceiptResults = [new ExpoPushReceiptResult("ticket-1", true, null, null, false, false)]
        };

        await CreateReceiptService(repository, expo).ProcessReceiptsAsync();

        Assert.Equal(PushNotificationDeliveryStatus.Delivered, delivery.Status);
        Assert.NotNull(delivery.DeliveredAtUtc);
    }

    [Fact]
    public async Task Receipt_TransientError_SchedulesRetryWithoutDuplicatingDelivery()
    {
        var delivery = CreateDelivery();
        delivery.Status = PushNotificationDeliveryStatus.Sent;
        delivery.ExpoTicketId = "ticket-1";
        var repository = new FakeDeliveryRepository { SentDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            ReceiptResults =
            [
                new ExpoPushReceiptResult(
                    "ticket-1",
                    false,
                    "ProviderError",
                    "Temporary",
                    false,
                    true)
            ]
        };

        await CreateReceiptService(repository, expo).ProcessReceiptsAsync();

        Assert.Equal(PushNotificationDeliveryStatus.RetryableFailure, delivery.Status);
        Assert.Null(delivery.ExpoTicketId);
        Assert.NotNull(delivery.NextAttemptAtUtc);
        Assert.Equal(1, delivery.AttemptCount);
    }

    [Fact]
    public async Task Receipt_DeviceNotRegistered_DeactivatesDevice()
    {
        var delivery = CreateDelivery();
        delivery.Status = PushNotificationDeliveryStatus.Sent;
        delivery.ExpoTicketId = "ticket-1";
        var repository = new FakeDeliveryRepository { SentDeliveries = [delivery] };
        var expo = new FakeExpoPushClient
        {
            ReceiptResults =
            [
                new ExpoPushReceiptResult(
                    "ticket-1",
                    false,
                    "DeviceNotRegistered",
                    "Unregistered",
                    true,
                    false)
            ]
        };

        await CreateReceiptService(repository, expo).ProcessReceiptsAsync();

        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
        Assert.False(delivery.PushDevice.IsActive);
    }

    [Fact]
    public async Task Dispatch_SameTitleSameDevice_SendsOneMergedMessage()
    {
        var first = CreateDelivery();
        var second = CreateDelivery();
        second.PushDeviceId = first.PushDeviceId;
        second.PushDevice = first.PushDevice;
        second.UserReleaseNotification.UserId = first.PushDevice.UserId;
        second.UserReleaseNotification.TvShowId = first.UserReleaseNotification.TvShowId;
        second.UserReleaseNotification.NotificationType = UserReleaseNotificationType.Trailer;
        second.UserReleaseNotification.Body = "New trailer";
        var repository = new FakeDeliveryRepository { ClaimedDeliveries = [second, first] };
        var expo = new FakeExpoPushClient
        {
            SendResults = [new ExpoPushSendResult(first.Id, true, "ticket-1", null, null, false, false)]
        };

        var result = await CreateDispatchService(repository, expo).DispatchDueAsync();

        var message = Assert.Single(expo.SentMessages);
        Assert.Equal("1 new episode · New trailer", message.Body);
        Assert.Equal(1, result.SentCount);
        Assert.Equal(PushNotificationDeliveryStatus.Sent, second.Status);
        Assert.Equal("ticket-1", first.ExpoTicketId);
        Assert.Null(second.ExpoTicketId);
    }

    [Fact]
    public async Task Dispatch_LowPriorityPastDailyCap_IsHeldBack()
    {
        var delivery = CreateDelivery();
        delivery.UserReleaseNotification.NotificationType = UserReleaseNotificationType.Trailer;
        var userId = delivery.UserReleaseNotification.UserId;
        var repository = new FakeDeliveryRepository
        {
            ClaimedDeliveries = [delivery],
            SentLowPriority = [(userId, Guid.NewGuid()), (userId, Guid.NewGuid())]
        };
        var expo = new FakeExpoPushClient();

        await CreateDispatchService(repository, expo).DispatchDueAsync();

        Assert.Empty(expo.SentMessages);
        Assert.Equal(PushNoisePolicy.DailyCapCode, delivery.LastErrorCode);
        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
    }

    [Theory]
    // 22:00 to 09:00 in Istanbul (UTC+3).
    [InlineData(1320, 540, "2026-09-14T00:30:00Z", "2026-09-14T06:00:00Z")]
    [InlineData(1320, 540, "2026-09-14T20:00:00Z", "2026-09-15T06:00:00Z")]
    [InlineData(1320, 540, "2026-09-14T12:00:00Z", null)]
    // A window inside one day: 13:00 to 14:30.
    [InlineData(780, 870, "2026-09-14T10:15:00Z", "2026-09-14T11:30:00Z")]
    [InlineData(780, 870, "2026-09-14T11:30:00Z", null)]
    // Equal times are an empty window.
    [InlineData(600, 600, "2026-09-14T07:00:00Z", null)]
    public void QuietHours_FollowTheUsersWindowOnTheDevicesClock(int start, int end, string now, string? expected)
    {
        var preference = new UserNotificationPreference
        {
            QuietHoursEnabled = true,
            QuietHoursStartMinute = start,
            QuietHoursEndMinute = end
        };

        var endsAt = PushQuietHours.EndsAt(Utc(now), "Europe/Istanbul", preference);

        Assert.Equal(expected is null ? null : Utc(expected), endsAt);
    }

    [Fact]
    public void QuietHours_AreOffUnlessSwitchedOnAndTheZoneIsKnown()
    {
        var night = Utc("2026-09-14T00:30:00Z");
        var on = new UserNotificationPreference { QuietHoursEnabled = true };

        Assert.Null(PushQuietHours.EndsAt(night, "Europe/Istanbul", null));
        Assert.Null(PushQuietHours.EndsAt(night, "Europe/Istanbul", new UserNotificationPreference()));
        Assert.Null(PushQuietHours.EndsAt(night, null, on));
        Assert.NotNull(PushQuietHours.EndsAt(night, "Europe/Istanbul", on));
    }

    [Fact]
    public void IsAllowed_FollowsMasterAndTypeSwitch()
    {
        var preference = new UserNotificationPreference { TrailerPushEnabled = false };

        Assert.False(PushNoisePolicy.IsAllowed(UserReleaseNotificationType.Trailer, preference));
        Assert.True(PushNoisePolicy.IsAllowed(UserReleaseNotificationType.MovieDigital, preference));

        preference.ReleasePushEnabled = false;
        Assert.False(PushNoisePolicy.IsAllowed(UserReleaseNotificationType.MovieDigital, preference));
    }

    private static DateTime Utc(string value) =>
        DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;

    private static PushNotificationDispatchService CreateDispatchService(
        FakeDeliveryRepository repository,
        FakeExpoPushClient expo,
        bool enabled = true) =>
        new(repository, expo, Options.Create(new PushNotificationsOptions
        {
            Enabled = enabled,
            MaxAttempts = 5,
            DispatchBatchSize = 100
        }));

    private static PushNotificationReceiptService CreateReceiptService(
        FakeDeliveryRepository repository,
        FakeExpoPushClient expo) =>
        new(repository, expo, Options.Create(new PushNotificationsOptions
        {
            Enabled = true,
            MaxAttempts = 5,
            DispatchBatchSize = 100
        }));

    private static PushNotificationDelivery CreateDelivery()
    {
        var userId = Guid.NewGuid();
        return new PushNotificationDelivery
        {
            Id = Guid.NewGuid(),
            Status = PushNotificationDeliveryStatus.Pending,
            AttemptCount = 0,
            UserReleaseNotificationId = Guid.NewGuid(),
            PushDeviceId = Guid.NewGuid(),
            UserReleaseNotification = new UserReleaseNotification
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TvShowId = Guid.NewGuid(),
                NotificationType = UserReleaseNotificationType.NewEpisodes,
                Title = "Show",
                Body = "1 new episode",
                NotificationEvents = [new UserReleaseNotificationEvent()]
            },
            PushDevice = new PushDevice
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ExpoPushToken = "ExponentPushToken[abcdefghijklmnopqrstuvwxyz123456]",
                IsActive = true
            }
        };
    }

    private sealed class FakeDeliveryRepository : IPushNotificationDeliveryRepository
    {
        public Dictionary<Guid, UserNotificationPreference> Preferences { get; } = [];

        public Task<IReadOnlyDictionary<Guid, UserNotificationPreference>> GetPreferencesAsync(
            IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, UserNotificationPreference>>(Preferences);

        public int CreatedCount { get; init; }

        public int CreateCalls { get; private set; }

        public int ClaimCalls { get; private set; }

        public IReadOnlyList<PushNotificationDelivery> ClaimedDeliveries { get; init; } = [];

        public IReadOnlyList<PushNotificationDelivery> SentDeliveries { get; init; } = [];

        public Task<int> CreateMissingDeliveriesAsync(
            IReadOnlyCollection<Guid> userReleaseNotificationIds,
            DateTime utcNow,
            CancellationToken cancellationToken = default)
        {
            CreateCalls++;
            return Task.FromResult(CreatedCount);
        }

        public IReadOnlyList<(Guid UserId, Guid NotificationId)> SentLowPriority { get; init; } = [];

        public Task<IReadOnlyList<(Guid UserId, Guid NotificationId)>> GetSentLowPriorityNotificationsAsync(
            IReadOnlyCollection<Guid> userIds,
            DateTime sinceUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(SentLowPriority);

        public Task<IReadOnlyList<Guid>> GetNotificationIdsNeedingPreparationAsync(
            int batchSize,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<PushNotificationDelivery>> ClaimDueDeliveriesAsync(
            int batchSize,
            DateTime utcNow,
            DateTime claimUntilUtc,
            Guid claimToken,
            CancellationToken cancellationToken = default)
        {
            ClaimCalls++;
            foreach (var delivery in ClaimedDeliveries)
            {
                delivery.ClaimToken = claimToken;
            }

            return Task.FromResult(ClaimedDeliveries);
        }

        public Task<IReadOnlyList<PushNotificationDelivery>> GetSentDeliveriesForReceiptAsync(
            int batchSize,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(SentDeliveries);

        public Task SaveDeliveryUpdatesAsync(
            IReadOnlyCollection<PushNotificationDelivery> deliveries,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateNotificationStatusesAsync(
            IReadOnlyCollection<Guid> userReleaseNotificationIds,
            DateTime utcNow,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeExpoPushClient : IExpoPushClient
    {
        public bool ThrowOnSend { get; init; }

        public IReadOnlyList<ExpoPushSendResult> SendResults { get; init; } = [];

        public IReadOnlyList<ExpoPushReceiptResult> ReceiptResults { get; init; } = [];

        public List<PushNotificationMessage> SentMessages { get; } = [];

        public Task<IReadOnlyList<ExpoPushSendResult>> SendAsync(
            IReadOnlyList<PushNotificationMessage> messages,
            CancellationToken cancellationToken = default)
        {
            SentMessages.AddRange(messages);

            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Malformed Expo response.");
            }

            return Task.FromResult(SendResults);
        }

        public Task<IReadOnlyList<ExpoPushReceiptResult>> GetReceiptsAsync(
            IReadOnlyCollection<string> ticketIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ReceiptResults);
    }
}
