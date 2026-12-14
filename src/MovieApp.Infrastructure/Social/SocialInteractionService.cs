using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.Identity;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

public sealed class SocialInteractionService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IUserAvatarPresentationService avatarPresentationService,
    ISocialPushNotifier pushNotifier) : ISocialInteractionService
{
    public async Task SetActivityLikeAsync(Guid activityId, bool isLiked, CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        await EnsureActivityVisibleAsync(activityId, viewerId, cancellationToken);
        if (isLiked)
        {
            var activityOwnerId = await dbContext.SocialActivities.AsNoTracking()
                .Where(activity => activity.Id == activityId)
                .Select(activity => activity.ActorId)
                .FirstAsync(cancellationToken);
            if (activityOwnerId == viewerId)
                throw new ValidationException("You cannot like your own activity.");
            SocialNotification? likeNotification = null;
            await dbContext.Database.ExecuteInRetriableTransactionAsync(async transactionToken =>
            {
                likeNotification = null;
                var inserted = await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO social_activity_likes ("Id", "ActivityId", "UserId", "CreatedAt")
                    VALUES ({Guid.NewGuid()}, {activityId}, {viewerId}, {DateTime.UtcNow})
                    ON CONFLICT ("ActivityId", "UserId") DO NOTHING;
                    """, transactionToken);
                if (inserted > 0)
                {
                    var recipientId = await dbContext.SocialActivities.AsNoTracking()
                        .Where(activity => activity.Id == activityId)
                        .Select(activity => activity.ActorId).FirstAsync(transactionToken);
                    if (recipientId != viewerId
                        && !await BotNotificationGuard.IsBotActorAsync(dbContext, viewerId, transactionToken))
                    {
                        likeNotification = SocialNotification.Create(
                            recipientId, viewerId, "ActivityLike", activityId, null, null, DateTime.UtcNow);
                        dbContext.SocialNotifications.Add(likeNotification);
                        await dbContext.SaveChangesAsync(transactionToken);
                    }
                }
            }, cancellationToken);
            if (likeNotification is not null)
                await pushNotifier.NotifyAsync([likeNotification], cancellationToken);
        }
        else
        {
            await dbContext.SocialActivityLikes
                .Where(like => like.ActivityId == activityId && like.UserId == viewerId)
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    public async Task<SocialCommentPageResult> GetCommentsAsync(
        Guid activityId, Guid? parentCommentId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        await EnsureActivityVisibleAsync(activityId, viewerId, cancellationToken);
        if (parentCommentId.HasValue)
        {
            var parent = await (
                from comment in dbContext.SocialComments.AsNoTracking()
                join author in dbContext.Users.AsNoTracking() on comment.AuthorId equals author.Id
                where comment.Id == parentCommentId.Value && comment.ActivityId == activityId && author.IsActive
                select new { comment.AuthorId }
            ).FirstOrDefaultAsync(cancellationToken);
            if (parent is null) throw new NotFoundException("Comment not found.");
            var parentBlocked = await dbContext.UserBlocks.AsNoTracking().AnyAsync(block =>
                (block.BlockerId == viewerId && block.BlockedUserId == parent.AuthorId)
                || (block.BlockerId == parent.AuthorId && block.BlockedUserId == viewerId), cancellationToken);
            if (parentBlocked) throw new NotFoundException("Comment not found.");
        }

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 50);
        var rows = await (
            from comment in dbContext.SocialComments.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on comment.AuthorId equals user.Id
            where comment.ActivityId == activityId && comment.ParentCommentId == parentCommentId
                && !comment.IsDeleted && user.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == viewerId && block.BlockedUserId == comment.AuthorId)
                    || (block.BlockerId == comment.AuthorId && block.BlockedUserId == viewerId))
            orderby comment.CreatedAt, comment.Id
            select new
            {
                comment.Id, comment.ActivityId, comment.AuthorId, user.UserName, user.DisplayName,
                comment.ParentCommentId, comment.Content, comment.AuthoringLocale, comment.CreatedAt,
                comment.UpdatedAt, comment.IsDeleted
            })
            .Skip((safePage - 1) * safeSize).Take(safeSize + 1).ToListAsync(cancellationToken);

        var hasMore = rows.Count > safeSize;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        if (rows.Count == 0) return new SocialCommentPageResult([], safePage, safeSize, false);

        var ids = rows.Select(row => row.Id).ToArray();
        var avatars = await avatarPresentationService.GetForUsersAsync(rows.Select(row => row.AuthorId).Distinct().ToArray(), cancellationToken);
        var likes = await (
            from like in dbContext.SocialCommentLikes.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on like.UserId equals user.Id
            where ids.Contains(like.CommentId) && user.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == viewerId && block.BlockedUserId == like.UserId)
                    || (block.BlockerId == like.UserId && block.BlockedUserId == viewerId))
            group like by like.CommentId into grouped
            select new { Id = grouped.Key, Count = grouped.Count() })
            .ToDictionaryAsync(item => item.Id, item => item.Count, cancellationToken);
        var replies = await (
            from comment in dbContext.SocialComments.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on comment.AuthorId equals user.Id
            where comment.ParentCommentId != null && ids.Contains(comment.ParentCommentId.Value)
                && !comment.IsDeleted && user.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == viewerId && block.BlockedUserId == comment.AuthorId)
                    || (block.BlockerId == comment.AuthorId && block.BlockedUserId == viewerId))
            group comment by comment.ParentCommentId!.Value into grouped
            select new { Id = grouped.Key, Count = grouped.Count() })
            .ToDictionaryAsync(item => item.Id, item => item.Count, cancellationToken);
        var likedIds = await dbContext.SocialCommentLikes.AsNoTracking()
            .Where(like => like.UserId == viewerId && ids.Contains(like.CommentId))
            .Select(like => like.CommentId).ToHashSetAsync(cancellationToken);

        var items = rows.Select(row => new SocialCommentResult(
            row.Id, row.ActivityId, row.AuthorId, row.UserName, row.DisplayName,
            avatars.TryGetValue(row.AuthorId, out var avatar) ? avatar.EffectiveAvatarUrl : null,
            row.ParentCommentId, row.IsDeleted ? string.Empty : row.Content,
            row.CreatedAt, row.UpdatedAt, likes.GetValueOrDefault(row.Id), replies.GetValueOrDefault(row.Id),
            likedIds.Contains(row.Id), row.AuthoringLocale)).ToList();
        return new SocialCommentPageResult(items, safePage, safeSize, hasMore);
    }

    public async Task<SocialCommentResult> CreateCommentAsync(
        Guid activityId,
        Guid? parentCommentId,
        string content,
        string authoringLocale,
        CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        await EnsureActivityVisibleAsync(activityId, viewerId, cancellationToken);
        if (parentCommentId.HasValue)
        {
            var parent = await (
                from parentCandidate in dbContext.SocialComments.AsNoTracking()
                join author in dbContext.Users.AsNoTracking() on parentCandidate.AuthorId equals author.Id
                where parentCandidate.Id == parentCommentId.Value && parentCandidate.ActivityId == activityId && author.IsActive
                select new
                {
                    parentCandidate.AuthorId,
                    parentCandidate.IsDeleted,
                    parentCandidate.ParentCommentId,
                }
            ).FirstOrDefaultAsync(cancellationToken);
            if (parent is null || parent.IsDeleted) throw new NotFoundException("Parent comment not found.");
            // One reply level only: parent must itself be a root comment.
            if (parent.ParentCommentId.HasValue)
                throw new ValidationException("Replies can only be posted under a root comment.");
            if (await dbContext.UserBlocks.AsNoTracking().AnyAsync(block =>
                (block.BlockerId == viewerId && block.BlockedUserId == parent.AuthorId)
                || (block.BlockerId == parent.AuthorId && block.BlockedUserId == viewerId), cancellationToken))
                throw new NotFoundException("Parent comment not found.");
        }

        var createdAt = DateTime.UtcNow;
        var comment = SocialComment.Create(activityId, viewerId, parentCommentId, content, authoringLocale, createdAt);
        dbContext.SocialComments.Add(comment);
        var activityOwnerId = await dbContext.SocialActivities.AsNoTracking()
            .Where(activity => activity.Id == activityId)
            .Select(activity => activity.ActorId).FirstAsync(cancellationToken);
        var createdNotifications = new List<SocialNotification>();
        var actorIsBot = await BotNotificationGuard.IsBotActorAsync(dbContext, viewerId, cancellationToken);
        if (!actorIsBot)
        {
            if (activityOwnerId != viewerId)
                createdNotifications.Add(SocialNotification.Create(
                    activityOwnerId, viewerId, parentCommentId.HasValue ? "CommentReply" : "NewComment",
                    activityId, comment.Id, null, createdAt));
            if (parentCommentId.HasValue)
            {
                var parentAuthorId = await dbContext.SocialComments.AsNoTracking()
                    .Where(parent => parent.Id == parentCommentId.Value)
                    .Select(parent => parent.AuthorId).FirstAsync(cancellationToken);
                if (parentAuthorId != viewerId && parentAuthorId != activityOwnerId)
                    createdNotifications.Add(SocialNotification.Create(
                        parentAuthorId, viewerId, "CommentReply", activityId, comment.Id, null, createdAt));
            }
            dbContext.SocialNotifications.AddRange(createdNotifications);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        if (createdNotifications.Count > 0)
            await pushNotifier.NotifyAsync(createdNotifications, cancellationToken);
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == viewerId)
            .Select(item => new { item.UserName, item.DisplayName })
            .FirstAsync(cancellationToken);
        var avatar = await avatarPresentationService.GetForUserAsync(viewerId, cancellationToken);
        return new SocialCommentResult(
            comment.Id,
            activityId,
            viewerId,
            user.UserName,
            user.DisplayName,
            avatar.EffectiveAvatarUrl,
            parentCommentId,
            comment.Content,
            comment.CreatedAt,
            comment.UpdatedAt,
            0,
            0,
            false,
            comment.AuthoringLocale);
    }

    public async Task DeleteCommentAsync(Guid commentId, CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        var comment = await dbContext.SocialComments.FirstOrDefaultAsync(item => item.Id == commentId, cancellationToken);
        if (comment is null || comment.AuthorId != viewerId)
            throw new NotFoundException("Comment not found.");
        comment.Delete(viewerId);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetCommentLikeAsync(Guid commentId, bool isLiked, CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        var comment = await (
            from item in dbContext.SocialComments.AsNoTracking()
            join author in dbContext.Users.AsNoTracking() on item.AuthorId equals author.Id
            where item.Id == commentId && !item.IsDeleted && author.IsActive
            select new { item.ActivityId, item.AuthorId }
        ).FirstOrDefaultAsync(cancellationToken);
        if (comment is null) throw new NotFoundException("Comment not found.");
        await EnsureActivityVisibleAsync(comment.ActivityId, viewerId, cancellationToken);
        var commentAuthorBlocked = await dbContext.UserBlocks.AsNoTracking().AnyAsync(block =>
            (block.BlockerId == viewerId && block.BlockedUserId == comment.AuthorId)
            || (block.BlockerId == comment.AuthorId && block.BlockedUserId == viewerId), cancellationToken);
        if (commentAuthorBlocked) throw new NotFoundException("Comment not found.");
        if (isLiked && comment.AuthorId == viewerId)
            throw new ValidationException("You cannot like your own comment.");

        if (isLiked)
        {
            SocialNotification? commentLikeNotification = null;
            await dbContext.Database.ExecuteInRetriableTransactionAsync(async transactionToken =>
            {
                commentLikeNotification = null;
                var inserted = await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO social_comment_likes ("Id", "CommentId", "UserId", "CreatedAt")
                    VALUES ({Guid.NewGuid()}, {commentId}, {viewerId}, {DateTime.UtcNow})
                    ON CONFLICT ("CommentId", "UserId") DO NOTHING;
                    """, transactionToken);
                if (inserted > 0
                    && comment.AuthorId != viewerId
                    && !await BotNotificationGuard.IsBotActorAsync(dbContext, viewerId, transactionToken))
                {
                    commentLikeNotification = SocialNotification.Create(
                        comment.AuthorId, viewerId, "CommentLike", comment.ActivityId, commentId, null, DateTime.UtcNow);
                    dbContext.SocialNotifications.Add(commentLikeNotification);
                    await dbContext.SaveChangesAsync(transactionToken);
                }
            }, cancellationToken);
            if (commentLikeNotification is not null)
                await pushNotifier.NotifyAsync([commentLikeNotification], cancellationToken);
        }
        else
        {
            await dbContext.SocialCommentLikes
                .Where(like => like.CommentId == commentId && like.UserId == viewerId)
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    public async Task ReportAsync(
        string targetType, Guid targetId, string reason, string? details, CancellationToken cancellationToken = default)
    {
        var viewerId = GetViewerId();
        if (string.IsNullOrWhiteSpace(targetType)) throw new ValidationException("Report target type is required.");
        var normalizedType = targetType.Trim();
        switch (normalizedType)
        {
            case "Activity":
                await EnsureActivityVisibleAsync(targetId, viewerId, cancellationToken);
                break;
            case "Comment":
                var reportableComment = await (
                    from comment in dbContext.SocialComments.AsNoTracking()
                    join author in dbContext.Users.AsNoTracking() on comment.AuthorId equals author.Id
                    where comment.Id == targetId && !comment.IsDeleted && author.IsActive
                    select new { comment.ActivityId, comment.AuthorId }
                ).FirstOrDefaultAsync(cancellationToken);
                if (reportableComment is null) throw new NotFoundException("Comment not found.");
                if (await IsBlockedEitherWayAsync(viewerId, reportableComment.AuthorId, cancellationToken))
                    throw new NotFoundException("Comment not found.");
                await EnsureActivityVisibleAsync(reportableComment.ActivityId, viewerId, cancellationToken);
                break;
            case "User":
                if (targetId == viewerId) throw new ValidationException("You cannot report yourself.");
                if (!await dbContext.Users.AsNoTracking().AnyAsync(user => user.Id == targetId && user.IsActive, cancellationToken)
                    || await IsBlockedEitherWayAsync(viewerId, targetId, cancellationToken))
                    throw new NotFoundException("User not found.");
                break;
            default:
                throw new ValidationException("Unsupported report target type.");
        }

        var targetAuthorId = normalizedType switch
        {
            "Activity" => await dbContext.SocialActivities.AsNoTracking()
                .Where(item => item.Id == targetId).Select(item => (Guid?)item.ActorId).FirstOrDefaultAsync(cancellationToken),
            "Comment" => await dbContext.SocialComments.AsNoTracking()
                .Where(item => item.Id == targetId && !item.IsDeleted).Select(item => (Guid?)item.AuthorId).FirstOrDefaultAsync(cancellationToken),
            "User" => targetId,
            _ => null
        };
        if (targetAuthorId == viewerId) throw new ValidationException("You cannot report your own content.");

        var now = DateTime.UtcNow;
        var duplicate = await dbContext.SocialReports.AsNoTracking().AnyAsync(report =>
            report.ReporterId == viewerId && report.TargetType == normalizedType && report.TargetId == targetId
            && report.CreatedAt >= now.AddDays(-1), cancellationToken);
        if (duplicate) throw new ValidationException("You have already reported this target recently.");

        var dailyCount = await dbContext.SocialReports.AsNoTracking().CountAsync(report =>
            report.ReporterId == viewerId && report.CreatedAt >= now.AddDays(-1), cancellationToken);
        if (dailyCount >= 20) throw new ValidationException("Daily report limit reached.");

        dbContext.SocialReports.Add(SocialReport.Create(viewerId, normalizedType, targetId, reason, details, now));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private Task<bool> IsBlockedEitherWayAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        dbContext.UserBlocks.AsNoTracking().AnyAsync(block =>
            (block.BlockerId == first && block.BlockedUserId == second)
            || (block.BlockerId == second && block.BlockedUserId == first), cancellationToken);

    private Guid GetViewerId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
            throw new AuthenticationException("Authentication is required.");
        return userId;
    }

    private async Task EnsureActivityVisibleAsync(Guid activityId, Guid viewerId, CancellationToken cancellationToken)
    {
        var activity = await (
            from item in dbContext.SocialActivities.AsNoTracking()
            join actor in dbContext.Users.AsNoTracking() on item.ActorId equals actor.Id
            where item.Id == activityId && !item.IsDeleted && actor.IsActive
            select new { item.ActorId, item.ActivityType }
        ).FirstOrDefaultAsync(cancellationToken);
        if (activity is null) throw new NotFoundException("Activity not found.");
        if (activity.ActorId == viewerId) return;

        var blocked = await dbContext.UserBlocks.AsNoTracking().AnyAsync(block =>
            (block.BlockerId == viewerId && block.BlockedUserId == activity.ActorId)
            || (block.BlockerId == activity.ActorId && block.BlockedUserId == viewerId), cancellationToken);
        if (blocked) throw new NotFoundException("Activity not found.");
        if (await dbContext.IsNamedInAsync(activityId, activity.ActivityType, viewerId, cancellationToken)) return;

        var privacy = await dbContext.UserPrivacySettings.AsNoTracking()
            .Where(settings => settings.UserId == activity.ActorId)
            .Select(settings => new { settings.IsPrivate, settings.ShowWatched, settings.ShowRatings, settings.ShowFavorites, settings.ShowReviews })
            .FirstOrDefaultAsync(cancellationToken);
        if (privacy?.IsPrivate == true && !await dbContext.UserFollows.AsNoTracking().AnyAsync(
            follow => follow.FollowerId == viewerId && follow.FollowedUserId == activity.ActorId
                && follow.Status == UserFollowStatus.Accepted, cancellationToken))
            throw new NotFoundException("Activity not found.");

        var visible = privacy is null || (activity.ActivityType switch
        {
            SocialActivityType.WatchedMovie or SocialActivityType.WatchedEpisode => privacy.ShowWatched,
            SocialActivityType.RatedMovie or SocialActivityType.RatedTvShow or SocialActivityType.RatedEpisode => privacy.ShowRatings,
            SocialActivityType.FavoritedMovie or SocialActivityType.FavoritedTvShow => privacy.ShowFavorites,
            // Shared by hand every time, so only the private account and blocking rules apply.
            SocialActivityType.PickedTogether or SocialActivityType.AwardPicks => true,
            _ => privacy.ShowReviews
        });
        if (!visible) throw new NotFoundException("Activity not found.");
    }
}
