using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Common;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence.Search;

namespace MovieApp.Infrastructure.Persistence.Repositories;

/// <summary>Uses its own context per call; the daily puzzle is read on every guess and must not share tracked state.</summary>
public sealed class DailyPuzzleRepository(IDbContextFactory<ApplicationDbContext> dbContextFactory)
    : IDailyPuzzleRepository
{
    private const int MinCastMembers = 2;
    private const int CastClueSize = 3;

    public async Task<DailyPuzzleMovie?> GetOrCreatePuzzleMovieAsync(
        DateOnly puzzleDate,
        int minVoteCount,
        ulong seed,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var movieId = await FindPuzzleMovieIdAsync(dbContext, puzzleDate, cancellationToken);
        if (movieId is null)
        {
            movieId = await CreatePuzzleAsync(dbContext, puzzleDate, minVoteCount, seed, cancellationToken);
        }

        return movieId is null
            ? null
            : await LoadPuzzleMovieAsync(dbContext, movieId.Value, cancellationToken);
    }

    public async Task<DailyPuzzleAttempt?> GetAttemptAsync(
        DateOnly puzzleDate,
        string playerKeyHash,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.DailyPuzzleAttempts.AsNoTracking()
            .FirstOrDefaultAsync(
                attempt => attempt.PuzzleDate == puzzleDate && attempt.PlayerKeyHash == playerKeyHash,
                cancellationToken);
    }

    public async Task<DailyPuzzleAttempt> TryRecordGuessAsync(
        DateOnly puzzleDate,
        string playerKeyHash,
        int expectedGuessCount,
        Guid guess,
        DailyPuzzleStatus statusAfter,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var attempt = await dbContext.DailyPuzzleAttempts.FirstOrDefaultAsync(
            item => item.PuzzleDate == puzzleDate && item.PlayerKeyHash == playerKeyHash,
            cancellationToken);

        if (attempt is null)
        {
            if (expectedGuessCount != 0)
            {
                // The caller saw a row that is gone. Nothing to extend.
                return NewAttempt(puzzleDate, playerKeyHash, nowUtc);
            }

            attempt = NewAttempt(puzzleDate, playerKeyHash, nowUtc);
            dbContext.DailyPuzzleAttempts.Add(attempt);
        }
        else if (attempt.Status != DailyPuzzleStatus.InProgress || attempt.Guesses.Count != expectedGuessCount)
        {
            return attempt;
        }

        attempt.Guesses = [.. attempt.Guesses, guess];
        attempt.Status = statusAfter;
        attempt.Version++;
        attempt.UpdatedAtUtc = nowUtc;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return attempt;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request took this slot first. What it stored is the truth.
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            // Two first guesses raced to create the row.
        }

        await using var readContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await readContext.DailyPuzzleAttempts.AsNoTracking()
            .FirstAsync(
                item => item.PuzzleDate == puzzleDate && item.PlayerKeyHash == playerKeyHash,
                cancellationToken);
    }

    public async Task<int> LinkAttemptsToUserAsync(
        string playerKeyHash,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.DailyPuzzleAttempts
            .Where(attempt => attempt.PlayerKeyHash == playerKeyHash && attempt.UserId == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(attempt => attempt.UserId, userId), cancellationToken);
    }

    public async Task<IReadOnlyList<DateOnly>> GetWonDatesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.DailyPuzzleAttempts.AsNoTracking()
            .Where(attempt => attempt.UserId == userId && attempt.Status == DailyPuzzleStatus.Won)
            .Select(attempt => attempt.PuzzleDate)
            .Distinct()
            .OrderBy(date => date)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, DailyPuzzleMovieSummary>> GetMovieSummariesAsync(
        IReadOnlyCollection<Guid> movieIds,
        CancellationToken cancellationToken = default)
    {
        if (movieIds.Count == 0)
        {
            return new Dictionary<Guid, DailyPuzzleMovieSummary>();
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await dbContext.Movies.AsNoTracking()
            .Where(movie => movieIds.Contains(movie.Id))
            .Select(movie => new { movie.Id, movie.Title, movie.ReleaseDate })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            row => row.Id,
            row => new DailyPuzzleMovieSummary(row.Id, row.Title, row.ReleaseDate?.Year));
    }

    public async Task<IReadOnlyList<DailyPuzzleMovieSummary>> SearchMoviesAsync(
        string query,
        int minVoteCount,
        int limit,
        CancellationToken cancellationToken = default)
    {
        // The shared title matcher feeds the text straight into LIKE patterns, so a typed % or _ would act as a
        // wildcard. Titles do not need them, so they are dropped rather than escaped.
        var plainQuery = query.Replace('%', ' ').Replace('_', ' ').Replace('\\', ' ');
        var match = SearchQueryMatch.FromQuery(plainQuery);
        if (match.IsEmpty)
        {
            return [];
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var candidates = dbContext.Movies.AsNoTracking().Where(movie => movie.VoteCount >= minVoteCount);
        var rows = await SearchCatalogContentQuery
            .WhereMovieMatchesSearch(candidates, dbContext, match)
            .OrderByDescending(movie => movie.VoteCount)
            .ThenBy(movie => movie.Id)
            .Take(limit)
            .Select(movie => new { movie.Id, movie.Title, movie.ReleaseDate })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new DailyPuzzleMovieSummary(row.Id, row.Title, row.ReleaseDate?.Year))
            .ToList();
    }

    private static DailyPuzzleAttempt NewAttempt(DateOnly date, string playerKeyHash, DateTime nowUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            PuzzleDate = date,
            PlayerKeyHash = playerKeyHash,
            Guesses = [],
            Status = DailyPuzzleStatus.InProgress,
            Version = 0,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };

    private static Task<Guid?> FindPuzzleMovieIdAsync(
        ApplicationDbContext dbContext,
        DateOnly date,
        CancellationToken cancellationToken) =>
        dbContext.DailyPuzzles.AsNoTracking()
            .Where(puzzle => puzzle.PuzzleDate == date)
            .Select(puzzle => (Guid?)puzzle.MovieId)
            .FirstOrDefaultAsync(cancellationToken);

    private static async Task<Guid?> CreatePuzzleAsync(
        ApplicationDbContext dbContext,
        DateOnly date,
        int minVoteCount,
        ulong seed,
        CancellationToken cancellationToken)
    {
        IQueryable<Movie> eligible = dbContext.Movies.AsNoTracking()
            .Where(movie =>
                movie.VoteCount >= minVoteCount
                && movie.PosterPath != null
                && movie.BackdropPath != null
                && movie.Overview != null
                && movie.Overview != string.Empty
                && movie.ReleaseDate != null
                && movie.MovieGenres.Any()
                && movie.MoviePeople.Count(person => person.CreditType == CreditType.Cast) >= MinCastMembers);

        // Prefer a film that has never been a puzzle; once every film has had its turn, repeat.
        var fresh = eligible.Where(movie => !dbContext.DailyPuzzles.Any(puzzle => puzzle.MovieId == movie.Id));
        var pool = await fresh.AnyAsync(cancellationToken) ? fresh : eligible;

        var count = await pool.CountAsync(cancellationToken);
        if (count == 0)
        {
            return null;
        }

        var movieId = await pool
            .OrderBy(movie => movie.Id)
            .Skip((int)(seed % (ulong)count))
            .Select(movie => movie.Id)
            .FirstAsync(cancellationToken);

        dbContext.DailyPuzzles.Add(new DailyPuzzle
        {
            PuzzleDate = date,
            MovieId = movieId,
            CreatedAtUtc = DateTime.UtcNow,
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return movieId;
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            // Another instance created the day first. Its choice is the puzzle.
            dbContext.ChangeTracker.Clear();
            return await FindPuzzleMovieIdAsync(dbContext, date, cancellationToken);
        }
    }

    private static async Task<DailyPuzzleMovie?> LoadPuzzleMovieAsync(
        ApplicationDbContext dbContext,
        Guid movieId,
        CancellationToken cancellationToken)
    {
        var movie = await dbContext.Movies.AsNoTracking()
            .Where(item => item.Id == movieId)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.OriginalTitle,
                item.ReleaseDate,
                item.Overview,
                item.RuntimeMinutes,
                item.PrimaryOriginCountryCode,
                item.OriginalLanguage,
                item.BackdropPath,
                item.PosterPath,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (movie is null)
        {
            return null;
        }

        var genres = await dbContext.MovieGenres.AsNoTracking()
            .Where(link => link.MovieId == movieId)
            .Select(link => link.Genre.Name)
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);

        // Credits carry no billing order. The people who appear in the most catalog titles are the likeliest
        // to be the recognisable names, so they make the fairest hint.
        var cast = await dbContext.MoviePeople.AsNoTracking()
            .Where(link => link.MovieId == movieId && link.CreditType == CreditType.Cast)
            .OrderByDescending(link => link.Person.MoviePeople.Count)
            .ThenBy(link => link.Person.Name)
            .Select(link => link.Person.Name)
            .Take(CastClueSize)
            .ToListAsync(cancellationToken);

        var directors = await dbContext.MoviePeople.AsNoTracking()
            .Where(link => link.MovieId == movieId && link.CreditType == CreditType.Crew && link.Job == "Director")
            .Select(link => link.Person.Name)
            .Distinct()
            .OrderBy(name => name)
            .Take(2)
            .ToListAsync(cancellationToken);

        return new DailyPuzzleMovie(
            movie.Id,
            movie.Title,
            movie.OriginalTitle,
            movie.ReleaseDate?.Year,
            movie.Overview,
            movie.RuntimeMinutes,
            movie.PrimaryOriginCountryCode,
            movie.OriginalLanguage,
            movie.BackdropPath,
            movie.PosterPath,
            genres,
            cast,
            directors);
    }
}
