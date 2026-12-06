using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.Notifications;
using MovieApp.Application.Services.Notifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class UserReleaseNotificationRepository(
    ApplicationDbContext dbContext,
    IOptions<NotificationRetentionOptions> retentionOptions)
    : IUserReleaseNotificationRepository
{
    public async Task<(IReadOnlyList<NotificationInboxItemResult> Items, int TotalCount)> GetInboxAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var readExpirationCutoffUtc = NotificationInboxRetention.GetReadExpirationCutoffUtc(
            DateTime.UtcNow,
            retentionOptions.Value.ReadRetentionDays);

        var query = dbContext.UserReleaseNotifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId)
            // The weekly digest is push-only and has no title to open from the inbox.
            .Where(notification => notification.NotificationType != UserReleaseNotificationType.WeeklyDigest)
            .Where(notification =>
                notification.ReadAtUtc == null || notification.ReadAtUtc > readExpirationCutoffUtc);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(notification => new NotificationInboxItemResult(
                notification.Id,
                notification.NotificationType,
                notification.Title ?? string.Empty,
                notification.Body,
                notification.CreatedAtUtc,
                notification.ReadAtUtc,
                notification.MovieId.HasValue ? "movie" : "tv",
                notification.MovieId ?? notification.TvShowId!.Value,
                notification.MovieId.HasValue
                    ? notification.Movie!.PosterPath
                    : notification.TvShow!.PosterPath))
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<int> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await dbContext.UserReleaseNotifications
            .AsNoTracking()
            .CountAsync(
                notification => notification.UserId == userId && notification.ReadAtUtc == null,
                cancellationToken);

    public async Task<MarkNotificationReadResult?> MarkReadAsync(
        Guid userId,
        Guid notificationId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default)
    {
        var notification = await dbContext.UserReleaseNotifications
            .FirstOrDefaultAsync(
                item => item.Id == notificationId && item.UserId == userId,
                cancellationToken);

        if (notification is null)
        {
            return null;
        }

        if (notification.ReadAtUtc is null)
        {
            notification.ReadAtUtc = readAtUtc;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new MarkNotificationReadResult(
            notification.Id,
            notification.ReadAtUtc,
            notification.MovieId.HasValue ? "movie" : "tv",
            notification.MovieId ?? notification.TvShowId!.Value);
    }

    public async Task<int> MarkAllReadAsync(
        Guid userId,
        DateTime readAtUtc,
        CancellationToken cancellationToken = default) =>
        await dbContext.UserReleaseNotifications
            .Where(notification => notification.UserId == userId && notification.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(notification => notification.ReadAtUtc, readAtUtc),
                cancellationToken);

    public Task<int> DeleteExpiredReadNotificationsAsync(
        DateTime readExpirationCutoffUtc,
        CancellationToken cancellationToken = default) =>
        dbContext.UserReleaseNotifications
            .Where(notification =>
                notification.ReadAtUtc != null && notification.ReadAtUtc <= readExpirationCutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> DeleteAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var deletedCount = await dbContext.UserReleaseNotifications
            .Where(notification => notification.Id == notificationId && notification.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        return deletedCount > 0;
    }
}
