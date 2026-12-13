using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Credits;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.DailyGuess;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.UnitTests.DailyGuess;

public sealed class DailyGuessServiceTests
{
    private const string PlayerKey = "player-key-0123456789";
    private const string OtherPlayerKey = "other-player-key-0123456";
    private const string Today = "2026-12-02";

    private static readonly Guid AnswerId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private readonly FakeRepository _repository = new();
    private readonly FakeCredits _credits = new();
    private readonly DailyGuessService _service;

    public DailyGuessServiceTests()
    {
        _repository.AddMovie(AnswerId, "The Matrix", 1999);
        for (var index = 1; index <= 8; index++)
        {
            _repository.AddMovie(Guid.Parse($"00000000-0000-0000-0000-0000000001{index:00}"), $"Other film {index}", 2000 + index);
        }

        _repository.Puzzle = new DailyPuzzleMovie(
            AnswerId,
            "The Matrix",
            "The Matrix",
            1999,
            "A hacker learns the Matrix is not real. He fights back.",
            136,
            "US",
            "en",
            "/backdrop.jpg",
            "/poster.jpg",
            ["Action", "Science Fiction"]);

        _service = new DailyGuessService(
            _repository,
            new FakeImages(),
            _credits,
            Options.Create(new DailyGuessOptions()),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<DailyGuessService>.Instance);
    }

    private static Guid Other(int index) => Guid.Parse($"00000000-0000-0000-0000-0000000001{index:00}");

    [Fact]
    public async Task GetState_NewPlayer_SeesOnlyTheFirstClueAndNoAnswer()
    {
        var state = await _service.GetStateAsync(Today, PlayerKey);

        Assert.Equal(DailyPuzzleStatus.InProgress, state.Status);
        Assert.Empty(state.Guesses);
        var clue = Assert.Single(state.Clues);
        Assert.Equal(DailyGuessClueKind.Scene, clue.Kind);
        Assert.StartsWith("data:image/jpeg;base64,", clue.ImageDataUri, StringComparison.Ordinal);
        Assert.Null(state.Answer);
        Assert.Equal(6, state.MaxGuesses);
        Assert.Equal(DailyGuessRules.NumberFor(new DateOnly(2026, 12, 2)), state.Number);
    }

    [Fact]
    public async Task GetState_DoesNotCreateAnAttempt()
    {
        await _service.GetStateAsync(Today, PlayerKey);

        Assert.Empty(_repository.Attempts);
    }

    [Fact]
    public async Task WrongGuess_UnlocksTheNextClueInOrder()
    {
        var state = await _service.GuessAsync(Today, PlayerKey, Other(1));

        Assert.Equal(DailyPuzzleStatus.InProgress, state.Status);
        var entry = Assert.Single(state.Guesses);
        Assert.Equal(DailyGuessEntryResult.Wrong, entry.Result);
        Assert.Equal("Other film 1", entry.Title);
        Assert.Equal([DailyGuessClueKind.Scene, DailyGuessClueKind.Genres], state.Clues.Select(clue => clue.Kind));
        Assert.Equal(1990, state.Clues[1].Number);
        Assert.Null(state.Answer);
    }

    [Fact]
    public async Task Skip_CountsAsAGuessAndUnlocksTheNextClue()
    {
        var state = await _service.SkipAsync(Today, PlayerKey);

        Assert.Equal(DailyGuessEntryResult.Skipped, Assert.Single(state.Guesses).Result);
        Assert.Equal(2, state.Clues.Count);
    }

    [Fact]
    public async Task CorrectGuess_WinsAndRevealsEverythingIncludingTheAnswer()
    {
        await _service.GuessAsync(Today, PlayerKey, Other(1));
        var state = await _service.GuessAsync(Today, PlayerKey, AnswerId);

        Assert.Equal(DailyPuzzleStatus.Won, state.Status);
        Assert.Equal(DailyGuessEntryResult.Correct, state.Guesses[1].Result);
        Assert.Equal(6, state.Clues.Count);
        Assert.NotNull(state.Answer);
        Assert.Equal(AnswerId, state.Answer.MovieId);
        Assert.Equal("The Matrix", state.Answer.Title);
    }

