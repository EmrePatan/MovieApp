using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Abstractions.Persistence;

public interface ICatalogFollowRepository
{
    Task<CatalogFollow?> GetForUserAndContentAsync(
        Guid userId,
        CatalogContentType contentType,
        Guid contentId,
        CancellationToken cancellationToken = default);

    Task<CatalogFollow?> GetForUserAndContentForUpdateAsync(
        Guid userId,
        CatalogContentType contentType,
        Guid contentId,
        CancellationToken cancellationToken = default);

    Task<bool> TryAddAsync(CatalogFollow follow, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(
        Guid userId,
        CatalogContentType contentType,
        Guid contentId,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<CatalogFollow> Follows, int TotalCount)> GetUserFollowsAsync(
        Guid userId,
        int page,
        int pageSize,
        CatalogContentType? contentType = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogFollow>> GetEstablishedTvFollowsByTvShowIdsAsync(
        IReadOnlyCollection<Guid> tvShowIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogFollow>> GetMovieFollowsForReleaseCheckAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Each followed movie once for every region its followers are in.</summary>
    Task<IReadOnlyList<(Guid MovieId, string Region)>> GetFollowedMovieRegionsAsync(
        string defaultRegion,
        CancellationToken cancellationToken = default);

    /// <summary>Removes the follows of the users in one region; others keep waiting for their own date.</summary>
    Task RemoveMovieFollowsAsync(
        Guid movieId,
        string region,
        string defaultRegion,
        CancellationToken cancellationToken = default);
}
