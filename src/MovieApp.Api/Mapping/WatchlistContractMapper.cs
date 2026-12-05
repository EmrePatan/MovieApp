using MovieApp.Application.Models.Watchlists;
using MovieApp.Contracts.Watchlists;

namespace MovieApp.Api.Mapping;

public static class WatchlistContractMapper
{
    public static Application.Models.Watchlists.CreateWatchlistRequest ToCreateWatchlistRequest(
        Contracts.Watchlists.CreateWatchlistRequest request) =>
        new(request.Name, request.Description);

    public static Application.Models.Watchlists.UpdateWatchlistRequest ToUpdateWatchlistRequest(
        Contracts.Watchlists.UpdateWatchlistRequest request) =>
        new(request.Name, request.Description);

    public static WatchlistSummaryResponse ToSummaryResponse(WatchlistSummaryResult result) =>
        new(
            result.Id,
            result.Name,
            result.CreatedAt,
            result.UpdatedAt,
            result.ItemCount,
            result.CoverPosterPaths,
            result.Description,
            result.Role,
            result.MemberCount,
            ToPersonResponse(result.Owner));

    public static WatchlistDetailResponse ToDetailResponse(WatchlistDetailResult result) =>
        new(
            result.Id,
            result.Name,
            result.CreatedAt,
            result.UpdatedAt,
            result.Movies.Select(ToMovieItemResponse).ToList(),
            result.TvShows.Select(ToTvShowItemResponse).ToList(),
            result.Description,
            result.Role,
            result.MemberCount,
            ToPersonResponse(result.Owner));

    public static WatchlistItemsResponse ToItemsResponse(WatchlistItemsResult result) =>
        new(
            result.Items.Select(ToCatalogItemResponse).ToList(),
            result.Movies.Select(ToMovieItemResponse).ToList(),
            result.TvShows.Select(ToTvShowItemResponse).ToList(),
            result.Page,
            result.PageSize,
            result.TotalCount,
            result.TotalPages,
            result.HasNextPage,
            result.HasPreviousPage);

    private static WatchlistCatalogItemResponse ToCatalogItemResponse(WatchlistCatalogItemResult result) =>
        new(
            result.ContentType,
            result.Id,
            result.Title,
            result.PosterPath,
            result.ReleaseDate,
            result.FirstAirDate,
            result.VoteAverage,
            result.CreatedAt,
            ToAdderResponse(result.AddedBy));

    private static WatchlistMovieItemResponse ToMovieItemResponse(WatchlistItemMovieResult result) =>
        new(
            result.Id,
            result.Title,
            result.PosterPath,
            result.ReleaseDate,
            result.VoteAverage,
            result.CreatedAt,
            ToAdderResponse(result.AddedBy));

    private static WatchlistTvShowItemResponse ToTvShowItemResponse(WatchlistItemTvShowResult result) =>
        new(
            result.Id,
            result.Title,
            result.PosterPath,
            result.FirstAirDate,
            result.VoteAverage,
            result.CreatedAt,
            ToAdderResponse(result.AddedBy));

    public static WatchlistMembershipResponse ToMembershipResponse(WatchlistMembershipResult result) =>
        new(result.WatchlistIds, result.IsInWatchlist);

    public static WatchlistMembersResponse ToMembersResponse(WatchlistMembersResult result) =>
        new(
            result.WatchlistId,
            result.ViewerRole,
            ToPersonResponse(result.Owner)!,
            result.Members.Select(member => new WatchlistMemberResponse(
                member.UserId,
                member.UserName,
                member.DisplayName,
                member.AvatarUrl,
                member.Status,
                member.InvitedAtUtc,
                member.JoinedAtUtc,
                member.IsHidden)).ToList(),
            result.MaxPeople);

    public static WatchlistInvitationResponse ToInvitationResponse(WatchlistInvitationResult result) =>
        new(
            result.WatchlistId,
            result.WatchlistName,
            ToPersonResponse(result.Owner)!,
            result.ItemCount,
            result.InvitedAtUtc);

    private static WatchlistPersonResponse? ToPersonResponse(WatchlistPersonResult? person) =>
        person is null
            ? null
            : new WatchlistPersonResponse(person.UserId, person.UserName, person.DisplayName, person.AvatarUrl);

    private static WatchlistItemAdderResponse? ToAdderResponse(WatchlistItemAdderResult? adder) =>
        adder is null
            ? null
            : new WatchlistItemAdderResponse(
                adder.UserId,
                adder.UserName,
                adder.DisplayName,
                adder.AvatarUrl,
                adder.IsHidden);
}
