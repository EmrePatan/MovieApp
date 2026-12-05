namespace MovieApp.Contracts.DailyGuess;

/// <summary>
/// Everything a client needs to draw one player's day. The answer is only present once the game is
/// over; until then it never leaves the server.
/// </summary>
/// <param name="Date">The puzzle date label (yyyy-MM-dd) this state belongs to.</param>
/// <param name="Number">Running puzzle number, shown in shared results.</param>
/// <param name="Status">inProgress, won or lost.</param>
public sealed record DailyGuessStateResponse(
    string Date,
    int Number,
    int MaxGuesses,
    string Status,
    IReadOnlyList<DailyGuessEntryResponse> Guesses,
    IReadOnlyList<DailyGuessClueResponse> Clues,
    DailyGuessAnswerResponse? Answer);

/// <param name="Result">wrong, skipped or correct.</param>
public sealed record DailyGuessEntryResponse(string Result, Guid? MovieId, string? Title, int? Year);

/// <summary>
/// One revealed hint. <paramref name="Kind"/> says which fields are filled:
/// scene (ImageDataUri), genres (Values, Number = decade start year), facts (Values = directors, CountryCode, LanguageCode,
/// Number = runtime minutes), cast (Values), plot (Text with the title masked, Number = release year).
/// </summary>
public sealed record DailyGuessClueResponse(
    int Stage,
    string Kind,
    string? ImageDataUri,
    IReadOnlyList<string>? Values,
    int? Number,
    string? CountryCode,
    string? LanguageCode,
    string? Text);

public sealed record DailyGuessAnswerResponse(Guid MovieId, string Title, int? Year, string? PosterPath);

public sealed record DailyGuessGuessRequest(string? Date, Guid? MovieId);

public sealed record DailyGuessSkipRequest(string? Date);

public sealed record DailyGuessSearchItemResponse(Guid MovieId, string Title, int? Year);

public sealed record DailyGuessSearchResponse(IReadOnlyList<DailyGuessSearchItemResponse> Items);

/// <summary>How many earlier results the account newly claimed. Zero when everything was already linked.</summary>
public sealed record DailyGuessLinkResponse(int Linked);
