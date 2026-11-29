using Microsoft.EntityFrameworkCore;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

internal static class BotNotificationGuard
{
    public static async Task<bool> IsBotActorAsync(
        ApplicationDbContext dbContext,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty)
        {
            return false;
        }

        return await dbContext.Users.AsNoTracking()
            .AnyAsync(user => user.Id == actorUserId && user.IsBot, cancellationToken);
    }
}
