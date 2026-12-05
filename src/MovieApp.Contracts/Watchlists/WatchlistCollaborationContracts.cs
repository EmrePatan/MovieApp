namespace MovieApp.Contracts.Watchlists;

public sealed record WatchlistPersonResponse(Guid UserId, string UserName, string DisplayName, string? AvatarUrl);

/// <summary>Who added an item to a shared list. Only set on lists with more than one person.</summary>
public sealed record WatchlistItemAdderResponse(
    Guid? UserId,
    string? UserName,
    string? DisplayName,
    string? AvatarUrl,
    bool IsHidden);

public sealed record WatchlistMemberResponse(
    Guid? UserId,
    string? UserName,
    string? DisplayName,
    string? AvatarUrl,
    string Status,
    DateTime InvitedAtUtc,
    DateTime? JoinedAtUtc,
    bool IsHidden);

public sealed record WatchlistMembersResponse(
    Guid WatchlistId,
    string ViewerRole,
    WatchlistPersonResponse Owner,
    IReadOnlyList<WatchlistMemberResponse> Members,
    int MaxPeople);

public sealed record WatchlistInvitationResponse(
    Guid WatchlistId,
    string WatchlistName,
    WatchlistPersonResponse Owner,
    int ItemCount,
    DateTime InvitedAtUtc);

public sealed record InviteWatchlistMemberRequest(Guid UserId);
