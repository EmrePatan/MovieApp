using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Common;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Catalog;
using MovieApp.Application.Models.Providers;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class MovieRepository(
    ApplicationDbContext dbContext,
    IContentSearchTitleSynchronizer contentSearchTitleSynchronizer,
    IMovieCatalogDetailsCacheInvalidator movieCatalogDetailsCacheInvalidator) : IMovieRepository
{
    public async Task<Movie?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await dbContext.Movies
            .AsNoTracking()
            .Include(movie => movie.MovieGenres)
            .ThenInclude(movieGenre => movieGenre.Genre)
            .FirstOrDefaultAsync(movie => movie.Id == id, cancellationToken);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Movies.AsNoTracking().AnyAsync(movie => movie.Id == id, cancellationToken);

    public async Task<MovieReleaseDateLookup> GetReleaseDateLookupAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var releaseDate = await dbContext.Movies
            .AsNoTracking()
            .Where(movie => movie.Id == id)
            .Select(movie => new { movie.ReleaseDate })
            .FirstOrDefaultAsync(cancellationToken);

        return releaseDate is null
            ? default
            : new MovieReleaseDateLookup(true, releaseDate.ReleaseDate);
    }

    public async Task<CatalogProviderLookup?> GetProviderLookupByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Movies
            .AsNoTracking()
            .Where(movie => movie.Id == id)
            .Select(movie => new CatalogProviderLookup(movie.TmdbId, movie.OriginalLanguage))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Movie?> GetByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Movies
            .Include(movie => movie.MovieGenres)
            .ThenInclude(movieGenre => movieGenre.Genre)
            .FirstOrDefaultAsync(movie => movie.TmdbId == tmdbId, cancellationToken);
    }

    public async Task<Movie?> GetByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default)
    {
        var normalized = ImdbIdNormalizer.Normalize(imdbId);
        if (normalized is null)
        {
            return null;
        }

        return await dbContext.Movies
            .AsNoTracking()
            .FirstOrDefaultAsync(movie => movie.ImdbId == normalized, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetTmdbIdsByIdsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var movies = await dbContext.Movies
            .AsNoTracking()
            .Where(movie => ids.Contains(movie.Id))
            .Select(movie => new { movie.Id, movie.TmdbId })
            .ToListAsync(cancellationToken);

        return movies
            .Where(movie => movie.TmdbId.HasValue)
            .ToDictionary(movie => movie.Id, movie => movie.TmdbId!.Value);
    }

    public async Task<IReadOnlyDictionary<Guid, ContentProductionContext>> GetProductionContextsByIdsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, ContentProductionContext>();
        }

        var movies = await dbContext.Movies
            .AsNoTracking()
            .Where(movie => ids.Contains(movie.Id))
            .Select(movie => new { movie.Id, movie.OriginalLanguage, movie.PrimaryOriginCountryCode })
            .ToListAsync(cancellationToken);

        return movies.ToDictionary(
            movie => movie.Id,
            movie => new ContentProductionContext(movie.OriginalLanguage, movie.PrimaryOriginCountryCode));
    }

    public async Task<Movie> UpsertFromProviderAsync(
        MovieProviderDetails details,
        CancellationToken cancellationToken = default)
    {
        Movie? movie = null;

        if (details.TmdbId.HasValue)
        {
            movie = await dbContext.Movies
                .Include(existingMovie => existingMovie.MovieGenres)
                .ThenInclude(movieGenre => movieGenre.Genre)
                .FirstOrDefaultAsync(
                    existingMovie => existingMovie.TmdbId == details.TmdbId,
                    cancellationToken);
        }

        var utcNow = DateTime.UtcNow;

        if (movie is null)
        {
            movie = new Movie
            {
                Id = Guid.NewGuid(),
                CreatedAt = utcNow
            };

            dbContext.Movies.Add(movie);
        }

        ApplyProviderDetails(movie, details, utcNow);

        await SyncGenresAsync(movie, details.Genres, cancellationToken);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            throw new MovieExternalIdPersistenceConflictException(
                details.TmdbId,
                details.ExternalId,
                exception);
        }

        return movie;
    }

    public async Task<IReadOnlyList<Movie>> UpsertFromProviderBatchAsync(
        IReadOnlyList<MovieProviderDetails> details,
        CancellationToken cancellationToken = default)
    {
        if (details.Count == 0)
        {
            return [];
        }

        var tmdbIds = details
            .Where(detail => detail.TmdbId.HasValue)
            .Select(detail => detail.TmdbId!.Value)
            .Distinct()
            .ToList();

        var existingMovies = tmdbIds.Count == 0
            ? []
            : await dbContext.Movies
                .Include(movie => movie.MovieGenres)
                .ThenInclude(movieGenre => movieGenre.Genre)
                .Where(movie => movie.TmdbId.HasValue && tmdbIds.Contains(movie.TmdbId.Value))
                .ToListAsync(cancellationToken);

        var moviesByTmdbId = existingMovies
            .Where(movie => movie.TmdbId.HasValue)
            .ToDictionary(movie => movie.TmdbId!.Value);

        var genresByName = await LoadGenresByNameAsync(
            details.SelectMany(detail => detail.Genres),
            cancellationToken);

        var utcNow = DateTime.UtcNow;
        var results = new List<Movie>(details.Count);

        foreach (var detail in details)
        {
            Movie movie;

            if (detail.TmdbId.HasValue && moviesByTmdbId.TryGetValue(detail.TmdbId.Value, out var existingMovie))
            {
                movie = existingMovie;
            }
            else
            {
                movie = new Movie
                {
                    Id = Guid.NewGuid(),
                    CreatedAt = utcNow
                };

                dbContext.Movies.Add(movie);

                if (detail.TmdbId.HasValue)
                {
                    moviesByTmdbId[detail.TmdbId.Value] = movie;
                }
            }

            ApplyProviderDetails(movie, detail, utcNow);
            SyncGenresWithContext(movie, detail.Genres, genresByName, utcNow);
            results.Add(movie);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            dbContext.ChangeTracker.Clear();
            throw new MovieExternalIdPersistenceConflictException(
                null,
                string.Empty,
                exception);
        }

        return results;
    }

    public async Task<IReadOnlyDictionary<int, Guid>> GetExistingIdsByTmdbIdsAsync(
        IReadOnlyList<int> tmdbIds,
        CancellationToken cancellationToken = default)
    {
        var distinctIds = tmdbIds
            .Where(tmdbId => tmdbId > 0)
            .Distinct()
            .ToList();

        if (distinctIds.Count == 0)
        {
            return new Dictionary<int, Guid>();
        }

        return await dbContext.Movies
            .AsNoTracking()
            .Where(movie => movie.TmdbId.HasValue && distinctIds.Contains(movie.TmdbId.Value))
            .Select(movie => new { movie.TmdbId, movie.Id })
            .ToDictionaryAsync(
                movie => movie.TmdbId!.Value,
                movie => movie.Id,
                cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, Guid>> EnsureFromSummariesAsync(
        IReadOnlyList<MovieProviderSummary> summaries,
        CancellationToken cancellationToken = default)
    {
        var summariesByTmdbId = new Dictionary<int, MovieProviderSummary>();
        foreach (var summary in summaries)
        {
            if (summary.TmdbId is > 0)
            {
                summariesByTmdbId[summary.TmdbId.Value] = summary;
            }
        }

        if (summariesByTmdbId.Count == 0)
        {
            return new Dictionary<int, Guid>();
        }

        var tmdbIds = summariesByTmdbId.Keys.ToList();
        var existingMovies = await dbContext.Movies
            .Include(movie => movie.MovieGenres)
            .Where(movie => movie.TmdbId.HasValue && tmdbIds.Contains(movie.TmdbId.Value))
            .ToDictionaryAsync(movie => movie.TmdbId!.Value, cancellationToken);

        var mutableExistingIds = existingMovies.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Id);

        var utcNow = DateTime.UtcNow;
        var insertedMovies = new List<Movie>();
        var genreSyncTargets = new List<(Movie Movie, IReadOnlyList<string> GenreNames)>();
        var repairedMovieIds = new List<Guid>();
        var genreNamesToLoad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (tmdbId, summary) in summariesByTmdbId)
        {
            var genreNames = ResolveSummaryMovieGenreNames(summary);
            foreach (var genreName in genreNames)
            {
                genreNamesToLoad.Add(genreName);
            }

            if (existingMovies.TryGetValue(tmdbId, out var existingMovie))
            {
                if (existingMovie.MovieGenres.Count == 0 && genreNames.Count > 0)
                {
                    genreSyncTargets.Add((existingMovie, genreNames));
                    repairedMovieIds.Add(existingMovie.Id);
                }

                continue;
            }

            var movie = new Movie
            {
                Id = Guid.NewGuid(),
                TmdbId = summary.TmdbId,
                TvdbId = summary.TvdbId,
                ImdbId = ImdbIdNormalizer.Normalize(summary.ImdbId),
                Title = summary.Title,
                OriginalTitle = summary.OriginalTitle,
                Overview = summary.Overview,
                ReleaseDate = summary.ReleaseDate,
                PosterPath = summary.PosterPath,
                OriginalLanguage = summary.OriginalLanguage,
                PrimaryOriginCountryCode = summary.PrimaryOriginCountryCode,
                VoteAverage = summary.VoteAverage,
                VoteCount = summary.VoteCount,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            };

            dbContext.Movies.Add(movie);
            existingMovies[tmdbId] = movie;
            mutableExistingIds[tmdbId] = movie.Id;
            insertedMovies.Add(movie);

            if (genreNames.Count > 0)
            {
                genreSyncTargets.Add((movie, genreNames));
            }
        }

        if (genreSyncTargets.Count == 0 && insertedMovies.Count == 0)
        {
            return mutableExistingIds;
        }

        if (genreSyncTargets.Count > 0)
        {
            var genresByName = await LoadGenresByNameAsync(genreNamesToLoad, cancellationToken);
            foreach (var (movie, genreNames) in genreSyncTargets)
            {
                SyncSummaryGenresAddOnly(movie, genreNames, genresByName, utcNow);
            }
        }

        if (!dbContext.ChangeTracker.HasChanges())
        {
            return mutableExistingIds;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);

            foreach (var movie in insertedMovies)
            {
                await contentSearchTitleSynchronizer.SyncCatalogTitlesAsync(
                    CatalogContentType.Movie,
                    movie.Id,
                    movie.Title,
                    movie.OriginalTitle,
                    cancellationToken);
            }

            foreach (var movieId in repairedMovieIds.Distinct())
            {
                await movieCatalogDetailsCacheInvalidator.InvalidateAsync(movieId, cancellationToken);
            }

            return mutableExistingIds;
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            return await GetExistingIdsByTmdbIdsAsync(tmdbIds, cancellationToken);
        }
    }

    private static IReadOnlyList<string> ResolveSummaryMovieGenreNames(MovieProviderSummary summary) =>
        summary.GenreTmdbIds is { Count: > 0 }
            ? TmdbGenreIdMap.MapMovieTmdbIdsToGenreNames(summary.GenreTmdbIds)
            : [];

    private async Task SyncGenresAsync(
        Movie movie,
        IReadOnlyList<string> genreNames,
        CancellationToken cancellationToken)
    {
        var genresByName = await LoadGenresByNameAsync(genreNames, cancellationToken);
        SyncGenresWithContext(movie, genreNames, genresByName, DateTime.UtcNow);
    }

    private async Task<Dictionary<string, Genre>> LoadGenresByNameAsync(
        IEnumerable<string> genreNames,
        CancellationToken cancellationToken)
    {
        var normalizedGenreNames = genreNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedGenreNames.Count == 0)
        {
            return new Dictionary<string, Genre>(StringComparer.OrdinalIgnoreCase);
        }

        var existingGenres = await dbContext.Genres
            .Where(genre => normalizedGenreNames.Contains(genre.Name))
            .ToListAsync(cancellationToken);

        return existingGenres.ToDictionary(
            genre => genre.Name,
            StringComparer.OrdinalIgnoreCase);
    }

    private static void ApplyProviderDetails(Movie movie, MovieProviderDetails details, DateTime utcNow)
    {
        movie.TmdbId = details.TmdbId;
        movie.TvdbId = details.TvdbId;
        movie.ImdbId = ImdbIdNormalizer.Normalize(details.ImdbId);
        movie.Title = details.Title;
        movie.OriginalTitle = details.OriginalTitle;
        movie.Overview = details.Overview;
        movie.ReleaseDate = details.ReleaseDate;
        movie.RuntimeMinutes = details.RuntimeMinutes;
        movie.PosterPath = details.PosterPath;
        movie.BackdropPath = details.BackdropPath;
        movie.OriginalLanguage = details.OriginalLanguage;
        if (IsPersistableCountryCode(details.PrimaryOriginCountryCode))
        {
            movie.PrimaryOriginCountryCode = details.PrimaryOriginCountryCode;
        }
        movie.VoteAverage = details.VoteAverage;
        movie.VoteCount = details.VoteCount;

        if (details.TmdbCollectionId.HasValue)
        {
            movie.TmdbCollectionId = details.TmdbCollectionId;
            movie.CollectionName = details.CollectionName;
            movie.CollectionPosterPath = details.CollectionPosterPath;
            movie.CollectionBackdropPath = details.CollectionBackdropPath;
        }
        else
        {
            movie.TmdbCollectionId = null;
            movie.CollectionName = null;
            movie.CollectionPosterPath = null;
            movie.CollectionBackdropPath = null;
        }

        if (details.Extras is not null)
        {
            movie.DetailExtrasJson = CatalogDetailExtrasJson.Serialize(details.Extras);
        }

        movie.TmdbMetadataUpdatedAtUtc = utcNow;
        movie.UpdatedAt = utcNow;
    }

    private void SyncSummaryGenresAddOnly(
        Movie movie,
        IReadOnlyList<string> genreNames,
        Dictionary<string, Genre> genresByName,
        DateTime utcNow)
    {
        var normalizedGenreNames = genreNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var genreName in normalizedGenreNames)
        {
            if (!genresByName.TryGetValue(genreName, out var genre))
            {
                genre = new Genre
                {
                    Id = Guid.NewGuid(),
                    Name = genreName,
                    CreatedAt = utcNow
                };

                dbContext.Genres.Add(genre);
                genresByName[genreName] = genre;
            }

            var alreadyLinked = movie.MovieGenres.Any(movieGenre => movieGenre.GenreId == genre.Id);
            if (!alreadyLinked)
            {
                movie.MovieGenres.Add(new MovieGenre
                {
                    MovieId = movie.Id,
                    GenreId = genre.Id,
                    Genre = genre,
                    Movie = movie
                });
            }
        }
    }

    private void SyncGenresWithContext(
        Movie movie,
        IReadOnlyList<string> genreNames,
        Dictionary<string, Genre> genresByName,
        DateTime utcNow)
    {
        var normalizedGenreNames = genreNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var linkedGenreIds = new HashSet<Guid>();

        foreach (var genreName in normalizedGenreNames)
        {
            if (!genresByName.TryGetValue(genreName, out var genre))
            {
                genre = new Genre
                {
                    Id = Guid.NewGuid(),
                    Name = genreName,
                    CreatedAt = utcNow
                };

                dbContext.Genres.Add(genre);
                genresByName[genreName] = genre;
            }

            linkedGenreIds.Add(genre.Id);

            var alreadyLinked = movie.MovieGenres.Any(movieGenre => movieGenre.GenreId == genre.Id);
            if (!alreadyLinked)
            {
                movie.MovieGenres.Add(new MovieGenre
                {
                    MovieId = movie.Id,
                    GenreId = genre.Id,
                    Genre = genre,
                    Movie = movie
                });
            }
        }

        var genresToRemove = movie.MovieGenres
            .Where(movieGenre => !linkedGenreIds.Contains(movieGenre.GenreId))
            .ToList();

        foreach (var movieGenre in genresToRemove)
        {
            movie.MovieGenres.Remove(movieGenre);
        }
    }

    private static bool IsPersistableCountryCode(string? value) =>
        value is { Length: 2 } && char.IsLetter(value[0]) && char.IsLetter(value[1]);
}
