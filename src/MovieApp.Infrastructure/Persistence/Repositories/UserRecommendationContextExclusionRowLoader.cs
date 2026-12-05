using Microsoft.EntityFrameworkCore;

namespace MovieApp.Infrastructure.Persistence.Repositories;

/// <summary>
/// Loads only the ids needed for candidate exclusions (no titles, search history, or taste data).
/// Used for users below the enrichment threshold.
/// </summary>
internal static class UserRecommendationContextExclusionRowLoader
{
    internal sealed record ExclusionRows(
        IReadOnlyList<UserRecommendationContextModels.RatingRow> RatingRows,
        IReadOnlyList<UserRecommendationContextModels.TimestampedContentRow> FavoriteRows,
        IReadOnlyList<UserRecommendationContextModels.WatchedMovieRow> WatchedMovieRows,
        IReadOnlyList<UserRecommendationContextModels.TimestampedContentRow> WatchlistRows,
        IReadOnlyList<UserRecommendationContextModels.WatchedEpisodeRow> WatchedEpisodeRows,
        IReadOnlyList<UserRecommendationContextModels.CatalogFollowRow> CatalogFollowRows);

    internal static async Task<ExclusionRows> LoadAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        RecommendationQueryMetrics metrics,
        CancellationToken cancellationToken)
    {
        metrics.RecordRoundTrip();
        var ratingRows = await dbContext.Ratings
            .AsNoTracking()
            .Where(rating => rating.UserId == userId)
            .Select(rating => new UserRecommendationContextModels.RatingRow(
                rating.MovieId,
                rating.TvShowId,
                rating.Score,
                rating.UpdatedAt,
                null,
                null))
            .ToListAsync(cancellationToken);

        metrics.RecordRoundTrip();
        var favoriteRows = await dbContext.Favorites
            .AsNoTracking()
            .Where(favorite => favorite.UserId == userId)
            .Select(favorite => new UserRecommendationContextModels.TimestampedContentRow(
                favorite.MovieId,
                favorite.TvShowId,
                favorite.CreatedAt,
                null,
                null))
            .ToListAsync(cancellationToken);

        metrics.RecordRoundTrip();
        var watchedMovieRows = await dbContext.WatchedMovies
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new UserRecommendationContextModels.WatchedMovieRow(
                item.MovieId,
                string.Empty,
                item.WatchedAt))
            .ToListAsync(cancellationToken);

        metrics.RecordRoundTrip();
        var watchlistRows = await dbContext.WatchlistItems
            .AsNoTracking()
            .Where(item => item.Watchlist.UserId == userId)
            .Select(item => new UserRecommendationContextModels.TimestampedContentRow(
                item.MovieId,
                item.TvShowId,
                item.CreatedAt,
                null,
                null))
            .ToListAsync(cancellationToken);

        var watchedEpisodeRows = await UserRecommendationContextInteractionLoader.LoadWatchedTvShowAggregatesAsync(
            dbContext,
            userId,
            metrics,
            cancellationToken);

        metrics.RecordRoundTrip();
        var catalogFollowRows = await dbContext.CatalogFollows
            .AsNoTracking()
            .Where(follow => follow.UserId == userId)
            .Select(follow => new UserRecommendationContextModels.CatalogFollowRow(
                follow.ContentType,
                follow.ContentId,
                follow.CreatedAt))
            .ToListAsync(cancellationToken);

        return new ExclusionRows(
            ratingRows,
            favoriteRows,
            watchedMovieRows,
            watchlistRows,
            watchedEpisodeRows,
            catalogFollowRows);
    }
}
