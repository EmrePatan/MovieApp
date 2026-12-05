using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Abstractions.Persistence;

public interface IDailyPuzzleRepository
{
    /// <summary>
    /// Returns the film for <paramref name="date"/>, choosing and saving one on first use. Two requests that
    /// race to create the same day agree on one film. Null when no film qualifies yet.
    /// </summary>
    Task<DailyPuzzleMovie?> GetOrCreatePuzzleMovieAsync(
        DateOnly puzzleDate,
        int minVoteCount,
        ulong seed,
        CancellationToken cancellationToken = default);

    Task<DailyPuzzleAttempt?> GetAttemptAsync(
        DateOnly puzzleDate,
        string playerKeyHash,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds one guess slot if the attempt still has exactly <paramref name="expectedGuessCount"/> slots and is
    /// in progress. Returns the stored attempt either way, so a repeated or racing call changes nothing.
    /// </summary>
    Task<DailyPuzzleAttempt> TryRecordGuessAsync(
        DateOnly puzzleDate,
        string playerKeyHash,
        int expectedGuessCount,
        Guid guess,
        DailyPuzzleStatus statusAfter,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims every unclaimed attempt stored under <paramref name="playerKeyHash"/> for the user. Rows already
    /// claimed (by this or another account) are left alone. Returns how many rows changed.
    /// </summary>
    Task<int> LinkAttemptsToUserAsync(
        string playerKeyHash,
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Distinct days the user solved the puzzle, ascending.</summary>
    Task<IReadOnlyList<DateOnly>> GetWonDatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, DailyPuzzleMovieSummary>> GetMovieSummariesAsync(
        IReadOnlyCollection<Guid> movieIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DailyPuzzleMovieSummary>> SearchMoviesAsync(
        string query,
        int minVoteCount,
        int limit,
        CancellationToken cancellationToken = default);
}

public sealed record DailyPuzzleMovie(
    Guid MovieId,
    string Title,
    string? OriginalTitle,
    int? Year,
    string? Overview,
    int? RuntimeMinutes,
    string? CountryCode,
    string? LanguageCode,
    string? BackdropPath,
    string? PosterPath,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Cast,
    IReadOnlyList<string>? Directors = null);

public sealed record DailyPuzzleMovieSummary(Guid MovieId, string Title, int? Year);
