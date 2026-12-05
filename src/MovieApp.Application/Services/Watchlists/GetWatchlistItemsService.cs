using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Application.Validation;

namespace MovieApp.Application.Services.Watchlists;

public sealed class GetWatchlistItemsService(
    ICurrentUser currentUser,
    IWatchlistRepository watchlistRepository,
    IWatchlistItemRepository watchlistItemRepository,
    IWatchlistCollaborationSupport? collaborationSupport = null) : IGetWatchlistItemsService
{
    public async Task<WatchlistItemsResult> GetAsync(
        Guid watchlistId,
        SearchContentType mediaType,
        WatchlistItemsSort sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);

        var validationResult = SearchPaginationValidator.Validate(page, pageSize);
        if (!validationResult.IsValid)
        {
            throw new ValidationException(validationResult.ErrorMessage!);
        }

        var access = await WatchlistAccessGuard.RequireAccessAsync(
            watchlistRepository,
            userId,
            watchlistId,
            cancellationToken);

        var (items, totalCount) = await watchlistItemRepository.GetItemsAsync(
            watchlistId,
            mediaType,
            sort,
            page,
            pageSize,
            cancellationToken);

        // Lists nobody else is on keep their old shape: no adders.
        if (!access.IsShared || collaborationSupport is null)
        {
            return WatchlistMapper.ToItemsResult(items, page, pageSize, totalCount);
        }

        var ownerUserId = access.Watchlist.UserId;
        var adders = await collaborationSupport.GetItemAddersAsync(
            userId,
            items.Select(item => WatchlistMapper.AdderIdOf(item, ownerUserId)).Distinct().ToArray(),
            cancellationToken);

        return WatchlistMapper.ToItemsResult(items, page, pageSize, totalCount, ownerUserId, adders);
    }
}
