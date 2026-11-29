namespace MovieApp.Application.Abstractions.Persistence;

/// <summary>
/// Insert-if-missing writes for library imports. Nothing the user already has is ever changed,
/// and no social activity is recorded, so an import cannot flood followers' feeds.
/// </summary>
public interface ILibraryImportRepository
{
    /// <summary>
    /// Drops changes a failed row left unsaved. Without this, every later save in the same
    /// request would try to write them again and fail.
    /// </summary>
    void DiscardPendingChanges();

    Task<Guid?> FindEpisodeIdAsync(
        Guid tvShowId,
        int seasonNumber,
        int episodeNumber,
        CancellationToken cancellationToken = default);

    Task<bool> AddWatchedMovieAsync(
        Guid userId,
        Guid movieId,
        DateOnly? watchedOn,
        CancellationToken cancellationToken = default);

    Task<bool> AddWatchedEpisodeAsync(
        Guid userId,
        Guid episodeId,
        DateOnly? watchedOn,
        CancellationToken cancellationToken = default);

    Task<bool> AddRatingAsync(
        Guid userId,
        ImportRatingTarget target,
        Guid contentId,
        int score,
        CancellationToken cancellationToken = default);

    /// <summary>Adds to the named list, creating it on first use. Watched movies are not added.</summary>
    Task<bool> AddToNamedWatchlistAsync(
        Guid userId,
        string watchlistName,
        Guid? movieId,
        Guid? tvShowId,
        CancellationToken cancellationToken = default);
}

public enum ImportRatingTarget
{
    Movie,
    TvShow,
    Episode,
}
