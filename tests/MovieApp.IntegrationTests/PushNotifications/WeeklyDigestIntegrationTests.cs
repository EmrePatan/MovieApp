using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Application.Services.WeeklyDigest;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Users;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.IntegrationTests.PushNotifications;

[Collection("PushNotificationDelivery")]
public sealed class WeeklyDigestIntegrationTests(PushNotificationDeliveryFixture fixture)
{
    private const string TokenA = "ExponentPushToken[dddddddddddddddddddddddddddd01]";
    private const string TokenB = "ExponentPushToken[dddddddddddddddddddddddddddd02]";

    // Sunday 6 Dec 2026, 16:05 UTC is 19:05 in Istanbul (UTC+3).
    private static readonly DateTime SundayEveningIstanbul = new(2026, 12, 6, 16, 5, 0, DateTimeKind.Utc);

    private static readonly DateTime SaturdayIstanbul = new(2026, 12, 5, 16, 5, 0, DateTimeKind.Utc);

    private async Task ResetAsync()
    {
        await fixture.ResetAsync();
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        context.StreamingLeavingItems.RemoveRange(context.StreamingLeavingItems);
        context.Movies.RemoveRange(context.Movies);
        await context.SaveChangesAsync();
    }

    private async Task<int> RunAsync(DateTime utcNow)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IWeeklyDigestService>().RunAsync(utcNow, 50);
        return result.Created;
    }

    [Fact]
    public async Task RunningTwiceCreatesOneDigestAndOneDeliveryPerDevice()
    {
        await ResetAsync();
        var user = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA, TokenB]);

        var first = await RunAsync(SundayEveningIstanbul);
        var second = await RunAsync(SundayEveningIstanbul.AddHours(1));

        Assert.Equal(1, first);
        Assert.Equal(0, second);

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var digest = await context.UserReleaseNotifications.SingleAsync();
        Assert.Equal(UserReleaseNotificationType.WeeklyDigest, digest.NotificationType);
        Assert.Equal("digest:2026-W49", digest.AggregationWindowKey);
        Assert.Equal(user, digest.UserId);
        Assert.NotNull(digest.ReadAtUtc);

        // Preparation runs on the real clock, so the replayed digest must look freshly made.
        await SetDigestCreatedAsync(digest.Id, DateTime.UtcNow);
        var created = await PrepareAsync(digest.Id);
        var again = await PrepareAsync(digest.Id);
        Assert.Equal(2, created);
        Assert.Equal(0, again);
        Assert.Equal(2, await context.PushNotificationDeliveries.CountAsync());
    }

    [Fact]
    public async Task ConcurrentRunsStillStoreASingleDigest()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RunAsync(SundayEveningIstanbul)));

        Assert.Equal(1, results.Sum());
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        Assert.Equal(1, await context.UserReleaseNotifications.CountAsync());
    }

    [Fact]
    public async Task NothingActionableMeansNoDigest()
    {
        await ResetAsync();
        // The user watched plenty this week, but nothing is leaving and no episode is new.
        var userId = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], leavesInDays: 40);
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            var movie = new Movie { Id = Guid.NewGuid(), TmdbId = 880001, Title = "Seen", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            context.Movies.Add(movie);
            context.WatchedMovies.Add(WatchedMovie.Create(userId, movie.Id, SundayEveningIstanbul.AddDays(-2)));
            await context.SaveChangesAsync();
        }

        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));
        await using var check = PushNotificationDeliveryFixture.CreateContext();
        Assert.Equal(0, await check.UserReleaseNotifications.CountAsync());
    }

    [Fact]
    public async Task DigestSwitchOffMeansNoDigest()
    {
        await ResetAsync();
        var userId = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);
        await SetPreferenceAsync(userId, weeklyDigest: false, release: true);

        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));
    }

    [Fact]
    public async Task DigestIgnoresTheReleaseSwitchAndReleaseIgnoresTheDigestSwitch()
    {
        await ResetAsync();
        var userId = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);
        await SetPreferenceAsync(userId, weeklyDigest: true, release: false);

        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));
        var digestId = await SingleNotificationIdAsync();
        await SetDigestCreatedAsync(digestId, DateTime.UtcNow);
        Assert.Equal(1, await PrepareAsync(digestId));

        // The other direction: a release alert still follows the release switch only.
        await SetPreferenceAsync(userId, weeklyDigest: false, release: true);
        var releaseId = await AddReleaseNotificationAsync(userId);
        Assert.Equal(1, await PrepareAsync(releaseId));

        await SetPreferenceAsync(userId, weeklyDigest: true, release: false);
        var blockedId = await AddReleaseNotificationAsync(userId);
        Assert.Equal(0, await PrepareAsync(blockedId));
    }

    [Fact]
    public async Task OutsideTheLocalWindowNothingIsCreated()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);

        Assert.Equal(0, await RunAsync(SaturdayIstanbul));
        Assert.Equal(0, await RunAsync(new DateTime(2026, 12, 6, 19, 5, 0, DateTimeKind.Utc))); // 22:05 local
    }

    [Fact]
    public async Task UserTimeZoneDecidesNotUtc()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], timeZone: "America/Los_Angeles");

        // 16:05 UTC on Sunday is only 08:05 in Los Angeles.
        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));
        // 03:05 UTC on Monday is Sunday 19:05 there.
        Assert.Equal(1, await RunAsync(new DateTime(2026, 12, 7, 3, 5, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task DeviceWithoutTimeZoneIsSkipped()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], timeZone: null);

        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));
    }

    [Fact]
    public async Task OnlyTheUsersOwnRegionCounts()
    {
        await ResetAsync();
        // Both users list the same movie. It leaves in Turkey only.
        var turkey = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], region: "TR", itemRegion: "TR");
        var movieId = await GetMovieIdAsync();
        var us = await ArrangeUserAsync(deviceTokens: [TokenB], region: "US", movieToList: movieId);

        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var digest = await context.UserReleaseNotifications.SingleAsync();
        Assert.Equal(turkey, digest.UserId);
        Assert.NotEqual(us, digest.UserId);
    }

    [Fact]
    public async Task OtherPlatformAndWatchedTitlesAreLeftOut()
    {
        await ResetAsync();
        // Leaves on Netflix, the user only has Prime Video.
        var other = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], providerIds: [119], serviceId: "netflix");
        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));

        // Same user now picks Netflix but has already watched the movie.
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            var preference = await context.UserWatchPlatformPreferences.SingleAsync();
            preference.ProviderIds = [8];
            context.WatchedMovies.Add(WatchedMovie.Create(other, await context.Movies.Select(m => m.Id).SingleAsync(), SundayEveningIstanbul.AddDays(-30)));
            await context.SaveChangesAsync();
        }

        Assert.Equal(0, await RunAsync(SundayEveningIstanbul));
    }

    [Fact]
    public async Task NewEpisodesOfAFollowedShowAloneMakeADigest()
    {
        await ResetAsync();
        var userId = await ArrangeUserAsync(deviceTokens: [TokenA], region: "TR");
        var showId = Guid.NewGuid();
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            var now = DateTime.UtcNow;
            var show = new TvShow { Id = showId, Title = "The Bear", TmdbId = 880100, CreatedAt = now, UpdatedAt = now };
            var season = new Season { Id = Guid.NewGuid(), TvShowId = showId, SeasonNumber = 2, CreatedAt = now, UpdatedAt = now };
            context.TvShows.Add(show);
            context.Seasons.Add(season);
            // Two aired in the last week, one is still in the future, one is a year old.
            context.Episodes.AddRange(
                NewEpisode(season.Id, 1, new DateOnly(2026, 12, 3), now),
                NewEpisode(season.Id, 2, new DateOnly(2026, 12, 5), now),
                NewEpisode(season.Id, 3, new DateOnly(2026, 12, 12), now),
                NewEpisode(season.Id, 4, new DateOnly(2025, 12, 5), now));
            context.CatalogFollows.Add(CatalogFollow.CreateTvFollow(userId, showId, true, true, now));
            await context.SaveChangesAsync();
        }

        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));

        await using var check = PushNotificationDeliveryFixture.CreateContext();
        var payload = WeeklyDigestPayload.TryParse((await check.UserReleaseNotifications.SingleAsync()).Body);
        Assert.NotNull(payload);
        Assert.Equal(0, payload.LeavingCount);
        Assert.Equal(2, payload.EpisodeCount);
        Assert.Equal("The Bear", payload.Show?.Name);
        Assert.Equal(("tv", (Guid?)showId), WeeklyDigestText.Target(payload));
    }

    [Fact]
    public async Task DispatchSendsTheLocalizedDigestWithATapTarget()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA], contentLocale: "tr-TR", movieTitle: "Dune");
        fixture.Factory.ExpoPushClient.ConfigureSendSuccess("digest-ticket");
        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));
        var notificationId = await SingleNotificationIdAsync();
        // Dispatch runs on the real clock, so the digest must look freshly made.
        await SetDigestCreatedAsync(notificationId, DateTime.UtcNow);
        await PrepareAsync(notificationId);

        using var scope = fixture.Factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IPushNotificationDispatchService>().DispatchDueAsync();

        // Run at the real clock: when it is quiet hours where the device is, the digest is held back instead.
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var delivery = await context.PushNotificationDeliveries.SingleAsync();
        var inQuietHours = WeeklyDigestSchedule.IsQuietHours(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"));
        if (inQuietHours)
        {
            Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
            Assert.Equal("DigestQuietHours", delivery.LastErrorCode);
            Assert.Equal(0, fixture.Factory.ExpoPushClient.SendCallCount);
            return;
        }

        Assert.Equal(1, result.SentCount);
        var message = Assert.Single(fixture.Factory.ExpoPushClient.LastSentMessages);
        Assert.Equal("Haftalık özetin", message.Title);
        Assert.Contains("Dune", message.Body);
        Assert.Contains("platformundan", message.Body);
        Assert.Equal("weekly-digest", message.Data["type"]);
        Assert.Equal("movie", message.Data["target"]);
        Assert.Equal(notificationId.ToString(), message.Data["notificationId"]);
        Assert.True(Guid.TryParse(message.Data["targetId"], out _));
    }

    [Fact]
    public async Task StaleDigestIsNeverSentAndNeverPrepared()
    {
        await ResetAsync();
        await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);
        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));
        var notificationId = await SingleNotificationIdAsync();

        // Made a minute ago: prepared normally, then it ages past its lifetime before dispatch.
        await SetDigestCreatedAsync(notificationId, DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(1, await PrepareAsync(notificationId));
        await SetDigestCreatedAsync(notificationId, DateTime.UtcNow.AddHours(-4));

        fixture.Factory.ExpoPushClient.ConfigureSendSuccess();
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPushNotificationDispatchService>().DispatchDueAsync();
        }

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var delivery = await context.PushNotificationDeliveries.SingleAsync();
        Assert.Equal(PushNotificationDeliveryStatus.PermanentFailure, delivery.Status);
        Assert.Equal("DigestExpired", delivery.LastErrorCode);
        Assert.Equal(0, fixture.Factory.ExpoPushClient.SendCallCount);

        // A device that registers later does not get the stale digest either.
        await using var late = PushNotificationDeliveryFixture.CreateContext();
        var userId = await late.UserReleaseNotifications.Select(n => n.UserId).SingleAsync();
        late.PushDevices.Add(NewDevice(userId, TokenB, "Europe/Istanbul", null));
        await late.SaveChangesAsync();
        var ids = await new PushNotificationDeliveryRepository(late).GetNotificationIdsNeedingPreparationAsync(10);
        Assert.DoesNotContain(notificationId, ids);
    }

    [Fact]
    public async Task DigestNeverAppearsInTheInboxOrUnreadCount()
    {
        await ResetAsync();
        var userId = await ArrangeLeavingMovieAsync(deviceTokens: [TokenA]);
        Assert.Equal(1, await RunAsync(SundayEveningIstanbul));

        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var repository = new UserReleaseNotificationRepository(
            context,
            Options.Create(new NotificationRetentionOptions()));

        var (items, total) = await repository.GetInboxAsync(userId, 1, 20);

        Assert.Empty(items);
        Assert.Equal(0, total);
        Assert.Equal(0, await repository.GetUnreadCountAsync(userId));
    }

    [Fact]
    public async Task RegisteringADeviceStoresTheZoneAndAnOlderAppKeepsIt()
    {
        await ResetAsync();
        var userId = await ArrangeUserAsync(deviceTokens: [], region: "TR");
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var repository = new PushDeviceRepository(context);
        var now = DateTime.UtcNow;

        await repository.RegisterOrReassignAsync(userId, TokenA, PushDevicePlatform.Ios, null, "tr-TR", "Europe/Istanbul", now);
        var afterOldApp = await repository.RegisterOrReassignAsync(userId, TokenA, PushDevicePlatform.Ios, null, "tr-TR", null, now);

        Assert.Equal("Europe/Istanbul", afterOldApp.TimeZone);
    }

    // ----- arrangement -----

    private static Episode NewEpisode(Guid seasonId, int number, DateOnly airDate, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        SeasonId = seasonId,
        EpisodeNumber = number,
        Name = $"Episode {number}",
        AirDate = airDate,
        CreatedAt = now,
        UpdatedAt = now,
    };

    private static PushDevice NewDevice(Guid userId, string token, string? timeZone, string? locale) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        ExpoPushToken = token,
        Platform = PushDevicePlatform.Ios,
        ContentLocale = locale,
        TimeZone = timeZone,
        IsActive = true,
        CreatedAtUtc = DateTime.UtcNow,
        UpdatedAtUtc = DateTime.UtcNow,
        LastSeenAtUtc = DateTime.UtcNow,
    };

    private static async Task<Guid> ArrangeUserAsync(
        string[] deviceTokens,
        string region,
        string? timeZone = "Europe/Istanbul",
        string? contentLocale = null,
        int[]? providerIds = null,
        Guid? movieToList = null)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var now = DateTime.UtcNow;
        var user = User.Create(Guid.NewGuid(), $"digest-{Guid.NewGuid():N}@example.com", "hash", "Digest User", now);
        context.Users.Add(user);
        context.UserWatchPlatformPreferences.Add(new UserWatchPlatformPreference
        {
            UserId = user.Id,
            Region = region,
            ProviderIds = providerIds?.ToList() ?? [8],
            UpdatedAtUtc = now,
        });
        foreach (var token in deviceTokens)
        {
            context.PushDevices.Add(NewDevice(user.Id, token, timeZone, contentLocale));
        }

        if (movieToList is { } movieId)
        {
            var list = Watchlist.Create(user.Id, "Main", now);
            context.Watchlists.Add(list);
            context.WatchlistItems.Add(WatchlistItem.CreateForMovie(list.Id, movieId, now));
        }

        await context.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A user whose list holds a movie that leaves a platform in their region soon.</summary>
    private static async Task<Guid> ArrangeLeavingMovieAsync(
        string[] deviceTokens,
        string region = "TR",
        string itemRegion = "TR",
        string serviceId = "netflix",
        int[]? providerIds = null,
        string? timeZone = "Europe/Istanbul",
        string? contentLocale = null,
        int leavesInDays = 3,
        string movieTitle = "Leaving Movie")
    {
        var now = DateTime.UtcNow;
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            TmdbId = Random.Shared.Next(800000, 899999),
            Title = movieTitle,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await using (var context = PushNotificationDeliveryFixture.CreateContext())
        {
            context.Movies.Add(movie);
            await context.SaveChangesAsync();
        }

        var userId = await ArrangeUserAsync(deviceTokens, region, timeZone, contentLocale, providerIds, movie.Id);

        await using var items = PushNotificationDeliveryFixture.CreateContext();
        // Leaving dates hang off the replayed Sunday, not the real clock, so the tests never expire.
        items.StreamingLeavingItems.Add(new StreamingLeavingItem
        {
            Id = Guid.NewGuid(),
            Region = itemRegion,
            ServiceId = serviceId,
            ServiceName = serviceId == "netflix" ? "Netflix" : "Prime Video",
            MediaType = CatalogContentType.Movie,
            TmdbId = movie.TmdbId!.Value,
            ContentId = movie.Id,
            LeavesAtUtc = SundayEveningIstanbul.AddDays(leavesInDays),
            FetchedAtUtc = now,
        });
        await items.SaveChangesAsync();
        return userId;
    }

    private static async Task<Guid> GetMovieIdAsync()
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        return await context.Movies.Select(movie => movie.Id).SingleAsync();
    }

    private static async Task SetPreferenceAsync(Guid userId, bool weeklyDigest, bool release)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var preference = await context.UserNotificationPreferences.FirstOrDefaultAsync(item => item.UserId == userId);
        if (preference is null)
        {
            preference = new UserNotificationPreference { UserId = userId };
            context.UserNotificationPreferences.Add(preference);
        }

        preference.WeeklyDigestPushEnabled = weeklyDigest;
        preference.ReleasePushEnabled = release;
        preference.UpdatedAtUtc = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    private static async Task<Guid> SingleNotificationIdAsync()
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        return await context.UserReleaseNotifications
            .Where(notification => notification.NotificationType == UserReleaseNotificationType.WeeklyDigest)
            .Select(notification => notification.Id)
            .SingleAsync();
    }

    private static async Task SetDigestCreatedAsync(Guid notificationId, DateTime createdAtUtc)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        await context.UserReleaseNotifications
            .Where(notification => notification.Id == notificationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.CreatedAtUtc, createdAtUtc));
    }

    private static async Task<Guid> AddReleaseNotificationAsync(Guid userId)
    {
        await using var context = PushNotificationDeliveryFixture.CreateContext();
        var now = DateTime.UtcNow;
        var show = new TvShow { Id = Guid.NewGuid(), Title = "Release Show", CreatedAt = now, UpdatedAt = now };
        var notification = new UserReleaseNotification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TvShowId = show.Id,
            NotificationType = UserReleaseNotificationType.NewEpisodes,
            Status = UserReleaseNotificationStatus.Pending,
            AggregationWindowKey = $"w-{Guid.NewGuid():N}"[..20],
            Title = "Release Show",
            Body = "1 new episode",
            CreatedAtUtc = now,
        };
        context.TvShows.Add(show);
        context.UserReleaseNotifications.Add(notification);
        await context.SaveChangesAsync();
        return notification.Id;
    }

    private async Task<int> PrepareAsync(Guid notificationId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var result = await scope.ServiceProvider
            .GetRequiredService<IPushNotificationDeliveryPreparationService>()
            .PrepareAsync([notificationId]);
        return result.DeliveriesCreated;
    }
}
