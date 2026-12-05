using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Caching;
using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

/// <summary>What follows an item being added to or removed from a list someone can open.</summary>
internal static class WatchlistItemSideEffects
{
    public static async Task AfterChangeAsync(
        WatchlistAccess access,
        Guid actorUserId,
        bool itemAdded,
        IUserAnalyticsCacheInvalidator analyticsCacheInvalidator,
        IServiceScopeFactory? analyticsScopeFactory,
        IWatchlistCollaborationSupport? collaborationSupport,
        CancellationToken cancellationToken)
    {
        await BackgroundAnalyticsInvalidation.RunAsync(
            analyticsCacheInvalidator,
            analyticsScopeFactory,
            actorUserId,
            cancellationToken);

        // The list's items count toward the owner's stats, so a member's change refreshes the owner too.
        var ownerUserId = access.Watchlist.UserId;
        if (ownerUserId != actorUserId)
        {
            await BackgroundAnalyticsInvalidation.RunAsync(
                analyticsCacheInvalidator,
                analyticsScopeFactory,
                ownerUserId,
                cancellationToken);
        }

        if (itemAdded && access.IsShared && collaborationSupport is not null)
        {
            await collaborationSupport.NotifyItemAddedAsync(access.Watchlist.Id, actorUserId, cancellationToken);
        }
    }
}
