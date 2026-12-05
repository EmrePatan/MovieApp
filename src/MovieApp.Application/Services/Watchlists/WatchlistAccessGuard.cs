using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

/// <summary>Shared-list access rules: owner or active member can read and edit items, only the owner manages the list.</summary>
public static class WatchlistAccessGuard
{
    public const string NotFoundMessage = "The requested watchlist was not found.";

    public const string OwnerOnlyMessage = "Only the list owner can do this.";

    public static async Task<WatchlistAccess> RequireAccessAsync(
        IWatchlistRepository watchlistRepository,
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken) =>
        await watchlistRepository.GetAccessAsync(userId, watchlistId, cancellationToken)
        ?? throw new NotFoundException(NotFoundMessage);

    /// <summary>
    /// The error for a user who is not the owner: 403 for a member (they can see the list), 404 for anyone else,
    /// so outsiders learn nothing about the list.
    /// </summary>
    public static async Task<Exception> NotOwnerErrorAsync(
        IWatchlistRepository watchlistRepository,
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken) =>
        await watchlistRepository.GetAccessAsync(userId, watchlistId, cancellationToken) is not null
            ? new ForbiddenException(OwnerOnlyMessage)
            : new NotFoundException(NotFoundMessage);
}
