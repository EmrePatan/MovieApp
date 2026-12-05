namespace MovieApp.Application.Models.Watchlists;

public sealed record WatchlistDetailResult(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<WatchlistItemMovieResult> Movies,
    IReadOnlyList<WatchlistItemTvShowResult> TvShows,
    string? Description = null,
    string Role = WatchlistRoles.Owner,
    int MemberCount = 0,
    WatchlistPersonResult? Owner = null);