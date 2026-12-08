using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Credits;
using MovieApp.Application.Services.Movies;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.DailyGuess;

public sealed class DailyGuessService(
    IDailyPuzzleRepository repository,
    IDailyPuzzleImageService images,
    IGetMovieCreditsService movieCredits,
    IOptions<DailyGuessOptions> options,
    TimeProvider timeProvider,
    ILogger<DailyGuessService> logger) : IDailyGuessService
{
    private const int CastClueSize = 3;
    private const int DirectorClueSize = 2;
    private const int FactsStage = 3;

    private static readonly Action<ILogger, Guid, Exception?> LogCreditsUnavailable = LoggerMessage.Define<Guid>(
        LogLevel.Warning,
        new EventId(1, nameof(LogCreditsUnavailable)),
        "Credits unavailable for daily puzzle film {MovieId}; showing the game without them.");

    private const int SearchLimit = 8;
    private const int MinSearchLength = 2;
    private const int MaxSearchLength = 80;
    private const int HardSceneLevel = 1;
    private const int EasierSceneLevel = 2;

    public async Task<DailyGuessState> GetStateAsync(
        string? dateText,
        string? playerKey,
        CancellationToken cancellationToken = default)
    {
        var (puzzleDate, keyHash) = Validate(dateText, playerKey);
        var puzzle = await LoadPuzzleAsync(puzzleDate, cancellationToken);
        var attempt = await repository.GetAttemptAsync(puzzleDate, keyHash, cancellationToken);
        return await BuildStateAsync(puzzleDate, puzzle, attempt, cancellationToken);
    }

    public async Task<DailyGuessState> GuessAsync(
        string? dateText,
        string? playerKey,
        Guid? movieId,
        CancellationToken cancellationToken = default)
    {
        var (puzzleDate, keyHash) = Validate(dateText, playerKey);
        if (movieId is null || movieId == Guid.Empty)
        {
            throw new ValidationException("movieId is required.", DailyGuessErrorCodes.UnknownMovie);
        }

        var puzzle = await LoadPuzzleAsync(puzzleDate, cancellationToken);
        var attempt = await repository.GetAttemptAsync(puzzleDate, keyHash, cancellationToken);
        if (IsFinished(attempt))
        {
            return await BuildStateAsync(puzzleDate, puzzle, attempt, cancellationToken);
        }

        var guesses = attempt?.Guesses ?? [];
        if (guesses.Contains(movieId.Value))
        {
            throw new ValidationException("That film was already guessed.", DailyGuessErrorCodes.DuplicateGuess);
        }

        var known = await repository.GetMovieSummariesAsync([movieId.Value], cancellationToken);
        if (!known.ContainsKey(movieId.Value))
        {
            throw new ValidationException("Unknown film.", DailyGuessErrorCodes.UnknownMovie);
        }

        var correct = IsAnswer(movieId.Value, known[movieId.Value], puzzle);
        return await RecordAsync(puzzleDate, keyHash, puzzle, guesses.Count, movieId.Value, correct, cancellationToken);
    }

    public async Task<DailyGuessState> SkipAsync(
        string? dateText,
        string? playerKey,
        CancellationToken cancellationToken = default)
    {
        var (puzzleDate, keyHash) = Validate(dateText, playerKey);
        var puzzle = await LoadPuzzleAsync(puzzleDate, cancellationToken);
        var attempt = await repository.GetAttemptAsync(puzzleDate, keyHash, cancellationToken);
        if (IsFinished(attempt))
        {
            return await BuildStateAsync(puzzleDate, puzzle, attempt, cancellationToken);
        }

        return await RecordAsync(
            puzzleDate,
            keyHash,
            puzzle,
            attempt?.Guesses.Count ?? 0,
            DailyPuzzleAttempt.SkippedGuess,
            correct: false,
            cancellationToken);
    }

    public async Task<IReadOnlyList<DailyGuessSearchItem>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        var trimmed = query?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < MinSearchLength)
        {
            return [];
        }

        if (trimmed.Length > MaxSearchLength)
        {
            trimmed = trimmed[..MaxSearchLength];
        }

        var hits = await repository.SearchMoviesAsync(
            trimmed,
            options.Value.MinGuessVoteCount,
            SearchLimit,
            cancellationToken);
        // Two catalog rows can describe the same film; show it once.
        return hits
            .DistinctBy(hit => (hit.Title.ToUpperInvariant(), hit.Year))
            .Select(hit => new DailyGuessSearchItem(hit.MovieId, hit.Title, hit.Year))
            .ToList();
    }

    // A duplicate catalog row with the same title and year is the same film to the player.
    private static bool IsAnswer(Guid movieId, DailyPuzzleMovieSummary? guessed, DailyPuzzleMovie puzzle) =>
        movieId == puzzle.MovieId
        || (guessed is not null
            && guessed.Year == puzzle.Year
            && string.Equals(guessed.Title, puzzle.Title, StringComparison.OrdinalIgnoreCase));

    private async Task<DailyGuessState> RecordAsync(
        DateOnly puzzleDate,
        string keyHash,
        DailyPuzzleMovie puzzle,
        int expectedGuessCount,
        Guid guess,
        bool correct,
        CancellationToken cancellationToken)
    {
        var statusAfter = correct
            ? DailyPuzzleStatus.Won
            : expectedGuessCount + 1 >= DailyGuessRules.MaxGuesses
                ? DailyPuzzleStatus.Lost
                : DailyPuzzleStatus.InProgress;

        var stored = await repository.TryRecordGuessAsync(
            puzzleDate,
            keyHash,
            expectedGuessCount,
            guess,
            statusAfter,
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
        return await BuildStateAsync(puzzleDate, puzzle, stored, cancellationToken);
    }

    private (DateOnly Date, string KeyHash) Validate(string? dateText, string? playerKey)
    {
        if (!DailyGuessRules.IsValidPlayerKey(playerKey))
        {
            throw new ValidationException("A valid player key is required.", DailyGuessErrorCodes.InvalidPlayerKey);
        }

        if (!DailyGuessRules.TryParseDate(dateText, out var puzzleDate))
        {
            throw new ValidationException("date must look like yyyy-MM-dd.", DailyGuessErrorCodes.InvalidDate);
        }

        if (!DailyGuessRules.IsPlayable(puzzleDate, timeProvider.GetUtcNow()))
        {
            throw new ValidationException("That day's puzzle is not available.", DailyGuessErrorCodes.DateNotPlayable);
        }

        return (puzzleDate, DailyGuessRules.HashPlayerKey(playerKey!));
    }

    private async Task<DailyPuzzleMovie> LoadPuzzleAsync(DateOnly date, CancellationToken cancellationToken) =>
        await repository.GetOrCreatePuzzleMovieAsync(
            date,
            options.Value.MinPuzzleVoteCount,
            DailyGuessRules.SeedFor(date),
            cancellationToken)
        ?? throw new DailyPuzzleUnavailableException("No film is available for that day yet.");

    private static bool IsFinished(DailyPuzzleAttempt? attempt) =>
        attempt is not null && attempt.Status != DailyPuzzleStatus.InProgress;

    private async Task<DailyGuessState> BuildStateAsync(
        DateOnly date,
        DailyPuzzleMovie puzzle,
        DailyPuzzleAttempt? attempt,
        CancellationToken cancellationToken)
    {
        var guesses = attempt?.Guesses ?? [];
        var status = attempt?.Status ?? DailyPuzzleStatus.InProgress;
        var finished = status != DailyPuzzleStatus.InProgress;

        var entries = await BuildEntriesAsync(puzzle, guesses, cancellationToken);

        // One hint per slot used so far, plus the one for the slot being played. A finished game shows them all.
        var unlocked = finished
            ? DailyGuessRules.MaxGuesses
            : Math.Min(guesses.Count + 1, DailyGuessRules.MaxGuesses);
        var clues = await BuildCluesAsync(puzzle, unlocked, cancellationToken);

        var answer = finished
            ? new DailyGuessAnswer(puzzle.MovieId, puzzle.Title, puzzle.Year, puzzle.PosterPath)
            : null;

        return new DailyGuessState(
            date,
            DailyGuessRules.NumberFor(date),
            DailyGuessRules.MaxGuesses,
            status,
            entries,
            clues,
            answer);
    }

    private async Task<IReadOnlyList<DailyGuessEntry>> BuildEntriesAsync(
        DailyPuzzleMovie puzzle,
        List<Guid> guesses,
        CancellationToken cancellationToken)
    {
        if (guesses.Count == 0)
        {
            return [];
        }

        var summaries = await repository.GetMovieSummariesAsync(
            guesses.Where(id => id != DailyPuzzleAttempt.SkippedGuess).Distinct().ToList(),
            cancellationToken);

        return guesses.Select(id =>
        {
            if (id == DailyPuzzleAttempt.SkippedGuess)
            {
                return new DailyGuessEntry(DailyGuessEntryResult.Skipped, null, null, null);
            }

            summaries.TryGetValue(id, out var summary);
            return new DailyGuessEntry(
                IsAnswer(id, summary, puzzle) ? DailyGuessEntryResult.Correct : DailyGuessEntryResult.Wrong,
                id,
                summary?.Title,
                summary?.Year);
        }).ToList();
    }

    private async Task<IReadOnlyList<DailyGuessClue>> BuildCluesAsync(
        DailyPuzzleMovie puzzle,
        int unlocked,
        CancellationToken cancellationToken)
    {
        // The catalog does not store credits, so they come from the provider (cached) once a clue needs them.
        var credits = unlocked >= FactsStage ? await LoadCreditsAsync(puzzle.MovieId, cancellationToken) : null;

        var clues = new List<DailyGuessClue>(unlocked);
        for (var stage = 1; stage <= unlocked; stage++)
        {
            var clue = await BuildClueAsync(puzzle, credits, stage, cancellationToken);
            if (clue is not null)
            {
                clues.Add(clue);
            }
        }

        return clues;
    }

    private async Task<CreditsResult?> LoadCreditsAsync(Guid movieId, CancellationToken cancellationToken)
    {
        try
        {
            return await movieCredits.GetCreditsAsync(movieId, cancellationToken);
        }
#pragma warning disable CA1031 // Two hints are not worth failing the whole game over.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogCreditsUnavailable(logger, movieId, exception);
            return null;
        }
    }

    private static DailyGuessClue? BuildCastClue(CreditsResult? credits, int stage)
    {
        var names = credits?.Cast
            .OrderBy(member => member.Order)
            .Select(member => member.Name)
            .Distinct()
            .Take(CastClueSize)
            .ToList();

        // No names means no clue: an empty card would look broken.
        return names is { Count: > 0 } ? new DailyGuessClue(stage, DailyGuessClueKind.Cast, Values: names) : null;
    }

    private static List<string> DirectorsOf(CreditsResult? credits) =>
        credits?.Crew
            .Where(member => member.Jobs.Contains("Director"))
            .Select(member => member.Name)
            .Distinct()
            .Take(DirectorClueSize)
            .ToList()
        ?? [];

    // Hardest to easiest: a scene you can barely read, the kind of film, hard facts, who is in it, a clearer
    // scene, and finally the plot with the title blanked out.
    private async Task<DailyGuessClue?> BuildClueAsync(
        DailyPuzzleMovie puzzle,
        CreditsResult? credits,
        int stage,
        CancellationToken cancellationToken) =>
        stage switch
        {
            1 => await BuildSceneClueAsync(puzzle, stage, HardSceneLevel, cancellationToken),
            2 => new DailyGuessClue(
                stage,
                DailyGuessClueKind.Genres,
                Values: puzzle.Genres,
                Number: puzzle.Year is { } year ? DailyGuessRules.DecadeStart(year) : null),
            3 => new DailyGuessClue(
                stage,
                DailyGuessClueKind.Facts,
                Values: DirectorsOf(credits),
                Number: puzzle.RuntimeMinutes,
                CountryCode: puzzle.CountryCode,
                LanguageCode: puzzle.LanguageCode),
            4 => BuildCastClue(credits, stage),
            5 => await BuildSceneClueAsync(puzzle, stage, EasierSceneLevel, cancellationToken),
            6 => new DailyGuessClue(
                stage,
                DailyGuessClueKind.Plot,
                Number: puzzle.Year,
                Text: string.IsNullOrWhiteSpace(puzzle.Overview)
                    ? null
                    : DailyGuessRules.MaskTitle(puzzle.Overview, puzzle.Title, puzzle.OriginalTitle)),
            _ => null,
        };

    private async Task<DailyGuessClue> BuildSceneClueAsync(
        DailyPuzzleMovie puzzle,
        int stage,
        int level,
        CancellationToken cancellationToken)
    {
        var image = string.IsNullOrWhiteSpace(puzzle.BackdropPath)
            ? null
            : await images.GetObscuredSceneAsync(puzzle.MovieId, puzzle.BackdropPath, level, cancellationToken);
        return new DailyGuessClue(stage, DailyGuessClueKind.Scene, ImageDataUri: image);
    }
}
