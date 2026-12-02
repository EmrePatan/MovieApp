using MovieApp.Domain.Enums;

namespace MovieApp.Domain.Entities;

/// <summary>
/// One player's progress on one puzzle. The player is anonymous: only a hash of the key the client
/// generated is stored, so the row cannot be tied back to an account.
/// </summary>
public sealed class DailyPuzzleAttempt
{
    /// <summary>Stored in a guess slot that was skipped instead of answered.</summary>
    public static readonly Guid SkippedGuess = Guid.Empty;

    public Guid Id { get; set; }

    public DateOnly PuzzleDate { get; set; }

    public string PlayerKeyHash { get; set; } = string.Empty;

    /// <summary>Movie ids in the order guessed. <see cref="SkippedGuess"/> marks a skipped slot.</summary>
    public List<Guid> Guesses { get; set; } = [];

    public DailyPuzzleStatus Status { get; set; }

    /// <summary>Concurrency token. Two taps sent at once must not both take the same slot.</summary>
    public int Version { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
