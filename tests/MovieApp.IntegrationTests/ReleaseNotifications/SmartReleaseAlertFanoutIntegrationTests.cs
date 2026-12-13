using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.ReleaseNotifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Notifications;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.IntegrationTests.ReleaseNotifications;

[Collection("ReleaseNotificationFanout")]
public sealed class SmartReleaseAlertFanoutIntegrationTests(ReleaseNotificationFanoutFixture fixture)
{
    [Fact]
    public async Task NewEventTypesArePickedOnceAndOnlyForNewsAfterTheFollow()
    {
        await ReleaseNotificationFanoutFixture.ResetAsync();
        var followedAt = DateTime.UtcNow.AddDays(-2);
        var before = followedAt.AddDays(-1);
        var after = followedAt.AddDays(1);
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));

        var user = User.Create(Guid.NewGuid(), "smart-fanout@example.com", "hash", "Smart Fanout", DateTime.UtcNow);
        var movie = NewMovie("Smart Movie");
        var staleMovie = NewMovie("Stale Movie");
        var tvShow = new TvShow
        {
            Id = Guid.NewGuid(),
            Title = "Smart Show",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        var fresh = new[]
        {
            CatalogReleaseEventFactory.CreateMovieInTheatersEvent(movie.Id, date, after, "TR"),
            CatalogReleaseEventFactory.CreateMovieDateChangedEvent(movie.Id, date, after, "TR"),
            CatalogReleaseEventFactory.CreateMovieTrailerEvent(movie.Id, after, after),
            CatalogReleaseEventFactory.CreateSeasonDateAnnouncedEvent(
                tvShow.Id, 2, date, CatalogReleaseEventSource.BoundaryDetection, after),
            CatalogReleaseEventFactory.CreateTvTrailerEvent(tvShow.Id, after, after)
        };
        var stale = new[]
        {
            CatalogReleaseEventFactory.CreateMovieDateChangedEvent(staleMovie.Id, date, before, "TR"),
            CatalogReleaseEventFactory.CreateMovieTrailerEvent(staleMovie.Id, before, after)
        };

        await using (var context = ReleaseNotificationFanoutFixture.CreateContext())
        {
            context.Users.Add(user);
            context.Movies.AddRange(movie, staleMovie);
            context.TvShows.Add(tvShow);
            context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(user.Id, movie.Id, followedAt));
            context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(user.Id, staleMovie.Id, followedAt));
            var tvFollow = CatalogFollow.CreateTvFollow(user.Id, tvShow.Id, true, true, followedAt);
            tvFollow.SetNotifyFromUtc(followedAt, followedAt);
            tvFollow.EstablishBaseline(followedAt);
            context.CatalogFollows.Add(tvFollow);
            context.CatalogReleaseEvents.AddRange([.. fresh, .. stale]);
            await context.SaveChangesAsync();
        }

        var pending = await PendingAsync();
        Assert.Equal(
            fresh.Select(releaseEvent => releaseEvent.Id).Order(),
            pending.Order());

        using var scope = fixture.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IReleaseNotificationFanoutService>();
        var first = await service.ProcessAsync(pending);
        var second = await service.ProcessAsync(pending);

        Assert.Equal(5, first.NotificationsCreated);
        Assert.Equal(0, second.NotificationsCreated);
        Assert.Empty(await PendingAsync());

        // In theaters is not the end of a movie follow: digital is still to come.
        await using var verify = ReleaseNotificationFanoutFixture.CreateContext();
        Assert.Equal(3, await verify.CatalogFollows.CountAsync());
    }

    [Fact]
    public async Task DigitalReleaseEndsTheMovieFollow()
    {
        await ReleaseNotificationFanoutFixture.ResetAsync();
        var user = User.Create(Guid.NewGuid(), "digital@example.com", "hash", "Digital User", DateTime.UtcNow);
        var movie = NewMovie("Digital Movie");
        var releaseEvent = CatalogReleaseEventFactory.CreateMovieDigitalEvent(
            movie.Id, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow, "TR");

        await using (var context = ReleaseNotificationFanoutFixture.CreateContext())
        {
            context.Users.Add(user);
            context.Movies.Add(movie);
            context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(user.Id, movie.Id, DateTime.UtcNow));
            context.CatalogReleaseEvents.Add(releaseEvent);
            await context.SaveChangesAsync();
        }

        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<IReleaseNotificationFanoutService>()
            .ProcessAsync([releaseEvent.Id]);

        await using var verify = ReleaseNotificationFanoutFixture.CreateContext();
        var notification = await verify.UserReleaseNotifications.SingleAsync();
        Assert.Equal(UserReleaseNotificationType.MovieDigital, notification.NotificationType);
        Assert.Equal(0, await verify.CatalogFollows.CountAsync());
    }

    [Fact]
    public async Task EachFollowerOnlyHearsAboutTheirOwnRegion()
    {
        await ReleaseNotificationFanoutFixture.ResetAsync();
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var turkish = User.Create(Guid.NewGuid(), "region-tr@example.com", "hash", "Region TR", now);
        var american = User.Create(Guid.NewGuid(), "region-us@example.com", "hash", "Region US", now);
        american.ReleaseRegion = "US";
        var moved = User.Create(Guid.NewGuid(), "region-moved@example.com", "hash", "Region Moved", now);
        moved.ReleaseRegion = "US";
        moved.ReleaseRegionChangedAtUtc = now.AddHours(-1);
        var movie = NewMovie("Regional Movie");
        var turkishDigital = CatalogReleaseEventFactory.CreateMovieDigitalEvent(movie.Id, today, now, "TR");
        // Happened a week before the third user moved to the US: not news to them.
        var oldAmerican = CatalogReleaseEventFactory.CreateMovieInTheatersEvent(movie.Id, today.AddDays(-7), now, "US");

        await using (var context = ReleaseNotificationFanoutFixture.CreateContext())
        {
            context.Users.AddRange(turkish, american, moved);
            context.Movies.Add(movie);
            context.CatalogFollows.AddRange(
                CatalogFollow.CreateMovieFollow(turkish.Id, movie.Id, now.AddDays(-30)),
                CatalogFollow.CreateMovieFollow(american.Id, movie.Id, now.AddDays(-30)),
                CatalogFollow.CreateMovieFollow(moved.Id, movie.Id, now.AddDays(-30)));
            context.CatalogReleaseEvents.AddRange(turkishDigital, oldAmerican);
            await context.SaveChangesAsync();
        }

        var pending = await PendingAsync();
        Assert.Equal(new[] { turkishDigital.Id, oldAmerican.Id }.Order(), pending.Order());

        using var scope = fixture.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IReleaseNotificationFanoutService>();
        await service.ProcessAsync(pending);
        Assert.Empty(await PendingAsync());

        await using var verify = ReleaseNotificationFanoutFixture.CreateContext();
        var received = await verify.UserReleaseNotifications
            .Select(item => new { item.UserId, item.NotificationType })
            .ToListAsync();
        Assert.Equal(2, received.Count);
        Assert.Contains(received, item =>
            item.UserId == turkish.Id && item.NotificationType == UserReleaseNotificationType.MovieDigital);
        Assert.Contains(received, item =>
            item.UserId == american.Id && item.NotificationType == UserReleaseNotificationType.MovieInTheaters);

        // The Turkish digital release ends only the Turkish follow.
        Assert.Equal(
            new[] { american.Id, moved.Id }.Order(),
            (await verify.CatalogFollows.Select(item => item.UserId).ToListAsync()).Order());
        var followed = await new CatalogFollowRepository(verify).GetFollowedMovieRegionsAsync("TR");
        Assert.Equal([(movie.Id, "US")], followed);
    }

    private static async Task<IReadOnlyList<Guid>> PendingAsync()
    {
        await using var context = ReleaseNotificationFanoutFixture.CreateContext();
        return await new ReleaseNotificationFanoutRepository(
                context,
                new CatalogFollowRepository(context),
                Options.Create(new ReleaseRegionOptions { DefaultRegion = "TR" }))
            .GetPendingFanoutEventIdsAsync(100);
    }

    private static Movie NewMovie(string title) =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = title,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
}
