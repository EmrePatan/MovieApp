using MovieApp.Domain.Entities;

namespace MovieApp.Application.Models.Watchlists;

public static class WatchlistRoles
{
    public const string Owner = "owner";
    public const string Member = "member";
}

/// <summary>What the current user may do with a list they can open: they own it or are an active member.</summary>
public sealed record WatchlistAccess(Watchlist Watchlist, string Role, int ActiveMemberCount)
{
    public bool IsOwner => Role == WatchlistRoles.Owner;

    /// <summary>True when at least one other person is on the list.</summary>
    public bool IsShared => ActiveMemberCount > 0;
}

public sealed record WatchlistPersonResult(Guid UserId, string UserName, string DisplayName, string? AvatarUrl);

/// <summary>
/// Who added an item. <see cref="IsHidden"/> is set when the viewer and the adder have blocked each other:
/// the item stays, the name does not show.
/// </summary>
public sealed record WatchlistItemAdderResult(
    Guid? UserId,
    string? UserName,
    string? DisplayName,
    string? AvatarUrl,
    bool IsHidden)
{
    public static WatchlistItemAdderResult Hidden { get; } = new(null, null, null, null, true);

    public static WatchlistItemAdderResult From(WatchlistPersonResult person) =>
        new(person.UserId, person.UserName, person.DisplayName, person.AvatarUrl, false);
}

public static class WatchlistMemberStatuses
{
    public const string Pending = "pending";
    public const string Active = "active";
}

public sealed record WatchlistMemberResult(
    Guid? UserId,
    string? UserName,
    string? DisplayName,
    string? AvatarUrl,
    string Status,
    DateTime InvitedAtUtc,
    DateTime? JoinedAtUtc,
    bool IsHidden);

public sealed record WatchlistMembersResult(
    Guid WatchlistId,
    string ViewerRole,
    WatchlistPersonResult Owner,
    IReadOnlyList<WatchlistMemberResult> Members,
    int MaxPeople);

public sealed record WatchlistInvitationResult(
    Guid WatchlistId,
    string WatchlistName,
    WatchlistPersonResult Owner,
    int ItemCount,
    DateTime InvitedAtUtc);
