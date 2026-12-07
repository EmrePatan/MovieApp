using MovieApp.Domain.Entities;

namespace MovieApp.Application.Services.InviteCodes;

public sealed record InviteCodeCreated(string Code, string Kind, DateTime ExpiresAtUtc);

/// <summary>What anyone holding a code may learn. <paramref name="RoomToken"/> is filled for rooms only.</summary>
public sealed record InviteCodePreview(
    string Code,
    string Kind,
    string? InviterDisplayName,
    DateTime ExpiresAtUtc,
    string? RoomToken);

/// <summary>
/// <paramref name="Target"/> is the room token, the watchlist id or the inviter's user id, by kind.
/// <paramref name="IsFirstClaim"/> is false for a repeated claim, the inviter's own code and an existing member.
/// </summary>
public sealed record InviteCodeClaimed(string Kind, string Target, bool IsFirstClaim);

public interface IInviteCodeService
{
    /// <summary>Returns the live code for the same inviter, kind and target, or makes one.</summary>
    Task<InviteCodeCreated> CreateAsync(
        InviteCodeKind kind,
        string? target,
        CancellationToken cancellationToken = default);

    /// <summary>Null when the code does not exist or has expired.</summary>
    Task<InviteCodePreview?> PreviewAsync(string rawCode, CancellationToken cancellationToken = default);

    /// <summary>The public landing page was shown to a person: counts one open.</summary>
    Task<InviteCodePreview?> RecordOpenedAsync(string rawCode, CancellationToken cancellationToken = default);

    Task<InviteCodeClaimed> ClaimAsync(string rawCode, CancellationToken cancellationToken = default);
}

public static class InviteCodeKinds
{
    public const string Room = "room";
    public const string Watchlist = "watchlist";
    public const string Profile = "profile";

    public static string ToWire(InviteCodeKind kind) => kind switch
    {
        InviteCodeKind.Room => Room,
        InviteCodeKind.Watchlist => Watchlist,
        InviteCodeKind.Profile => Profile,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParse(string? wire, out InviteCodeKind kind)
    {
        kind = wire?.Trim().ToLowerInvariant() switch
        {
            Room => InviteCodeKind.Room,
            Watchlist => InviteCodeKind.Watchlist,
            Profile => InviteCodeKind.Profile,
            _ => 0,
        };
        return kind != 0;
    }
}
