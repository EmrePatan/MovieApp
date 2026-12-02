namespace MovieApp.Application.Configuration;

public sealed class DailyGuessOptions
{
    public const string SectionName = "DailyGuess";

    /// <summary>
    /// A film must have at least this many votes to become a daily puzzle, so the answer is one most
    /// players can have heard of.
    /// </summary>
    public int MinPuzzleVoteCount { get; set; } = 2000;

    /// <summary>
    /// Films below this vote count are left out of the guess box. Lower than the puzzle bar so a player can
    /// still name a lesser-known film as a wrong guess.
    /// </summary>
    public int MinGuessVoteCount { get; set; } = 100;
}
