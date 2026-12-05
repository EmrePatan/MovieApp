using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.DailyGuess;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.UnitTests.DailyGuess;

public sealed class DailyGuessAccountServiceTests
{
    private const string PlayerKey = "player-key-0123456789";

    private static readonly Guid SignedInUser = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    private readonly Repository _repository = new();
    private readonly Invalidator _invalidator = new();

    private DailyGuessAccountService CreateService(bool authenticated = true) =>
        new(
            _repository,
            new CurrentUser(authenticated),
            _invalidator,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Link_ClaimsTheRowsOfTheKeyAndRefreshesTheCachedInsights()
    {
        _repository.UnclaimedRows = 3;

        var linked = await CreateService().LinkAsync(PlayerKey);

        Assert.Equal(3, linked);
        Assert.Equal(DailyGuessRules.HashPlayerKey(PlayerKey), _repository.LinkedHash);
        Assert.Equal(SignedInUser, _repository.LinkedUser);
        Assert.Equal([SignedInUser], _invalidator.Invalidated);
    }

    [Fact]
    public async Task Link_WhenNothingIsNewLeavesTheCacheAlone()
    {
        _repository.UnclaimedRows = 0;

        var linked = await CreateService().LinkAsync(PlayerKey);

        Assert.Equal(0, linked);
        Assert.Empty(_invalidator.Invalidated);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("has spaces in it which is not allowed")]
    public async Task Link_RejectsAMalformedKey(string? key)
    {
        await Assert.ThrowsAsync<ValidationException>(() => CreateService().LinkAsync(key));

        Assert.Null(_repository.LinkedHash);
    }

    [Fact]
    public async Task Link_RequiresASignedInUser()
    {
        await Assert.ThrowsAsync<AuthenticationException>(() => CreateService(authenticated: false).LinkAsync(PlayerKey));

        Assert.Null(_repository.LinkedHash);
    }

    [Fact]
    public async Task GetStats_ReadsTheWinsOfTheUserAgainstTodayInUtc()
    {
        _repository.WonDates = [new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10)];

        var stats = await CreateService().GetStatsAsync(SignedInUser);

        Assert.Equal(new DailyGuessPlayerStats(3, 3, 3), stats);
    }

    private sealed class CurrentUser(bool authenticated) : ICurrentUser
    {
        public bool IsAuthenticated => authenticated;

        public Guid? UserId => authenticated ? SignedInUser : null;
    }

    private sealed class Invalidator : IUserAnalyticsCacheInvalidator
    {
        public List<Guid> Invalidated { get; } = [];

        public Task InvalidateForUserAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            Invalidated.Add(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Repository : IDailyPuzzleRepository
    {
        public int UnclaimedRows { get; set; }

        public string? LinkedHash { get; private set; }

        public Guid? LinkedUser { get; private set; }

        public IReadOnlyList<DateOnly> WonDates { get; set; } = [];

        public Task<int> LinkAttemptsToUserAsync(string playerKeyHash, Guid userId, CancellationToken cancellationToken = default)
        {
            LinkedHash = playerKeyHash;
            LinkedUser = userId;
            return Task.FromResult(UnclaimedRows);
        }

        public Task<IReadOnlyList<DateOnly>> GetWonDatesAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(WonDates);

        public Task<DailyPuzzleMovie?> GetOrCreatePuzzleMovieAsync(DateOnly puzzleDate, int minVoteCount, ulong seed, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DailyPuzzleAttempt?> GetAttemptAsync(DateOnly puzzleDate, string playerKeyHash, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DailyPuzzleAttempt> TryRecordGuessAsync(DateOnly puzzleDate, string playerKeyHash, int expectedGuessCount, Guid guess, DailyPuzzleStatus statusAfter, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, DailyPuzzleMovieSummary>> GetMovieSummariesAsync(IReadOnlyCollection<Guid> movieIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DailyPuzzleMovieSummary>> SearchMoviesAsync(string query, int minVoteCount, int limit, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
