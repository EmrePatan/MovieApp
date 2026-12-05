namespace MovieApp.Application.Models.Watchlists;

public sealed record WatchlistSummaryResult(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int ItemCount,
    IReadOnlyList<string> CoverPosterPaths,
    string? Description = null,
    string Role = WatchlistRoles.Owner,
    int MemberCount = 0,
    WatchlistPersonResult? Owner = null);