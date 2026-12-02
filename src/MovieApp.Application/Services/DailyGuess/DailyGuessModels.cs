using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.DailyGuess;

public sealed record DailyGuessState(
    DateOnly Date,
    int Number,
    int MaxGuesses,
    DailyPuzzleStatus Status,
    IReadOnlyList<DailyGuessEntry> Guesses,
    IReadOnlyList<DailyGuessClue> Clues,
    DailyGuessAnswer? Answer);

public enum DailyGuessEntryResult
{
    Wrong,
    Skipped,
    Correct,
}

public sealed record DailyGuessEntry(DailyGuessEntryResult Result, Guid? MovieId, string? Title, int? Year);

public enum DailyGuessClueKind
{
    Scene,
    Genres,
    Facts,
    Cast,
    Plot,
}

public sealed record DailyGuessClue(
    int Stage,
    DailyGuessClueKind Kind,
    string? ImageDataUri = null,
    IReadOnlyList<string>? Values = null,
    int? Number = null,
    string? CountryCode = null,
    string? LanguageCode = null,
    string? Text = null);

public sealed record DailyGuessAnswer(Guid MovieId, string Title, int? Year, string? PosterPath);

public sealed record DailyGuessSearchItem(Guid MovieId, string Title, int? Year);
