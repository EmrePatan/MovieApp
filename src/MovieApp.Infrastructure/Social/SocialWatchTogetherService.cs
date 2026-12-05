using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

/// <summary>
/// Both changes lock the room row when it still exists, which keeps them in line with the consent
/// switch on the room's result screen.
/// </summary>
public sealed class SocialWatchTogetherService(ApplicationDbContext dbContext, ICurrentUser currentUser)
    : ISocialWatchTogetherService
{
    public async Task DeletePostAsync(Guid activityId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            var roomId = await (
                from post in dbContext.WatchTogetherPosts
                join item in dbContext.SocialActivities on post.ActivityId equals item.Id
                where item.Id == activityId && item.ActorId == userId
                select (Guid?)post.RoomId).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Activity not found.");
            await LockRoomAsync(roomId, ct);

            // The post row stays so the same room cannot be shared again; the names go.
            var activity = await dbContext.SocialActivities.FirstAsync(item => item.Id == activityId, ct);
            activity.Retract();
            await dbContext.SaveChangesAsync(ct);
            await dbContext.WatchTogetherPostMembers
                .Where(member => member.ActivityId == activityId)
                .ExecuteDeleteAsync(ct);
        }, cancellationToken);
    }

    public async Task RemoveMyNameAsync(Guid activityId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            var roomId = await dbContext.WatchTogetherPosts.AsNoTracking()
                .Where(post => post.ActivityId == activityId)
                .Select(post => (Guid?)post.RoomId)
                .FirstOrDefaultAsync(ct);
            if (roomId is null)
            {
                return;
            }

            await LockRoomAsync(roomId.Value, ct);
            var removed = await dbContext.WatchTogetherPostMembers
                .Where(member => member.ActivityId == activityId && member.UserId == userId)
                .ExecuteDeleteAsync(ct);
            if (removed > 0)
            {
                await dbContext.WatchRoomParticipants
                    .Where(participant => participant.RoomId == roomId && participant.UserId == userId)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(participant => participant.ShowNameInPost, false), ct);
            }
        }, cancellationToken);
    }

    private Task<int> LockRoomAsync(Guid roomId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM watch_rooms WHERE "Id" = {roomId} FOR UPDATE""", cancellationToken);

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
            throw new AuthenticationException("Authentication is required.");
        return userId;
    }
}
