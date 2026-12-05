using MovieApp.Application.Models.Watchlists;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Mapping;

public static class WatchlistMapper
{
    public static WatchlistSummaryResult ToSummaryResult(
        Watchlist watchlist,
        int itemCount,
        IReadOnlyList<string>? coverPosterPaths = null,
        string role = WatchlistRoles.Owner,
        int memberCount = 0,
        WatchlistPersonResult? owner = null) =>
        new(
            watchlist.Id,
            watchlist.Name,
            watchlist.CreatedAt,
            watchlist.UpdatedAt,
            itemCount,
            coverPosterPaths ?? [],
            watchlist.Description,
            role,
            memberCount,
            owner);

    public static WatchlistItemMovieResult ToItemMovieResult(WatchlistItem item) =>
        ToItemMovieResult(item, null);

    public static WatchlistItemTvShowResult ToItemTvShowResult(WatchlistItem item) =>
        ToItemTvShowResult(item, null);

    /// <summary>The user id credited for an item: the recorded adder, or the owner for items without one.</summary>
    public static Guid AdderIdOf(WatchlistItem item, Guid ownerUserId) => item.AddedByUserId ?? ownerUserId;

    public static WatchlistDetailResult ToDetailResult(
        Watchlist watchlist,
        IReadOnlyList<WatchlistItem> items,
        WatchlistAccess? access = null,
        IReadOnlyDictionary<Guid, WatchlistItemAdderResult>? adders = null,
        WatchlistPersonResult? owner = null)
    {
        var movies = items
            .Where(item => item.Movie is not null)
            .Select(item => ToItemMovieResult(item, ResolveAdder(item, watchlist.UserId, adders)))
            .ToList();

        var tvShows = items
            .Where(item => item.TvShow is not null)
            .Select(item => ToItemTvShowResult(item, ResolveAdder(item, watchlist.UserId, adders)))
            .ToList();

        return new WatchlistDetailResult(
            watchlist.Id,
            watchlist.Name,
            watchlist.CreatedAt,
            watchlist.UpdatedAt,
            movies,
            tvShows,
            watchlist.Description,
            access?.Role ?? WatchlistRoles.Owner,
            access?.ActiveMemberCount ?? 0,
            owner);
    }

    public static WatchlistItemsResult ToItemsResult(
        IReadOnlyList<WatchlistItem> items,
        int page,
        int pageSize,
        int totalCount,
        Guid? ownerUserId = null,
        IReadOnlyDictionary<Guid, WatchlistItemAdderResult>? adders = null)
    {
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var orderedItems = items
            .Select(item => ToCatalogItemResult(
                item,
                ownerUserId is Guid ownerId ? ResolveAdder(item, ownerId, adders) : null))
            .ToList();

        var movies = orderedItems
            .Where(item => item.ContentType == "movie")
            .Select(item => new WatchlistItemMovieResult(
                item.Id,
                item.Title,
                item.PosterPath,
                item.ReleaseDate,
                item.VoteAverage,
                item.CreatedAt,
                item.AddedBy))
            .ToList();

        var tvShows = orderedItems
            .Where(item => item.ContentType == "tv")
            .Select(item => new WatchlistItemTvShowResult(
                item.Id,
                item.Title,
                item.PosterPath,
                item.FirstAirDate,
                item.VoteAverage,
                item.CreatedAt,
                item.AddedBy))
            .ToList();

        return new WatchlistItemsResult(orderedItems, movies, tvShows, page, pageSize, totalCount, totalPages);
    }

    private static WatchlistItemMovieResult ToItemMovieResult(WatchlistItem item, WatchlistItemAdderResult? addedBy) =>
        new(
            item.Movie!.Id,
            item.Movie.Title,
            item.Movie.PosterPath,
            item.Movie.ReleaseDate,
            item.Movie.VoteAverage,
            item.CreatedAt,
            addedBy);

    private static WatchlistItemTvShowResult ToItemTvShowResult(WatchlistItem item, WatchlistItemAdderResult? addedBy) =>
        new(
            item.TvShow!.Id,
            item.TvShow.Title,
            item.TvShow.PosterPath,
            item.TvShow.FirstAirDate,
            item.TvShow.VoteAverage,
            item.CreatedAt,
            addedBy);

    /// <summary>Null when no adder map was given (lists nobody else is on) or the adder's account is gone.</summary>
    private static WatchlistItemAdderResult? ResolveAdder(
        WatchlistItem item,
        Guid ownerUserId,
        IReadOnlyDictionary<Guid, WatchlistItemAdderResult>? adders) =>
        adders is not null && adders.TryGetValue(AdderIdOf(item, ownerUserId), out var adder) ? adder : null;

    private static WatchlistCatalogItemResult ToCatalogItemResult(WatchlistItem item, WatchlistItemAdderResult? addedBy) =>
        item.Movie is not null
            ? new WatchlistCatalogItemResult(
                "movie",
                item.Movie.Id,
                item.Movie.Title,
                item.Movie.PosterPath,
                item.Movie.ReleaseDate,
                null,
                item.Movie.VoteAverage,
                item.CreatedAt,
                addedBy)
            : new WatchlistCatalogItemResult(
                "tv",
                item.TvShow!.Id,
                item.TvShow.Title,
                item.TvShow.PosterPath,
                null,
                item.TvShow.FirstAirDate,
                item.TvShow.VoteAverage,
                item.CreatedAt,
                addedBy);
}
