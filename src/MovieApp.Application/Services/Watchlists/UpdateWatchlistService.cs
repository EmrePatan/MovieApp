using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Application.Validation;
using MovieApp.Domain.Watchlists;

namespace MovieApp.Application.Services.Watchlists;

public sealed class UpdateWatchlistService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository) : IUpdateWatchlistService
{
    public async Task<WatchlistSummaryResult> UpdateAsync(
        Guid watchlistId,
        UpdateWatchlistRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);

        var validationResult = WatchlistNameValidator.Validate(request.Name);
        if (!validationResult.IsValid)
        {
            throw new ValidationException(validationResult.ErrorMessage!);
        }

        var descriptionValidation = WatchlistDescriptionValidator.Validate(request.Description);
        if (!descriptionValidation.IsValid)
        {
            throw new ValidationException(descriptionValidation.ErrorMessage!);
        }

        var watchlist = await watchlistRepository.GetTrackedByIdForUserAsync(
            userId,
            watchlistId,
            cancellationToken);

        if (watchlist is null)
        {
            throw await WatchlistAccessGuard.NotOwnerErrorAsync(
                watchlistRepository,
                userId,
                watchlistId,
                cancellationToken);
        }

        var normalizedName = WatchlistNameNormalizer.Normalize(request.Name);
        if (await watchlistRepository.ExistsByNormalizedNameAsync(
                userId,
                normalizedName,
                watchlistId,
                cancellationToken))
        {
            throw new ConflictException("A watchlist with this name already exists.");
        }

        watchlist.Rename(request.Name, DateTime.UtcNow);
        if (request.Description is not null)
        {
            watchlist.SetDescription(request.Description, DateTime.UtcNow);
        }
        await watchlistRepository.SaveChangesAsync(cancellationToken);

        var itemCounts = await watchlistItemRepository.GetItemCountsByWatchlistIdsAsync(
            [watchlistId],
            cancellationToken);
        var coverPosters = await watchlistItemRepository.GetCoverPosterPathsByWatchlistIdsAsync(
            [watchlistId],
            WatchlistCoverPosters.MaxPosters,
            cancellationToken);

        var memberCounts = await watchlistRepository.GetActiveMemberCountsAsync([watchlistId], cancellationToken);

        return WatchlistMapper.ToSummaryResult(
            watchlist,
            itemCounts.GetValueOrDefault(watchlistId),
            coverPosters.GetValueOrDefault(watchlistId),
            memberCount: memberCounts.GetValueOrDefault(watchlistId));
    }
}
