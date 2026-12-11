using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.People;
using MovieApp.Application.Services.TvShows;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

/// <summary>
/// Uses the catalog row when it exists; otherwise imports it through the same services as
/// <c>GET api/movies/tmdb/{id}</c>, <c>api/tv-shows/tmdb/{id}</c> and <c>api/people/tmdb/{id}</c>.
/// </summary>
public sealed class AwardCatalogResolver(
    ApplicationDbContext dbContext,
    IGetMovieByTmdbIdService movies,
    IGetTvShowByTmdbIdService tvShows,
    IGetPersonByTmdbIdService people) : IAwardCatalogResolver
{
    public async Task<Guid?> ResolveMovieAsync(int tmdbId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.Movies.AsNoTracking()
            .Where(movie => movie.TmdbId == tmdbId)
            .Select(movie => (Guid?)movie.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return existing ?? await ImportAsync(async () => (await movies.GetAsync(tmdbId, cancellationToken)).Id);
    }

    public async Task<Guid?> ResolveTvShowAsync(int tmdbId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.TvShows.AsNoTracking()
            .Where(show => show.TmdbId == tmdbId)
            .Select(show => (Guid?)show.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return existing ?? await ImportAsync(async () => (await tvShows.GetAsync(tmdbId, cancellationToken)).Id);
    }

    public async Task<Guid?> ResolvePersonAsync(int tmdbId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.People.AsNoTracking()
            .Where(person => person.TmdbId == tmdbId)
            .Select(person => (Guid?)person.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return existing ?? await ImportAsync(async () => (await people.GetAsync(tmdbId, cancellationToken)).Id);
    }

    private static async Task<Guid?> ImportAsync(Func<Task<Guid>> import)
    {
        try
        {
            var id = await import();
            return id == Guid.Empty ? null : id;
        }
        catch (NotFoundException)
        {
            return null;
        }
    }
}
