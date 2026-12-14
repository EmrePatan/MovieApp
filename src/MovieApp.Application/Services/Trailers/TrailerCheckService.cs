using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Models.Videos;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Notifications;

namespace MovieApp.Application.Services.Trailers;

public sealed record TrailerCheckResult(int TitlesChecked, int EventsCreated, int ProviderFailures);

public interface ITrailerCheckService
{
    Task<TrailerCheckResult> RunAsync(CancellationToken cancellationToken = default);
}

public sealed partial class TrailerCheckService(
    ITrailerCandidateRepository candidateRepository,
    IVideoProvider videoProvider,
    ICatalogReleaseEventRepository catalogReleaseEventRepository,
    ILogger<TrailerCheckService> logger) : ITrailerCheckService
{
    /// <summary>
    /// Only freshly published trailers are news. This also means a title needs no baseline scan: what
    /// existed before the first run is already too old.
    /// </summary>
    internal static readonly TimeSpan FreshWindow = TimeSpan.FromDays(7);

    public async Task<TrailerCheckResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var candidates = await candidateRepository.GetFollowedTitlesAsync(cancellationToken);
        var utcNow = DateTime.UtcNow;
        var created = 0;
        var failures = 0;

        foreach (var candidate in candidates)
        {
            var isMovie = candidate.ContentType == CatalogContentType.Movie;

            // A movie is announced once, so there is nothing left to ask the provider about.
            if (isMovie && await catalogReleaseEventRepository.ExistsByDedupeKeyAsync(
                    CatalogReleaseEventDedupeKey.ForMovieTrailer(candidate.ContentId),
                    cancellationToken))
            {
                continue;
            }

            IReadOnlyList<ProviderVideoResult> videos;
            try
            {
                videos = isMovie
                    ? await videoProvider.GetMovieVideosAsync(candidate.TmdbId, cancellationToken)
                    : await videoProvider.GetTvShowVideosAsync(candidate.TmdbId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogProviderFailed(logger, candidate.TmdbId, exception);
                failures++;
                continue;
            }

            var publishedAt = FindFreshTrailer(videos, utcNow);
            if (publishedAt is null)
            {
                continue;
            }

            var releaseEvent = isMovie
                ? CatalogReleaseEventFactory.CreateMovieTrailerEvent(candidate.ContentId, publishedAt.Value, utcNow)
                : CatalogReleaseEventFactory.CreateTvTrailerEvent(candidate.ContentId, publishedAt.Value, utcNow);

            var insertResult = await catalogReleaseEventRepository.TryAddEventsAsync(
                [releaseEvent],
                cancellationToken);
            created += insertResult.EventsCreated;
        }

        return new TrailerCheckResult(candidates.Count, created, failures);
    }

    /// <summary>Publish time of the newest official trailer inside the window. Teasers and clips do not count.</summary>
    internal static DateTime? FindFreshTrailer(IReadOnlyList<ProviderVideoResult> videos, DateTime utcNow) =>
        videos
            .Where(video => video.Official
                && string.Equals(video.Type, "Trailer", StringComparison.OrdinalIgnoreCase)
                && string.Equals(video.Site, "YouTube", StringComparison.OrdinalIgnoreCase)
                && video.PublishedAt is { } published
                && published.UtcDateTime <= utcNow
                && utcNow - published.UtcDateTime <= FreshWindow)
            .Select(video => (DateTime?)video.PublishedAt!.Value.UtcDateTime)
            .Max();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trailer lookup failed for TMDB id {TmdbId}.")]
    private static partial void LogProviderFailed(ILogger logger, int tmdbId, Exception exception);
}
