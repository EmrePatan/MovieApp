using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.Social;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.WatchRooms;

/// <summary>
/// Sharing a room's matches to the feed. Both writes run under the room lock, so two people sharing at
/// once make one post and a consent change cannot slip past a share. What the post shows is built here
/// from the room; the client sends no names and no films.
/// </summary>
public sealed partial class WatchRoomService
{
    public async Task<WatchRoomView> SetPostConsentAsync(
        string inviteToken,
        string participantKey,
        bool showName,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var keyHash = HashKey(participantKey);
        var roomId = (await LoadByTokenAsync(inviteToken, cancellationToken)).Id;

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var participant = await dbContext.WatchRoomParticipants.FirstOrDefaultAsync(
                    p => p.RoomId == roomId && p.KeyHash == keyHash && p.UserId == userId, ct)
                ?? throw new NotFoundException("You are not in this room.");
            participant.ShowNameInPost = showName;

            // Consent stays live for as long as the room does, so it also changes a post already made.
            var post = await (
                from item in dbContext.WatchTogetherPosts
                join activity in dbContext.SocialActivities on item.ActivityId equals activity.Id
                where item.RoomId == roomId && !activity.IsDeleted && activity.ActorId != userId
                select new { item.ActivityId }).FirstOrDefaultAsync(ct);
            if (post is not null)
            {
                var member = await dbContext.WatchTogetherPostMembers.FirstOrDefaultAsync(
                    m => m.ActivityId == post.ActivityId && m.UserId == userId, ct);
                if (showName && member is null)
                {
                    dbContext.WatchTogetherPostMembers.Add(new WatchTogetherPostMember
                    {
                        ActivityId = post.ActivityId,
                        UserId = userId,
                        Slot = participant.Slot,
                    });
                }
                else if (!showName && member is not null)
                {
                    dbContext.WatchTogetherPostMembers.Remove(member);
                }
            }

            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        var room = await LoadByIdAsync(roomId, cancellationToken);
        return await ToViewWithPostAsync(room, FindViewer(room, participantKey), cancellationToken);
    }

