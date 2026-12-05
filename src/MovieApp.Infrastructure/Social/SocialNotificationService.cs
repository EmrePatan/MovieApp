using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Identity;
using MovieApp.Application.Services.Identity;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

public sealed class SocialNotificationService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IUserAvatarPresentationService avatarPresentationService) : ISocialNotificationService
{
    public async Task<SocialNotificationPage> GetAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 50);
        var query = dbContext.SocialNotifications.AsNoTracking().Where(item => item.RecipientId == userId
            && dbContext.Users.Any(actor => actor.Id == item.ActorId && actor.IsActive)
            && !dbContext.UserBlocks.Any(block =>
                (block.BlockerId == userId && block.BlockedUserId == item.ActorId)
                || (block.BlockerId == item.ActorId && block.BlockedUserId == userId)));
        var unreadCount = await query.CountAsync(item => item.ReadAt == null, cancellationToken);
        var rows = await (
            from notification in query
            join actor in dbContext.Users.AsNoTracking() on notification.ActorId equals actor.Id
            where actor.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == actor.Id)
                    || (block.BlockerId == actor.Id && block.BlockedUserId == userId))
            orderby notification.CreatedAt descending, notification.Id descending
            select new
            {
                notification.Id, notification.NotificationType, ActorId = actor.Id, actor.UserName,
                actor.DisplayName, notification.ActivityId, notification.CommentId, notification.FollowId,
                notification.CreatedAt, notification.ReadAt, notification.WatchlistId,
                WatchlistName = dbContext.Watchlists
                    .Where(watchlist => watchlist.Id == notification.WatchlistId)
                    .Select(watchlist => watchlist.Name)
                    .FirstOrDefault()
            })
            .Skip((safePage - 1) * safeSize).Take(safeSize).ToListAsync(cancellationToken);
        var commentIds = rows
            .Where(row => row.CommentId.HasValue)
            .Select(row => row.CommentId!.Value)
            .Distinct()
            .ToArray();
        var parentByCommentId = commentIds.Length == 0
            ? new Dictionary<Guid, Guid?>()
            : await dbContext.SocialComments.AsNoTracking()
                .Where(comment => commentIds.Contains(comment.Id))
                .ToDictionaryAsync(comment => comment.Id, comment => comment.ParentCommentId, cancellationToken);
        var avatars = rows.Count == 0
            ? new Dictionary<Guid, UserAvatarPresentation>()
            : await avatarPresentationService.GetForUsersAsync(
                rows.Select(row => row.ActorId).Distinct().ToArray(), cancellationToken);
        var items = rows.Select(row => new SocialNotificationItem(
            row.Id, row.NotificationType, row.ActorId, row.UserName, row.DisplayName,
            avatars.TryGetValue(row.ActorId, out var avatar) ? avatar.EffectiveAvatarUrl : null,
            row.ActivityId, row.CommentId, row.FollowId, row.CreatedAt, row.ReadAt.HasValue,
            row.CommentId is Guid commentId && parentByCommentId.TryGetValue(commentId, out var parentId)
                ? parentId
                : null,
            row.WatchlistId, row.WatchlistName)).ToList();
        return new SocialNotificationPage(items, safePage, safeSize, unreadCount);
    }

    public async Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        return await dbContext.SocialNotifications.AsNoTracking()
            .Where(item => item.RecipientId == userId && item.ReadAt == null
                && dbContext.Users.Any(actor => actor.Id == item.ActorId && actor.IsActive)
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == item.ActorId)
                    || (block.BlockerId == item.ActorId && block.BlockedUserId == userId)))
            .CountAsync(cancellationToken);
    }

    public async Task MarkReadAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var notification = await dbContext.SocialNotifications.FirstOrDefaultAsync(
            item => item.Id == notificationId && item.RecipientId == userId
                && dbContext.Users.Any(actor => actor.Id == item.ActorId && actor.IsActive)
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == item.ActorId)
                    || (block.BlockerId == item.ActorId && block.BlockedUserId == userId)),
            cancellationToken)
            ?? throw new NotFoundException("Notification not found.");
        notification.MarkRead(DateTime.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;
        return await dbContext.SocialNotifications
            .Where(item => item.RecipientId == userId && item.ReadAt == null
                && dbContext.Users.Any(actor => actor.Id == item.ActorId && actor.IsActive)
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == item.ActorId)
                    || (block.BlockerId == item.ActorId && block.BlockedUserId == userId)))
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReadAt, now), cancellationToken);
    }

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
            throw new AuthenticationException("Authentication is required.");
        return userId;
    }
}