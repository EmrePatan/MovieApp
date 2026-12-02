namespace MovieApp.Domain.Entities;

/// <summary>
/// The one film everybody guesses for a calendar date. The date is a label, not an instant: a player's
/// own local date picks the puzzle, so the same label always means the same film.
/// </summary>
public sealed class DailyPuzzle
{
    public DateOnly PuzzleDate { get; set; }

    public Guid MovieId { get; set; }

    public Movie Movie { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
