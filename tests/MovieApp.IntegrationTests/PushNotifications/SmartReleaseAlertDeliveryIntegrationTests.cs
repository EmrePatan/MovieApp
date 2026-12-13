using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Notifications;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Users;
using MovieApp.Infrastructure.Notifications;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.IntegrationTests.PushNotifications;

[Collection("PushNotificationDelivery")]
public sealed class SmartReleaseAlertDeliveryIntegrationTests(PushNotificationDeliveryFixture fixture)
{
    [Theory]
    [InlineData(UserReleaseNotificationType.NewEpisodes)]
    [InlineData(UserReleaseNotificationType.NewSeason)]
    [InlineData(UserReleaseNotificationType.SeasonDateAnnounced)]
    [InlineData(UserReleaseNotificationType.MovieReleased)]
    [InlineData(UserReleaseNotificationType.MovieInTheaters)]
    [InlineData(UserReleaseNotificationType.MovieDigital)]
    [InlineData(UserReleaseNotificationType.Trailer)]
    [InlineData(UserReleaseNotificationType.ReleaseDateChanged)]
    public async Task SwitchedOffTypeIsNotPickedForPreparation(UserReleaseNotificationType type)
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        var notificationId = await SeedNotificationAsync(userId, type);
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            context.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                UserId = userId,
                UpdatedAtUtc = DateTime.UtcNow,
                EpisodePushEnabled = type != UserReleaseNotificationType.NewEpisodes,
                SeasonPushEnabled = type is not (UserReleaseNotificationType.NewSeason
                    or UserReleaseNotificationType.SeasonDateAnnounced),
                MovieReleasePushEnabled = type is not (UserReleaseNotificationType.MovieReleased
                    or UserReleaseNotificationType.MovieInTheaters),
                DigitalReleasePushEnabled = type != UserReleaseNotificationType.MovieDigital,
                TrailerPushEnabled = type != UserReleaseNotificationType.Trailer,
                DateChangePushEnabled = type != UserReleaseNotificationType.ReleaseDateChanged
            });
            await context.SaveChangesAsync();
        }

        Assert.Empty(await NeedingPreparationAsync());

        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            await context.UserNotificationPreferences.ExecuteDeleteAsync();
        }

        Assert.Equal([notificationId], await NeedingPreparationAsync());
    }

    [Fact]
    public async Task DeferredDeliveryIsClaimedOnlyOnceItIsDue()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        var notificationId = await SeedNotificationAsync(userId, UserReleaseNotificationType.NewEpisodes);
        await PrepareAsync(notificationId);
        var due = DateTime.UtcNow.AddHours(3);

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        await context.PushNotificationDeliveries.ExecuteUpdateAsync(
            setters => setters.SetProperty(delivery => delivery.NextAttemptAtUtc, due));
        var repository = new PushNotificationDeliveryRepository(context);

        var early = await repository.ClaimDueDeliveriesAsync(
            10, due.AddMinutes(-1), due.AddMinutes(4), Guid.NewGuid());
        var onTime = await repository.ClaimDueDeliveriesAsync(
            10, due.AddMinutes(1), due.AddMinutes(6), Guid.NewGuid());

        Assert.Empty(early);
        Assert.Single(onTime);
    }

    [Fact]
    public async Task ThirdLowPriorityAlertOfTheDayIsHeldAcrossRuns()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();

        for (var index = 0; index < 3; index++)
        {
            var notificationId = await SeedNotificationAsync(userId, UserReleaseNotificationType.Trailer);
            await PrepareAsync(notificationId);
            await DispatchAsync();
        }

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var deliveries = await context.PushNotificationDeliveries.ToListAsync();
        Assert.Equal(2, deliveries.Count(delivery => delivery.Status == PushNotificationDeliveryStatus.Sent));
        var held = Assert.Single(deliveries, delivery => delivery.Status == PushNotificationDeliveryStatus.PermanentFailure);
        Assert.Equal(PushNoisePolicy.DailyCapCode, held.LastErrorCode);
        Assert.Equal(2, fixture.Factory.ExpoPushClient.SendCallCount);
    }

    [Fact]
    public async Task AlertsAboutOneTitleLeaveAsOneMessage()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        var tvShowId = await SeedShowAsync();
        var episodes = await SeedNotificationAsync(
            userId, UserReleaseNotificationType.NewEpisodes, tvShowId, "1 new episode");
        var trailer = await SeedNotificationAsync(
            userId, UserReleaseNotificationType.Trailer, tvShowId, "New trailer");
        await PrepareAsync(episodes, trailer);

        await DispatchAsync();
        await DispatchAsync();

        var message = Assert.Single(fixture.Factory.ExpoPushClient.LastSentMessages);
        Assert.Contains(" · ", message.Body);
        Assert.Equal(1, fixture.Factory.ExpoPushClient.SendCallCount);

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var deliveries = await context.PushNotificationDeliveries.ToListAsync();
        Assert.All(deliveries, delivery => Assert.Equal(PushNotificationDeliveryStatus.Sent, delivery.Status));
        Assert.Single(deliveries, delivery => delivery.ExpoTicketId != null);
    }

    [Fact]
    public async Task SwitchingBackOnDoesNotPushWhatPiledUp()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        await UpdatePreferencesAsync(userId, new NotificationPreferencesUpdate(true, false));
        var missed = await SeedNotificationAsync(userId, UserReleaseNotificationType.NewEpisodes);

        await UpdatePreferencesAsync(userId, new NotificationPreferencesUpdate(true, true));
        var next = await SeedNotificationAsync(userId, UserReleaseNotificationType.NewEpisodes);

        Assert.Equal([next], await NeedingPreparationAsync());
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        Assert.NotNull((await context.UserReleaseNotifications.SingleAsync(item => item.Id == missed)).PushSuppressedAtUtc);
    }

    [Fact]
    public async Task SwitchingOffDropsWhatWasWaitingToBeSent()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        await PrepareAsync(await SeedNotificationAsync(userId, UserReleaseNotificationType.Trailer));

        await UpdatePreferencesAsync(userId, new NotificationPreferencesUpdate(true, true, TrailerPushEnabled: false));
        await UpdatePreferencesAsync(userId, new NotificationPreferencesUpdate(true, true, TrailerPushEnabled: true));
        await DispatchAsync();

        Assert.Equal(0, fixture.Factory.ExpoPushClient.SendCallCount);
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        Assert.Equal(PushNoisePolicy.SwitchedOffCode, (await context.PushNotificationDeliveries.SingleAsync()).LastErrorCode);
    }

    [Fact]
    public async Task NewsOlderThanADayIsNeverPushed()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync();
        var old = await SeedNotificationAsync(userId, UserReleaseNotificationType.NewEpisodes);
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            var createdAt = DateTime.UtcNow - PushNoisePolicy.MaxPreparationAge - TimeSpan.FromMinutes(1);
            await context.UserReleaseNotifications.Where(item => item.Id == old)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.CreatedAtUtc, createdAt));
        }

        Assert.Empty(await NeedingPreparationAsync());
    }

    [Fact]
    public async Task QuietHoursHoldReleaseAlertsUntilTheyAreOver()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync("Etc/UTC");
        await UpdatePreferencesAsync(userId, QuietAroundNow(enabled: true));
        await PrepareAsync(await SeedNotificationAsync(userId, UserReleaseNotificationType.NewEpisodes));

        await DispatchAsync();

        Assert.Equal(0, fixture.Factory.ExpoPushClient.SendCallCount);
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            var held = await context.PushNotificationDeliveries.SingleAsync();
            Assert.Equal(PushNotificationDeliveryStatus.Pending, held.Status);
            Assert.True(held.NextAttemptAtUtc > DateTime.UtcNow);
        }

        await UpdatePreferencesAsync(userId, QuietAroundNow(enabled: false));
        await DispatchAsync();

        Assert.Equal(1, fixture.Factory.ExpoPushClient.SendCallCount);
    }

    [Fact]
    public async Task QuietHoursAlsoSilencePushesSentOnTheSpot()
    {
        await fixture.ResetAsync();
        var userId = await SeedUserWithDeviceAsync("Etc/UTC");
        var job = new LibraryImportJob { Id = Guid.NewGuid(), UserId = userId, Language = "en" };

        await UpdatePreferencesAsync(userId, QuietAroundNow(enabled: true));
        await NotifyImportAsync(job);
        Assert.Equal(0, fixture.Factory.ExpoPushClient.SendCallCount);

        await UpdatePreferencesAsync(userId, QuietAroundNow(enabled: false));
        await NotifyImportAsync(job);
        Assert.Equal(1, fixture.Factory.ExpoPushClient.SendCallCount);
    }

    private static NotificationPreferencesUpdate QuietAroundNow(bool enabled)
    {
        var now = (int)DateTime.UtcNow.TimeOfDay.TotalMinutes;
        return new NotificationPreferencesUpdate(
            true,
            true,
            QuietHoursEnabled: enabled,
            QuietHoursStartMinute: (now + 1440 - 60) % 1440,
            QuietHoursEndMinute: (now + 60) % 1440);
    }

    private async Task NotifyImportAsync(LibraryImportJob job)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ILibraryImportNotifier>()
            .NotifyAsync(job, LibraryImportJobStatus.Completed, 3);
    }

    private static async Task UpdatePreferencesAsync(Guid userId, NotificationPreferencesUpdate update)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        await new NotificationPreferencesService(
                context,
                new SignedInUser(userId),
                Options.Create(new ReleaseRegionOptions { DefaultRegion = "TR" }))
            .UpdateAsync(update);
    }

    private sealed record SignedInUser(Guid Id) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => Id;
    }

    private async Task PrepareAsync(params Guid[] notificationIds)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<IPushNotificationDeliveryPreparationService>()
            .PrepareAsync(notificationIds);
    }

    private async Task DispatchAsync()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPushNotificationDispatchService>().DispatchDueAsync();
    }

    private static async Task<IReadOnlyList<Guid>> NeedingPreparationAsync()
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        return await new PushNotificationDeliveryRepository(context).GetNotificationIdsNeedingPreparationAsync(10);
    }

    // Without a time zone a device is never quiet, so most tests do not depend on the clock.
    private static async Task<Guid> SeedUserWithDeviceAsync(string? timeZone = null)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var user = User.Create(Guid.NewGuid(), $"smart-{Guid.NewGuid():N}@example.com", "hash", "Smart User", DateTime.UtcNow);
        context.Users.Add(user);
        context.PushDevices.Add(new PushDevice
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ExpoPushToken = "ExponentPushToken[ssssssssssssssssssssssssssssss]",
            Platform = PushDevicePlatform.Android,
            TimeZone = timeZone,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            LastSeenAtUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<Guid> SeedShowAsync()
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var tvShow = AddShow(context);
        await context.SaveChangesAsync();
        return tvShow.Id;
    }

    private static TvShow AddShow(ApplicationDbContext context)
    {
        var tvShow = new TvShow
        {
            Id = Guid.NewGuid(),
            Title = "Smart Show",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.TvShows.Add(tvShow);
        return tvShow;
    }

    // The type column drives every query under test; a TV show stands in for any title.
    private static async Task<Guid> SeedNotificationAsync(
        Guid userId,
        UserReleaseNotificationType type,
        Guid? tvShowId = null,
        string body = "2026-09-15")
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var notification = new UserReleaseNotification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TvShowId = tvShowId ?? AddShow(context).Id,
            NotificationType = type,
            Status = UserReleaseNotificationStatus.Pending,
            AggregationWindowKey = "2026-09-15",
            Title = "Smart Show",
            Body = body,
            CreatedAtUtc = DateTime.UtcNow
        };
        context.UserReleaseNotifications.Add(notification);
        await context.SaveChangesAsync();
        return notification.Id;
    }
}
