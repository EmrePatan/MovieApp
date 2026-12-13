using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Validation;

namespace MovieApp.Application.Services.ReleaseNotifications;

public sealed class MovieReleaseFollowCleanupService(
    ICatalogFollowRepository catalogFollowRepository,
    IOptions<ReleaseRegionOptions> releaseRegionOptions)
    : IMovieReleaseFollowCleanupService
{
    public async Task CleanupAsync(
        IReadOnlyCollection<(Guid MovieId, string Region)> releases,
        CancellationToken cancellationToken = default)
    {
        var defaultRegion = WatchProviderRegionValidator.Normalize(releaseRegionOptions.Value.DefaultRegion);
        foreach (var (movieId, region) in releases.Distinct())
        {
            await catalogFollowRepository.RemoveMovieFollowsAsync(movieId, region, defaultRegion, cancellationToken);
        }
    }
}
