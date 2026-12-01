using Microsoft.EntityFrameworkCore;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

internal static class WatchTogetherMembership
{
    /// <summary>
    /// Someone named in a shared room result can always open it, even when the sharer's account is
    /// private: that is where they remove their name. Blocking still applies.
    /// </summary>
    public static async Task<bool> IsNamedInAsync(
        this ApplicationDbContext dbContext,
        Guid activityId,
        SocialActivityType activityType,
        Guid viewerId,
        CancellationToken cancellationToken) =>
        activityType == SocialActivityType.PickedTogether
        && await dbContext.WatchTogetherPostMembers.AsNoTracking().AnyAsync(
            member => member.ActivityId == activityId && member.UserId == viewerId, cancellationToken);
}
