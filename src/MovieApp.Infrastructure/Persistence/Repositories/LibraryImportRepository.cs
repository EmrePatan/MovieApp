using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Watchlists;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class LibraryImportRepository(ApplicationDbContext dbContext) : ILibraryImportRepository
{
    public void DiscardPendingChanges() => dbContext.ChangeTracker.Clear();

    public async Task<Guid?> FindEpisodeIdAsync(
        Guid tvShowId,
        int seasonNumber,
        int episodeNumber,
        CancellationToken cancellationToken = default) =>
        await dbContext.Episodes
            .AsNoTracking()
            .Where(episode => episode.Season.TvShowId == tvShowId
                && episode.Season.SeasonNumber == seasonNumber
                && episode.EpisodeNumber == episodeNumber)
            .Select(episode => (Guid?)episode.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> AddWatchedMovieAsync(
        Guid userId,
        Guid movieId,
        DateOnly? watchedOn,
        CancellationToken cancellationToken = default)
    {
        if (await dbContext.WatchedMovies.AnyAsync(
                watched => watched.UserId == userId && watched.MovieId == movieId, cancellationToken))
        {
            return false;
        }

        var utcNow = DateTime.UtcNow;
        var entity = WatchedMovie.Create(userId, movieId, utcNow);
        var (watchedAt, precision) = ResolveWatchDate(watchedOn, utcNow);
        entity.SetWatchedDate(watchedAt, precision, utcNow);
        return await TryInsertAsync(entity, cancellationToken);
    }

    public async Task<bool> AddWatchedEpisodeAsync(
        Guid userId,
        Guid episodeId,
        DateOnly? watchedOn,
        CancellationToken cancellationToken = default)
    {
        if (await dbContext.WatchedEpisodes.AnyAsync(
                watched => watched.UserId == userId && watched.EpisodeId == episodeId, cancellationToken))
        {
            return false;
        }

        var utcNow = DateTime.UtcNow;
        var entity = WatchedEpisode.Create(userId, episodeId, utcNow);
        var (watchedAt, precision) = ResolveWatchDate(watchedOn, utcNow);
        entity.SetWatchedDate(watchedAt, precision, utcNow);
        return await TryInsertAsync(entity, cancellationToken);
    }

    public async Task<bool> AddRatingAsync(
        Guid userId,
        ImportRatingTarget target,
        Guid contentId,
        int score,
        CancellationToken cancellationToken = default)
    {
        var existing = dbContext.Ratings.Where(rating => rating.UserId == userId);
        existing = target switch
        {
            ImportRatingTarget.Movie => existing.Where(rating => rating.MovieId == contentId),
            ImportRatingTarget.TvShow => existing.Where(rating => rating.TvShowId == contentId),
            _ => existing.Where(rating => rating.EpisodeId == contentId),
        };

        if (await existing.AnyAsync(cancellationToken))
        {
            return false;
        }

        var utcNow = DateTime.UtcNow;
        var entity = target switch
        {
            ImportRatingTarget.Movie => Rating.CreateForMovie(userId, contentId, score, utcNow),
            ImportRatingTarget.TvShow => Rating.CreateForTvShow(userId, contentId, score, utcNow),
            _ => Rating.CreateForEpisode(userId, contentId, score, utcNow),
        };
        return await TryInsertAsync(entity, cancellationToken);
    }

    public async Task<bool> AddToNamedWatchlistAsync(
        Guid userId,
        string watchlistName,
        Guid? movieId,
        Guid? tvShowId,
        CancellationToken cancellationToken = default)
    {
        if (movieId is { } watchedCandidate
            && await dbContext.WatchedMovies.AnyAsync(
                watched => watched.UserId == userId && watched.MovieId == watchedCandidate, cancellationToken))
        {
            return false;
        }

        var normalizedName = WatchlistNameNormalizer.Normalize(watchlistName);
        var utcNow = DateTime.UtcNow;
        var watchlist = await dbContext.Watchlists.FirstOrDefaultAsync(
            item => item.UserId == userId && item.NormalizedName == normalizedName, cancellationToken);

        if (watchlist is null)
        {
            watchlist = Watchlist.Create(userId, watchlistName, utcNow);
            if (!await TryInsertAsync(watchlist, cancellationToken))
            {
                watchlist = await dbContext.Watchlists.FirstAsync(
                    item => item.UserId == userId && item.NormalizedName == normalizedName, cancellationToken);
            }
        }

        var watchlistId = watchlist.Id;
        if (await dbContext.WatchlistItems.AnyAsync(
                item => item.WatchlistId == watchlistId
                    && (movieId != null ? item.MovieId == movieId : item.TvShowId == tvShowId),
                cancellationToken))
        {
            return false;
        }

        var entry = movieId is { } id
            ? WatchlistItem.CreateForMovie(watchlistId, id, utcNow)
            : WatchlistItem.CreateForTvShow(watchlistId, tvShowId!.Value, utcNow);
        watchlist.Touch(utcNow);
        return await TryInsertAsync(entry, cancellationToken);
    }

    // Noon UTC keeps the same calendar day for offsets up to 12 hours.
    private static (DateTime WatchedAt, WatchDatePrecision Precision) ResolveWatchDate(
        DateOnly? watchedOn,
        DateTime utcNow)
    {
        if (watchedOn is not { } date)
        {
            return (utcNow, WatchDatePrecision.Unknown);
        }

        var noon = date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
        return (noon > utcNow ? utcNow : noon, WatchDatePrecision.Day);
    }

    private async Task<bool> TryInsertAsync<TEntity>(TEntity entity, CancellationToken cancellationToken)
        where TEntity : class
    {
        var entry = dbContext.Set<TEntity>().Add(entity);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception)
        {
            // A failed insert must not poison the rows that follow it in the same request.
            entry.State = EntityState.Detached;
            if (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
            {
                return false;
            }

            throw;
        }
    }
}
