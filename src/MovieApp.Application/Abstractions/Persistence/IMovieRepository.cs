using MovieApp.Application.Models.Catalog;
using MovieApp.Application.Models.Providers;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Persistence;

public interface IMovieRepository
{
    Task<Movie?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    async Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var movie = await GetByIdAsync(id, cancellationToken);
        return movie is not null;
    }

    async Task<MovieReleaseDateLookup> GetReleaseDateLookupAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var movie = await GetByIdAsync(id, cancellationToken);
        return movie is null
            ? default
            : new MovieReleaseDateLookup(true, movie.ReleaseDate);
    }

    async Task<CatalogProviderLookup?> GetProviderLookupByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var movie = await GetByIdAsync(id, cancellationToken);
        return movie is null
            ? null
            : new CatalogProviderLookup(movie.TmdbId, movie.OriginalLanguage);
    }

    Task<Movie?> GetByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default);

    Task<Movie?> GetByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
        Task.FromResult<Movie?>(null);

    Task<IReadOnlyDictionary<Guid, int>> GetTmdbIdsByIdsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    Task<IReadOnlyDictionary<Guid, ContentProductionContext>> GetProductionContextsByIdsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    Task<IReadOnlyDictionary<int, Guid>> GetExistingIdsByTmdbIdsAsync(
        IReadOnlyList<int> tmdbIds,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    Task<Movie> UpsertFromProviderAsync(
        MovieProviderDetails details,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Movie>> UpsertFromProviderBatchAsync(
        IReadOnlyList<MovieProviderDetails> details,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    Task<IReadOnlyDictionary<int, Guid>> EnsureFromSummariesAsync(
        IReadOnlyList<MovieProviderSummary> summaries,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
