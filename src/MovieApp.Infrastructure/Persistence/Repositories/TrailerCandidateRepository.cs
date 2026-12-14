using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class TrailerCandidateRepository(ApplicationDbContext dbContext) : ITrailerCandidateRepository
{
    public async Task<IReadOnlyList<TrailerCandidate>> GetFollowedTitlesAsync(
        CancellationToken cancellationToken = default)
    {
        var movies = await dbContext.Movies
            .AsNoTracking()
            .Where(movie => movie.TmdbId != null && dbContext.CatalogFollows.Any(follow =>
                follow.ContentType == CatalogContentType.Movie
                && follow.ContentId == movie.Id
                && follow.NotifyMovieRelease))
            .Select(movie => new { movie.Id, movie.TmdbId })
            .ToListAsync(cancellationToken);

        var shows = await dbContext.TvShows
            .AsNoTracking()
            .Where(show => show.TmdbId != null && dbContext.CatalogFollows.Any(follow =>
                follow.ContentType == CatalogContentType.Tv
                && follow.ContentId == show.Id
                && follow.BaselineEstablishedAtUtc != null))
            .Select(show => new { show.Id, show.TmdbId })
            .ToListAsync(cancellationToken);

        return movies
            .Select(movie => new TrailerCandidate(CatalogContentType.Movie, movie.Id, movie.TmdbId!.Value))
            .Concat(shows.Select(show => new TrailerCandidate(CatalogContentType.Tv, show.Id, show.TmdbId!.Value)))
            .ToList();
    }
}