    [Fact]
    public async Task SixMisses_LoseTheGameAndRevealTheAnswer()
    {
        DailyGuessState? state = null;
        for (var index = 1; index <= 5; index++)
        {
            state = await _service.GuessAsync(Today, PlayerKey, Other(index));
            Assert.Equal(DailyPuzzleStatus.InProgress, state.Status);
            Assert.Null(state.Answer);
        }

        state = await _service.SkipAsync(Today, PlayerKey);

        Assert.Equal(DailyPuzzleStatus.Lost, state.Status);
        Assert.Equal(6, state.Guesses.Count);
        Assert.NotNull(state.Answer);
    }

    [Fact]
    public async Task EveryClueBeforeTheEnd_NeverContainsTheTitle()
    {
        var seen = new List<DailyGuessClue>();
        for (var index = 1; index <= 5; index++)
        {
            var state = await _service.GuessAsync(Today, PlayerKey, Other(index));
            seen.AddRange(state.Clues);
        }

        foreach (var clue in seen)
        {
            Assert.DoesNotContain("Matrix", clue.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Matrix", string.Join(' ', clue.Values ?? []), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(seen, clue => clue.Kind == DailyGuessClueKind.Plot && clue.Text!.Contains("▇▇▇▇", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FinishedGame_IgnoresFurtherGuessesAndSkips()
    {
        await _service.GuessAsync(Today, PlayerKey, AnswerId);

        var afterGuess = await _service.GuessAsync(Today, PlayerKey, Other(1));
        var afterSkip = await _service.SkipAsync(Today, PlayerKey);

        Assert.Equal(DailyPuzzleStatus.Won, afterGuess.Status);
        Assert.Single(afterGuess.Guesses);
        Assert.Single(afterSkip.Guesses);
    }

    [Fact]
    public async Task PlayingAgainTheSameDay_ResumesInsteadOfRestarting()
    {
        await _service.GuessAsync(Today, PlayerKey, Other(1));
        await _service.GuessAsync(Today, PlayerKey, Other(2));

        var resumed = await _service.GetStateAsync(Today, PlayerKey);

        Assert.Equal(2, resumed.Guesses.Count);
        Assert.Equal(3, resumed.Clues.Count);
    }

    [Fact]
    public async Task Players_AreIndependent()
    {
        await _service.GuessAsync(Today, PlayerKey, AnswerId);

        var other = await _service.GetStateAsync(Today, OtherPlayerKey);

        Assert.Equal(DailyPuzzleStatus.InProgress, other.Status);
        Assert.Empty(other.Guesses);
    }

    [Fact]
    public async Task DuplicateGuess_IsRejected()
    {
        await _service.GuessAsync(Today, PlayerKey, Other(1));

        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.GuessAsync(Today, PlayerKey, Other(1)));

        Assert.Equal(DailyGuessErrorCodes.DuplicateGuess, error.ErrorCode);
    }

    [Fact]
    public async Task UnknownMovie_IsRejected()
    {
        var error = await Assert.ThrowsAsync<ValidationException>(
            () => _service.GuessAsync(Today, PlayerKey, Guid.NewGuid()));

        Assert.Equal(DailyGuessErrorCodes.UnknownMovie, error.ErrorCode);
    }

    [Fact]
    public async Task MissingMovieId_IsRejected()
    {
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.GuessAsync(Today, PlayerKey, null));

        Assert.Equal(DailyGuessErrorCodes.UnknownMovie, error.ErrorCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("not a valid key!!!!!!!!")]
    [InlineData(null)]
    public async Task InvalidPlayerKey_IsRejected(string? key)
    {
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.GetStateAsync(Today, key));

        Assert.Equal(DailyGuessErrorCodes.InvalidPlayerKey, error.ErrorCode);
    }

    [Theory]
    [InlineData("tomorrow")]
    [InlineData("2026-12-02T10:00:00Z")]
    [InlineData(null)]
    public async Task InvalidDate_IsRejected(string? date)
    {
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.GetStateAsync(date, PlayerKey));

        Assert.Equal(DailyGuessErrorCodes.InvalidDate, error.ErrorCode);
    }

