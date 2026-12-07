using System.Security.Cryptography;

namespace MovieApp.Domain.Entities;

public enum InviteCodeKind
{
    /// <summary>A "pick together" room. <see cref="InviteCode.Target"/> is the room invite token.</summary>
    Room = 1,

    /// <summary>A shared watchlist. <see cref="InviteCode.Target"/> is the watchlist id.</summary>
    Watchlist = 2,

    /// <summary>"Follow me". <see cref="InviteCode.Target"/> is the inviter's user id.</summary>
    Profile = 3,
}

/// <summary>
/// A short code a person types (or the install referrer carries) so an invite survives the store
/// install. It names one target and one inviter. Claims are kept apart in <see cref="InviteCodeClaim"/>.
/// </summary>
public sealed class InviteCode
{
    public const int CodeLength = 8;

    /// <summary>No 0/O/1/I/L: a code read from a screen or a message must not be misread.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public InviteCodeKind Kind { get; set; }

    public Guid InviterUserId { get; set; }

    public string Target { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>Times the public landing page for this code was served to a person (not a link preview bot).</summary>
    public int OpenedCount { get; set; }

    public User InviterUser { get; set; } = null!;

    public List<InviteCodeClaim> Claims { get; set; } = [];

    public static string Generate()
    {
        Span<char> chars = stackalloc char[CodeLength];
        for (var index = 0; index < CodeLength; index++)
        {
            chars[index] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>Upper-cases and drops dashes and spaces; false when the result cannot be a code.</summary>
    public static bool TryNormalize(string? raw, out string code)
    {
        code = string.Empty;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 32)
        {
            return false;
        }

        var cleaned = new string(raw.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (cleaned.Length != CodeLength || cleaned.Any(character => !Alphabet.Contains(character, StringComparison.Ordinal)))
        {
            return false;
        }

        code = cleaned;
        return true;
    }
}

/// <summary>One person who used a code. Makes a repeated claim a no-op and gives the "joined" count.</summary>
public sealed class InviteCodeClaim
{
    public Guid InviteCodeId { get; set; }

    public Guid UserId { get; set; }

    public DateTime ClaimedAtUtc { get; set; }

    public InviteCode InviteCode { get; set; } = null!;

    public User User { get; set; } = null!;
}
