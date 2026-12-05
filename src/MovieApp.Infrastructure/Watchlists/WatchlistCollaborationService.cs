using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Application.Services.Identity;
using MovieApp.Application.Services.Social;
using MovieApp.Application.Services.Watchlists;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Social;

namespace MovieApp.Infrastructure.Watchlists;

public sealed partial class WatchlistCollaborationService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    ISocialPushNotifier pushNotifier,
    IUserAvatarPresentationService avatarPresentationService,
    ILogger<WatchlistCollaborationService> logger) : IWatchlistCollaborationService, IWatchlistCollaborationSupport
{
    /// <summary>
    /// One "added a title" notification per member, adder and list in this window while it is unread:
    /// adding ten films in a row sends one push, not ten.
    /// </summary>
    public static readonly TimeSpan ItemAddedQuietWindow = TimeSpan.FromHours(6);

    // "User not found" for every reason an invite cannot reach someone, so a block is never revealed.
    private const string UserNotFoundMessage = "User not found.";

    public async Task<WatchlistMembersResult> GetMembersAsync(
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        var viewerId = GetUserId();
        var watchlist = await GetAccessibleWatchlistAsync(viewerId, watchlistId, cancellationToken);
        var isOwner = watchlist.UserId == viewerId;

        var rows = await dbContext.WatchlistMembers.AsNoTracking()
            .Where(member => member.WatchlistId == watchlistId
                && member.User.IsActive
                && (isOwner || member.Status == WatchlistMemberStatus.Active))
            .OrderBy(member => member.InvitedAtUtc)
            .Select(member => new
            {
                member.UserId,
                member.User.UserName,
                member.User.DisplayName,
                member.Status,
                member.InvitedAtUtc,
                member.JoinedAtUtc,
            })
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(row => row.UserId).Append(watchlist.UserId).Distinct().ToArray();
        var blocked = await GetBlockedPeersAsync(viewerId, userIds, cancellationToken);
        var avatars = await avatarPresentationService.GetForUsersAsync(userIds, cancellationToken);
        var owners = await GetOwnersAsync([watchlistId], cancellationToken);

        var members = rows.Select(row =>
        {
            var status = row.Status == WatchlistMemberStatus.Active
                ? WatchlistMemberStatuses.Active
                : WatchlistMemberStatuses.Pending;
            return blocked.Contains(row.UserId)
                ? new WatchlistMemberResult(null, null, null, null, status, row.InvitedAtUtc, row.JoinedAtUtc, true)
                : new WatchlistMemberResult(
                    row.UserId,
                    row.UserName,
                    row.DisplayName,
                    avatars.TryGetValue(row.UserId, out var avatar) ? avatar.EffectiveAvatarUrl : null,
                    status,
                    row.InvitedAtUtc,
                    row.JoinedAtUtc,
                    false);
        }).ToList();

        return new WatchlistMembersResult(
            watchlistId,
            isOwner ? WatchlistRoles.Owner : WatchlistRoles.Member,
            owners[watchlistId],
            members,
            WatchlistMember.MaxPeoplePerList);
    }

    public async Task InviteAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken = default)
    {
        var ownerId = GetUserId();
        if (userId == Guid.Empty || userId == ownerId)
        {
            throw new ValidationException("You cannot invite this user.");
        }

        await RequireOwnerAsync(ownerId, watchlistId, cancellationToken);

        SocialNotification? inviteNotification = null;
        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            inviteNotification = null;
            dbContext.ChangeTracker.Clear();

            // Same pair lock as Follow/Block: a block between the two cannot slip in mid-invite.
            await SocialPairLock.AcquireAsync(dbContext, ownerId, userId, ct);
            await AcquireWatchlistLockAsync(watchlistId, ct);

            // Re-read under the lock: the list may have been deleted since the check above.
            if (!await dbContext.Watchlists.AnyAsync(
                    watchlist => watchlist.Id == watchlistId && watchlist.UserId == ownerId,
                    ct))
            {
                throw new NotFoundException(WatchlistAccessGuard.NotFoundMessage);
            }

            if (!await dbContext.Users.AnyAsync(user => user.Id == userId && user.IsActive, ct)
                || await IsBlockedEitherWayAsync(ownerId, userId, ct))
            {
                throw new NotFoundException(UserNotFoundMessage);
            }

            var existing = await dbContext.WatchlistMembers.AnyAsync(
                member => member.WatchlistId == watchlistId && member.UserId == userId,
                ct);
            if (existing)
            {
                return;
            }

            var followsOwner = await dbContext.UserFollows.AnyAsync(
                follow => follow.FollowerId == userId
                    && follow.FollowedUserId == ownerId
                    && follow.Status == UserFollowStatus.Accepted,
                ct);
            if (!followsOwner)
            {
                throw new ConflictException(
                    "You can only invite people who follow you.",
                    "WatchlistInviteRequiresFollower");
            }

            // Nobody joins a list where they have a block with someone already on it.
            var activeMemberIds = dbContext.WatchlistMembers
                .Where(member => member.WatchlistId == watchlistId && member.Status == WatchlistMemberStatus.Active)
                .Select(member => member.UserId);
            var blockedWithMember = await dbContext.UserBlocks.AnyAsync(
                block => (block.BlockerId == userId && activeMemberIds.Contains(block.BlockedUserId))
                    || (block.BlockedUserId == userId && activeMemberIds.Contains(block.BlockerId)),
                ct);
            if (blockedWithMember)
            {
                throw new NotFoundException(UserNotFoundMessage);
            }

            var people = 1 + await dbContext.WatchlistMembers.CountAsync(
                member => member.WatchlistId == watchlistId,
                ct);
            if (people >= WatchlistMember.MaxPeoplePerList)
            {
                throw new ConflictException(
                    $"A shared list can have at most {WatchlistMember.MaxPeoplePerList} people.",
                    "WatchlistFull");
            }

            var now = DateTime.UtcNow;
            dbContext.WatchlistMembers.Add(WatchlistMember.Invite(watchlistId, userId, ownerId, now));
            inviteNotification = SocialNotification.Create(
                userId, ownerId, SocialPushText.WatchlistInvite, null, null, null, now, watchlistId);
            dbContext.SocialNotifications.Add(inviteNotification);
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        if (inviteNotification is not null)
        {
            await pushNotifier.NotifyAsync([inviteNotification], cancellationToken);
        }
    }

    public async Task RemoveMemberAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken = default)
    {
        var viewerId = GetUserId();
        var ownerId = await dbContext.Watchlists.AsNoTracking()
            .Where(watchlist => watchlist.Id == watchlistId)
            .Select(watchlist => (Guid?)watchlist.UserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (userId == viewerId)
        {
            if (ownerId == viewerId)
            {
                throw new ValidationException("The owner cannot leave their own list. Delete it instead.");
            }

            // Leaving (or declining) a list you are not on is a no-op, and tells nothing about the list.
            await DeleteMembershipAsync(watchlistId, viewerId, cancellationToken);
            return;
        }

        if (ownerId != viewerId)
        {
            var isMember = ownerId is not null && await dbContext.WatchlistMembers.AsNoTracking().AnyAsync(
                member => member.WatchlistId == watchlistId
                    && member.UserId == viewerId
                    && member.Status == WatchlistMemberStatus.Active,
                cancellationToken);
            throw isMember
                ? new ForbiddenException(WatchlistAccessGuard.OwnerOnlyMessage)
                : new NotFoundException(WatchlistAccessGuard.NotFoundMessage);
        }

        await DeleteMembershipAsync(watchlistId, userId, cancellationToken);
    }

    public async Task<IReadOnlyList<WatchlistInvitationResult>> GetInvitationsAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var rows = await dbContext.WatchlistMembers.AsNoTracking()
            .Where(member => member.UserId == userId
                && member.Status == WatchlistMemberStatus.Pending
                && member.Watchlist.User.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == member.Watchlist.UserId)
                    || (block.BlockerId == member.Watchlist.UserId && block.BlockedUserId == userId)))
            .OrderByDescending(member => member.InvitedAtUtc)
            .Select(member => new
            {
                member.WatchlistId,
                member.Watchlist.Name,
                member.InvitedAtUtc,
                ItemCount = member.Watchlist.Items.Count,
            })
            .ToListAsync(cancellationToken);

        var owners = await GetOwnersAsync(rows.Select(row => row.WatchlistId).ToArray(), cancellationToken);
        return rows
            .Where(row => owners.ContainsKey(row.WatchlistId))
            .Select(row => new WatchlistInvitationResult(
                row.WatchlistId,
                row.Name,
                owners[row.WatchlistId],
                row.ItemCount,
                row.InvitedAtUtc))
            .ToList();
    }

    public async Task AcceptInvitationAsync(Guid watchlistId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        SocialNotification? acceptedNotification = null;

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            acceptedNotification = null;
            dbContext.ChangeTracker.Clear();
            await AcquireWatchlistLockAsync(watchlistId, ct);

            var member = await dbContext.WatchlistMembers
                .Include(item => item.Watchlist)
                .FirstOrDefaultAsync(item => item.WatchlistId == watchlistId && item.UserId == userId, ct)
                ?? throw new NotFoundException("Invitation not found.");

            if (member.Status == WatchlistMemberStatus.Active)
            {
                return;
            }

            var ownerId = member.Watchlist.UserId;
            if (await IsBlockedEitherWayAsync(userId, ownerId, ct))
            {
                throw new NotFoundException("Invitation not found.");
            }

            var now = DateTime.UtcNow;
            member.Accept(now);
            acceptedNotification = SocialNotification.Create(
                ownerId, userId, SocialPushText.WatchlistInviteAccepted, null, null, null, now, watchlistId);
            dbContext.SocialNotifications.Add(acceptedNotification);
            await MarkInviteNotificationsReadAsync(watchlistId, userId, now, ct);
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        if (acceptedNotification is not null)
        {
            await pushNotifier.NotifyAsync([acceptedNotification], cancellationToken);
        }
    }

    public async Task DeclineInvitationAsync(Guid watchlistId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        await dbContext.WatchlistMembers
            .Where(member => member.WatchlistId == watchlistId
                && member.UserId == userId
                && member.Status == WatchlistMemberStatus.Pending)
            .ExecuteDeleteAsync(cancellationToken);
        await DeleteInviteNotificationsAsync(watchlistId, userId, cancellationToken);
    }

    public async Task NotifyItemAddedAsync(
        Guid watchlistId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        List<SocialNotification> created;
        try
        {
            var now = DateTime.UtcNow;
            var quietSince = now - ItemAddedQuietWindow;
            var ownerId = await dbContext.Watchlists.AsNoTracking()
                .Where(watchlist => watchlist.Id == watchlistId)
                .Select(watchlist => (Guid?)watchlist.UserId)
                .FirstOrDefaultAsync(cancellationToken);
            if (ownerId is null)
            {
                return;
            }

            var candidateIds = await dbContext.WatchlistMembers.AsNoTracking()
                .Where(member => member.WatchlistId == watchlistId && member.Status == WatchlistMemberStatus.Active)
                .Select(member => member.UserId)
                .ToListAsync(cancellationToken);
            candidateIds.Add(ownerId.Value);
            candidateIds.Remove(actorUserId);

            var recipients = await dbContext.Users.AsNoTracking()
                .Where(user => candidateIds.Contains(user.Id)
                    && user.Id != actorUserId
                    && user.IsActive
                    && !dbContext.UserBlocks.Any(block =>
                        (block.BlockerId == user.Id && block.BlockedUserId == actorUserId)
                        || (block.BlockerId == actorUserId && block.BlockedUserId == user.Id))
                    && !dbContext.SocialNotifications.Any(notification =>
                        notification.RecipientId == user.Id
                        && notification.ActorId == actorUserId
                        && notification.WatchlistId == watchlistId
                        && notification.NotificationType == SocialPushText.WatchlistItemAdded
                        && notification.ReadAt == null
                        && notification.CreatedAt > quietSince))
                .Select(user => user.Id)
                .ToListAsync(cancellationToken);

            if (recipients.Count == 0)
            {
                return;
            }

            created = recipients
                .Select(recipientId => SocialNotification.Create(
                    recipientId, actorUserId, SocialPushText.WatchlistItemAdded, null, null, null, now, watchlistId))
                .ToList();
            dbContext.SocialNotifications.AddRange(created);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
                                          || !cancellationToken.IsCancellationRequested)
        {
            // The item is already saved; a lost notification must not fail the add.
            LogItemAddedNotificationFailed(logger, exception, watchlistId);
            return;
        }

        await pushNotifier.NotifyAsync(created, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, WatchlistItemAdderResult>> GetItemAddersAsync(
        Guid viewerUserId,
        IReadOnlyCollection<Guid> adderUserIds,
        CancellationToken cancellationToken = default)
    {
        if (adderUserIds.Count == 0)
        {
            return new Dictionary<Guid, WatchlistItemAdderResult>();
        }

        var people = await GetPeopleAsync(adderUserIds, cancellationToken);
        var blocked = await GetBlockedPeersAsync(viewerUserId, adderUserIds, cancellationToken);
        return people.ToDictionary(
            pair => pair.Key,
            pair => blocked.Contains(pair.Key) ? WatchlistItemAdderResult.Hidden : WatchlistItemAdderResult.From(pair.Value));
    }

    public async Task<IReadOnlyDictionary<Guid, WatchlistPersonResult>> GetOwnersAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        CancellationToken cancellationToken = default)
    {
        if (watchlistIds.Count == 0)
        {
            return new Dictionary<Guid, WatchlistPersonResult>();
        }

        var ownerByList = await dbContext.Watchlists.AsNoTracking()
            .Where(watchlist => watchlistIds.Contains(watchlist.Id))
            .Select(watchlist => new { watchlist.Id, watchlist.UserId })
            .ToDictionaryAsync(row => row.Id, row => row.UserId, cancellationToken);
        var people = await GetPeopleAsync(ownerByList.Values.Distinct().ToArray(), cancellationToken);

        return ownerByList
            .Where(pair => people.ContainsKey(pair.Value))
            .ToDictionary(pair => pair.Key, pair => people[pair.Value]);
    }

    private async Task<Dictionary<Guid, WatchlistPersonResult>> GetPeopleAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var users = await dbContext.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.IsActive)
            .Select(user => new { user.Id, user.UserName, user.DisplayName })
            .ToListAsync(cancellationToken);
        if (users.Count == 0)
        {
            return [];
        }

        var avatars = await avatarPresentationService.GetForUsersAsync(
            users.Select(user => user.Id).ToArray(),
            cancellationToken);
        return users.ToDictionary(
            user => user.Id,
            user => new WatchlistPersonResult(
                user.Id,
                user.UserName,
                user.DisplayName,
                avatars.TryGetValue(user.Id, out var avatar) ? avatar.EffectiveAvatarUrl : null));
    }

    private async Task<HashSet<Guid>> GetBlockedPeersAsync(
        Guid viewerId,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.UserBlocks.AsNoTracking()
            .Where(block => (block.BlockerId == viewerId && userIds.Contains(block.BlockedUserId))
                || (block.BlockedUserId == viewerId && userIds.Contains(block.BlockerId)))
            .Select(block => block.BlockerId == viewerId ? block.BlockedUserId : block.BlockerId)
            .ToListAsync(cancellationToken);
        return [.. rows];
    }

    private async Task<Watchlist> GetAccessibleWatchlistAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken) =>
        await dbContext.Watchlists.AsNoTracking()
            .FirstOrDefaultAsync(
                watchlist => watchlist.Id == watchlistId
                    && (watchlist.UserId == userId
                        || watchlist.Members.Any(member => member.UserId == userId
                            && member.Status == WatchlistMemberStatus.Active)),
                cancellationToken)
        ?? throw new NotFoundException(WatchlistAccessGuard.NotFoundMessage);

    private async Task RequireOwnerAsync(Guid userId, Guid watchlistId, CancellationToken cancellationToken)
    {
        var watchlist = await GetAccessibleWatchlistAsync(userId, watchlistId, cancellationToken);
        if (watchlist.UserId != userId)
        {
            throw new ForbiddenException(WatchlistAccessGuard.OwnerOnlyMessage);
        }
    }

    private async Task DeleteMembershipAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken)
    {
        await dbContext.WatchlistMembers
            .Where(member => member.WatchlistId == watchlistId && member.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await DeleteInviteNotificationsAsync(watchlistId, userId, cancellationToken);
    }

    /// <summary>An invite that no longer exists must not sit in the inbox with an accept button.</summary>
    private Task<int> DeleteInviteNotificationsAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.SocialNotifications
            .Where(notification => notification.RecipientId == userId
                && notification.WatchlistId == watchlistId
                && notification.NotificationType == SocialPushText.WatchlistInvite)
            .ExecuteDeleteAsync(cancellationToken);

    private async Task MarkInviteNotificationsReadAsync(
        Guid watchlistId,
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var invites = await dbContext.SocialNotifications
            .Where(notification => notification.RecipientId == userId
                && notification.WatchlistId == watchlistId
                && notification.NotificationType == SocialPushText.WatchlistInvite
                && notification.ReadAt == null)
            .ToListAsync(cancellationToken);
        foreach (var invite in invites)
        {
            invite.MarkRead(utcNow);
        }
    }

    /// <summary>Serializes invites and accepts on one list so the people cap holds under concurrent requests.</summary>
    private Task<int> AcquireWatchlistLockAsync(Guid watchlistId, CancellationToken cancellationToken)
    {
        var lockKey = $"watchlist-members:{watchlistId:N}";
        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            cancellationToken);
    }

    private Task<bool> IsBlockedEitherWayAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken) =>
        dbContext.UserBlocks.AnyAsync(
            block => (block.BlockerId == firstUserId && block.BlockedUserId == secondUserId)
                || (block.BlockerId == secondUserId && block.BlockedUserId == firstUserId),
            cancellationToken);

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }

    [LoggerMessage(
        EventId = 7431,
        Level = LogLevel.Warning,
        Message = "Watchlist item-added notification failed for watchlist {WatchlistId}")]
    private static partial void LogItemAddedNotificationFailed(ILogger logger, Exception exception, Guid watchlistId);
}