    public async Task<WatchRoomPostShared> SharePostAsync(
        string inviteToken,
        string participantKey,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var keyHash = HashKey(participantKey);
        var roomId = (await LoadByTokenAsync(inviteToken, cancellationToken)).Id;
        var notifications = new List<SocialNotification>();

        var activityId = await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            notifications.Clear();
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var room = await LoadByIdAsync(roomId, ct);
            if (!room.Participants.Any(p => p.KeyHash == keyHash && p.UserId == userId))
            {
                throw new NotFoundException("You are not in this room.");
            }

            var existing = await FindPostAsync(roomId, ct);
            if (existing is not null)
            {
                if (existing.ActorId != userId)
                {
                    throw new ConflictException("This room was already shared.", "watch_room_already_shared");
                }

                // A repeat (double tap, lost response) gets the same post. A deleted one stays deleted.
                return existing.IsDeleted
                    ? throw new ConflictException(
                        "This room's post was deleted and cannot be shared again.", "watch_room_post_removed")
                    : existing.ActivityId;
            }

            var viewer = room.Participants.First(p => p.KeyHash == keyHash);
            var matches = ToView(room, viewer).Matches;
            var matchedIds = room.Candidates
                .Where(c => matches.Contains(c.Position))
                .OrderBy(c => c.Position)
                .Select(c => c.MovieId)
                .ToList();
            var known = await dbContext.Movies.AsNoTracking()
                .Where(movie => matchedIds.Contains(movie.Id))
                .Select(movie => movie.Id)
                .ToListAsync(ct);
            var movieIds = matchedIds.Where(known.Contains).ToList();
            if (movieIds.Count == 0)
            {
                throw new ConflictException("There is no match to share yet.", "watch_room_no_match");
            }

            var now = DateTime.UtcNow;
            var activity = SocialActivity.Create(
                userId, SocialActivityType.PickedTogether, roomId, movieIds[0], "Movie", now);

            var consentedIds = room.Participants
                .Where(p => p.ShowNameInPost && p.UserId is not null && p.UserId != userId)
                .Select(p => p.UserId!.Value)
                .ToList();
            var activeIds = await dbContext.Users.AsNoTracking()
                .Where(user => consentedIds.Contains(user.Id) && user.IsActive)
                .Select(user => user.Id)
                .ToListAsync(ct);
            var named = room.Participants
                .Where(p => p.UserId is Guid id && activeIds.Contains(id))
                .ToList();

            dbContext.SocialActivities.Add(activity);
            dbContext.WatchTogetherPosts.Add(new WatchTogetherPost
            {
                ActivityId = activity.Id,
                RoomId = roomId,
                ParticipantCount = room.Participants.Count,
                Films = movieIds
                    .Select((movieId, position) => new WatchTogetherPostFilm
                    {
                        ActivityId = activity.Id, Position = position, MovieId = movieId,
                    })
                    .ToList(),
                Members = named
                    .Select(p => new WatchTogetherPostMember
                    {
                        ActivityId = activity.Id, UserId = p.UserId!.Value, Slot = p.Slot,
                    })
                    .ToList(),
            });

            // They agreed earlier, but not necessarily to this moment: tell them, so they can step out.
            var blocked = await dbContext.UserBlocks.AsNoTracking()
                .Where(block => (block.BlockerId == userId && activeIds.Contains(block.BlockedUserId))
                    || (block.BlockedUserId == userId && activeIds.Contains(block.BlockerId)))
                .Select(block => block.BlockerId == userId ? block.BlockedUserId : block.BlockerId)
                .ToListAsync(ct);
            notifications.AddRange(activeIds.Except(blocked).Select(recipientId => SocialNotification.Create(
                recipientId, userId, SocialPushText.PickedTogetherNamed, activity.Id, null, null, now)));
            dbContext.SocialNotifications.AddRange(notifications);

            await dbContext.SaveChangesAsync(ct);
            return activity.Id;
        }, cancellationToken);

        if (notifications.Count > 0)
        {
            await pushNotifier.NotifyAsync(notifications, cancellationToken);
        }

        return new WatchRoomPostShared(activityId);
    }

    private sealed record ExistingPost(Guid ActivityId, Guid ActorId, bool IsDeleted);

    private Task<ExistingPost?> FindPostAsync(Guid roomId, CancellationToken cancellationToken) =>
        (from post in dbContext.WatchTogetherPosts.AsNoTracking()
         join activity in dbContext.SocialActivities.AsNoTracking() on post.ActivityId equals activity.Id
         where post.RoomId == roomId
         select new ExistingPost(activity.Id, activity.ActorId, activity.IsDeleted))
        .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Only a signed-in participant, in their own seat, learns about the room's post.</summary>
    private async Task<WatchRoomView> ToViewWithPostAsync(
        WatchRoom room,
        WatchRoomParticipant? viewer,
        CancellationToken cancellationToken)
    {
        var view = ToView(room, viewer);
        if (viewer?.UserId is not Guid userId || !currentUser.IsAuthenticated || currentUser.UserId != userId)
        {
            return view;
        }

        var post = await FindPostAsync(room.Id, cancellationToken);
        var visibleId = post is { IsDeleted: false } && await CanOpenAsync(post, userId, cancellationToken)
            ? post.ActivityId
            : (Guid?)null;
        var canShare = post is null && view.Matches.Count > 0;
        return view with
        {
            Post = new WatchRoomPostView(
                viewer.ShowNameInPost,
                canShare,
                IsShared: post is not null,
                visibleId,
                canShare ? await NamedOthersAsync(room, userId, cancellationToken) : []),
        };
    }

    private async Task<IReadOnlyList<string>> NamedOthersAsync(
        WatchRoom room, Guid viewerId, CancellationToken cancellationToken)
    {
        var consented = room.Participants
            .Where(p => p.ShowNameInPost && p.UserId is not null && p.UserId != viewerId)
            .OrderBy(p => p.Slot)
            .Select(p => p.UserId!.Value)
            .ToList();
        if (consented.Count == 0)
        {
            return [];
        }

        var names = await dbContext.Users.AsNoTracking()
            .Where(user => consented.Contains(user.Id) && user.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == viewerId && block.BlockedUserId == user.Id)
                    || (block.BlockerId == user.Id && block.BlockedUserId == viewerId)))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);
        return consented.Where(names.ContainsKey).Select(id => names[id]).ToList();
    }

    private async Task<bool> CanOpenAsync(ExistingPost post, Guid userId, CancellationToken cancellationToken)
    {
        if (post.ActorId == userId)
        {
            return true;
        }

        return await dbContext.Users.AsNoTracking().AnyAsync(
            actor => actor.Id == post.ActorId && actor.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == actor.Id)
                    || (block.BlockerId == actor.Id && block.BlockedUserId == userId))
                && (!dbContext.UserPrivacySettings.Any(s => s.UserId == actor.Id && s.IsPrivate)
                    || dbContext.UserFollows.Any(follow => follow.FollowerId == userId
                        && follow.FollowedUserId == actor.Id && follow.Status == UserFollowStatus.Accepted)
                    || dbContext.WatchTogetherPostMembers.Any(member =>
                        member.ActivityId == post.ActivityId && member.UserId == userId)),
            cancellationToken);
    }
}
