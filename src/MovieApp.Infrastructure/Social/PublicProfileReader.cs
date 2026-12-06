using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Models.Library;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Identity;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

/// <summary>
/// Reads one member's public web profile. This is the only place that decides what the
/// public web may see, so every rule from <see cref="UserPrivacySettings"/> lives here:
/// opt-in flag, private account, watched/favorites visibility, shelf selection.
/// </summary>
public sealed class PublicProfileReader(
    ApplicationDbContext dbContext,
    ILibraryRepository libraryRepository,
    IUserAvatarPresentationService avatarPresentationService) : IPublicProfileReader
{
    private const int ShelfSize = 24;

    public async Task<PublicProfileData?> FindByHandleAsync(
        string handle,
        CancellationToken cancellationToken = default)
    {
        if (!PublicProfileHandle.TryNormalize(handle, out var normalized))
        {
            return null;
        }

        var row = await EligibleProfiles(normalized)
            .Select(settings => new
            {
                Id = settings.UserId,
                settings.PublicHandle,
                settings.ShowWatched,
                settings.ShowFavorites,
                settings.PublicShelfMask,
            }).FirstOrDefaultAsync(cancellationToken);
        if (row is null || row.PublicHandle is null)
        {
            return null;
        }

        var userId = row.Id;
        var displayName = await dbContext.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.DisplayName)
            .FirstAsync(cancellationToken);
        var followersCount = await (
            from follow in dbContext.UserFollows.AsNoTracking()
            join follower in dbContext.Users.AsNoTracking() on follow.FollowerId equals follower.Id
            where follow.FollowedUserId == userId && follow.Status == UserFollowStatus.Accepted && follower.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == follower.Id)
                    || (block.BlockerId == follower.Id && block.BlockedUserId == userId))
            select follow.Id
        ).CountAsync(cancellationToken);
        var followingCount = await (
            from follow in dbContext.UserFollows.AsNoTracking()
            join followed in dbContext.Users.AsNoTracking() on follow.FollowedUserId equals followed.Id
            where follow.FollowerId == userId && follow.Status == UserFollowStatus.Accepted && followed.IsActive
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == followed.Id)
                    || (block.BlockerId == followed.Id && block.BlockedUserId == userId))
            select follow.Id
        ).CountAsync(cancellationToken);

        var avatar = await avatarPresentationService.GetForUserAsync(userId, cancellationToken);

        var shelves = new List<PublicProfileShelf>();
        foreach (var (flag, _) in PublicProfileShelfNames.All)
        {
            if ((row.PublicShelfMask & (int)flag) == 0 || !IsShelfAllowed(flag, row.ShowWatched, row.ShowFavorites))
            {
                continue;
            }

            var items = await LoadShelfAsync(userId, flag, cancellationToken);
            if (items.Count > 0)
            {
                shelves.Add(new PublicProfileShelf(flag, items));
            }
        }

        return new PublicProfileData(
            userId,
            row.PublicHandle,
            displayName,
            avatar.EffectiveAvatarUrl,
            followersCount,
            followingCount,
            row.ShowWatched,
            shelves);
    }

    public async Task<Guid?> ResolveUserIdAsync(
        string handle,
        Guid? viewerId,
        CancellationToken cancellationToken = default)
    {
        if (!PublicProfileHandle.TryNormalize(handle, out var normalized))
        {
            return null;
        }

        var profiles = EligibleProfiles(normalized);
        if (viewerId is Guid viewer)
        {
            profiles = profiles.Where(settings => !dbContext.UserBlocks.Any(block =>
                (block.BlockerId == viewer && block.BlockedUserId == settings.UserId)
                || (block.BlockerId == settings.UserId && block.BlockedUserId == viewer)));
        }

        return await profiles
            .Select(settings => (Guid?)settings.UserId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The single eligibility rule for the public web: opted in, account not private, member active,
    /// not a synthetic actor. Every public read goes through it.
    /// </summary>
    private IQueryable<UserPrivacySettings> EligibleProfiles(string normalizedHandle) =>
        dbContext.UserPrivacySettings.AsNoTracking().Where(settings =>
            settings.PublicProfileEnabled
            && !settings.IsPrivate
            && settings.PublicHandle == normalizedHandle
            && dbContext.Users.Any(user => user.Id == settings.UserId && user.IsActive && !user.IsBot));

    /// <summary>
    /// Watched / watching / watchlist follow "show watched"; the liked shelf follows "show favorites".
    /// Same split the in-app profile uses.
    /// </summary>
    private static bool IsShelfAllowed(PublicProfileShelves shelf, bool showWatched, bool showFavorites) =>
        shelf == PublicProfileShelves.Liked ? showFavorites : showWatched;

    private async Task<IReadOnlyList<PublicProfileShelfItem>> LoadShelfAsync(
        Guid userId,
        PublicProfileShelves shelf,
        CancellationToken cancellationToken)
    {
        var request = new LibraryPageRequest(1, ShelfSize, ShelfSize + 1, null, LibraryCountMode.Skip);
        var (items, _) = shelf switch
        {
            PublicProfileShelves.Watching => await libraryRepository.GetWatchingAsync(
                userId, SearchContentType.All, request, cancellationToken),
            PublicProfileShelves.Watched => await libraryRepository.GetWatchedAsync(
                userId, SearchContentType.All, request, cancellationToken),
            PublicProfileShelves.Liked => await libraryRepository.GetLikedAsync(
                userId, SearchContentType.All, request, cancellationToken),
            PublicProfileShelves.Watchlist => await libraryRepository.GetWatchlistAsync(
                userId, SearchContentType.All, request, cancellationToken),
            _ => ([], 0),
        };

        return items
            .Take(ShelfSize)
            .Select(item => new PublicProfileShelfItem(
                item.Id,
                string.Equals(item.Type, "tv", StringComparison.OrdinalIgnoreCase) ? "tv" : "movie",
                item.Title,
                item.Year,
                item.VoteAverage ?? 0m,
                item.PosterUrl))
            .ToList();
    }
}
