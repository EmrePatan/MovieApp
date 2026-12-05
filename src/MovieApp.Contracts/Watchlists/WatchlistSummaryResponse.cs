namespace MovieApp.Contracts.Watchlists;

public sealed record WatchlistSummaryResponse(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int ItemCount,
    IReadOnlyList<string> CoverPosterPaths,
    string? Description = null,
    string Role = "owner",
    int MemberCount = 0,
    WatchlistPersonResponse? Owner = null);