    [Theory]
    [InlineData("2026-12-04")]
    [InlineData("2026-11-30")]
    public async Task DateOutsideTheEarthWideWindow_IsRejected(string date)
    {
        // Now is 02 Dec 12:00 UTC: the window is 02 Dec (UTC-12 .. UTC) through 03 Dec (UTC+14).
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.GetStateAsync(date, PlayerKey));

        Assert.Equal(DailyGuessErrorCodes.DateNotPlayable, error.ErrorCode);
        Assert.Empty(_repository.CreatedPuzzles);
    }

    [Fact]
    public async Task NoQualifyingFilm_ReportsThePuzzleAsUnavailable()
    {
        _repository.Puzzle = null;

        await Assert.ThrowsAsync<DailyPuzzleUnavailableException>(() => _service.GetStateAsync(Today, PlayerKey));
    }

    [Fact]
    public async Task CreditClues_TakeTopBilledCastAndDirectorsFromTheProvider()
    {
        var state = await _service.GuessAsync(Today, PlayerKey, AnswerId);

        var cast = Assert.Single(state.Clues, clue => clue.Kind == DailyGuessClueKind.Cast);
        Assert.Equal(["Keanu Reeves", "Carrie-Anne Moss", "Laurence Fishburne"], cast.Values);
        var facts = Assert.Single(state.Clues, clue => clue.Kind == DailyGuessClueKind.Facts);
        Assert.Equal(["Lana Wachowski"], facts.Values);
    }

    [Fact]
    public async Task Credits_AreNotRequestedBeforeAClueNeedsThem()
    {
        await _service.GetStateAsync(Today, PlayerKey);
        await _service.SkipAsync(Today, PlayerKey);

        Assert.Equal(0, _credits.Calls);
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task CreditsFailure_KeepsTheGamePlayableWithoutACastClue(Type failure)
    {
        _credits.Failure = (Exception)Activator.CreateInstance(failure)!;

        var state = await _service.GuessAsync(Today, PlayerKey, AnswerId);

        Assert.Equal([1, 2, 3, 5, 6], state.Clues.Select(clue => clue.Stage));
        Assert.Empty(Assert.Single(state.Clues, clue => clue.Kind == DailyGuessClueKind.Facts).Values!);
    }

    [Fact]
    public async Task Search_ShortQueryReturnsNothingWithoutHittingTheRepository()
    {
        var items = await _service.SearchAsync(" a ");

        Assert.Empty(items);
        Assert.Equal(0, _repository.SearchCalls);
    }

    [Fact]
    public async Task Search_ReturnsMatchesFromTheRepository()
    {
        var items = await _service.SearchAsync("matrix");

        var item = Assert.Single(items);
        Assert.Equal(AnswerId, item.MovieId);
        Assert.Equal(1999, item.Year);
    }

    [Fact]
    public async Task GuessingADuplicateCatalogRowOfTheAnswer_CountsAsCorrect()
    {
        var duplicateId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
        _repository.AddMovie(duplicateId, "the matrix", 1999);

        var state = await _service.GuessAsync(Today, PlayerKey, duplicateId);

        Assert.Equal(DailyPuzzleStatus.Won, state.Status);
        Assert.Equal(DailyGuessEntryResult.Correct, Assert.Single(state.Guesses).Result);
    }

    [Fact]
    public async Task Search_ShowsAFilmOnceWhenTheCatalogHasTwoRowsForIt()
    {
        _repository.AddMovie(Guid.Parse("00000000-0000-0000-0000-0000000000b2"), "The Matrix", 1999);

        var items = await _service.SearchAsync("matrix");

        Assert.Single(items);
    }

    private sealed class FakeCredits : IGetMovieCreditsService
    {
        public Exception? Failure { get; set; }

        public int Calls { get; private set; }

        public Task<CreditsResult> GetCreditsAsync(Guid movieId, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Failure is not null)
            {
                return Task.FromException<CreditsResult>(Failure);
            }

            return Task.FromResult(new CreditsResult(
                [
                    new CastMemberResult(3, "Laurence Fishburne", null, null, 2),
                    new CastMemberResult(1, "Keanu Reeves", null, null, 0),
                    new CastMemberResult(4, "Hugo Weaving", null, null, 3),
                    new CastMemberResult(2, "Carrie-Anne Moss", null, null, 1),
                ],
                [
                    new CrewMemberResult(5, "Lana Wachowski", "Directing", ["Director"], null),
                    new CrewMemberResult(6, "Bill Pope", "Camera", ["Director of Photography"], null),
                ]));
        }
    }

    private sealed class FakeImages : IDailyPuzzleImageService
    {
        public Task<string?> GetObscuredSceneAsync(
            Guid movieId,
            string backdropPath,
            int level,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>($"data:image/jpeg;base64,AAAA{level}");
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeRepository : IDailyPuzzleRepository
    {
        private readonly Dictionary<Guid, DailyPuzzleMovieSummary> _movies = [];

        public DailyPuzzleMovie? Puzzle { get; set; }

        public List<DailyPuzzleAttempt> Attempts { get; } = [];

        public List<DateOnly> CreatedPuzzles { get; } = [];

        public int SearchCalls { get; private set; }

        public void AddMovie(Guid id, string title, int year) => _movies[id] = new DailyPuzzleMovieSummary(id, title, year);

        public Task<DailyPuzzleMovie?> GetOrCreatePuzzleMovieAsync(
            DateOnly puzzleDate,
            int minVoteCount,
            ulong seed,
            CancellationToken cancellationToken = default)
        {
            CreatedPuzzles.Add(puzzleDate);
            return Task.FromResult(Puzzle);
        }

        public Task<DailyPuzzleAttempt?> GetAttemptAsync(
            DateOnly puzzleDate,
            string playerKeyHash,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Find(puzzleDate, playerKeyHash));

        public Task<DailyPuzzleAttempt> TryRecordGuessAsync(
            DateOnly puzzleDate,
            string playerKeyHash,
            int expectedGuessCount,
            Guid guess,
            DailyPuzzleStatus statusAfter,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            var attempt = Find(puzzleDate, playerKeyHash);
            if (attempt is null)
            {
                attempt = new DailyPuzzleAttempt
                {
                    Id = Guid.NewGuid(),
                    PuzzleDate = puzzleDate,
                    PlayerKeyHash = playerKeyHash,
                };
                Attempts.Add(attempt);
            }

            if (attempt.Status == DailyPuzzleStatus.InProgress && attempt.Guesses.Count == expectedGuessCount)
            {
                attempt.Guesses = [.. attempt.Guesses, guess];
                attempt.Status = statusAfter;
                attempt.Version++;
            }

            return Task.FromResult(attempt);
        }

        public Task<int> LinkAttemptsToUserAsync(
            string playerKeyHash,
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<DateOnly>> GetWonDatesAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>([]);

        public Task<IReadOnlyDictionary<Guid, DailyPuzzleMovieSummary>> GetMovieSummariesAsync(
            IReadOnlyCollection<Guid> movieIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, DailyPuzzleMovieSummary>>(
                _movies.Where(pair => movieIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

        public Task<IReadOnlyList<DailyPuzzleMovieSummary>> SearchMoviesAsync(
            string query,
            int minVoteCount,
            int limit,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            return Task.FromResult<IReadOnlyList<DailyPuzzleMovieSummary>>(
                _movies.Values.Where(movie => movie.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList());
        }

        private DailyPuzzleAttempt? Find(DateOnly puzzleDate, string playerKeyHash) =>
            Attempts.Find(attempt => attempt.PuzzleDate == puzzleDate && attempt.PlayerKeyHash == playerKeyHash);
    }
}
