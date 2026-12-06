using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.WatchProviders;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.TvShows;

namespace MovieApp.Application.Services.CatalogShare;

public sealed partial class CatalogPublicSharePageService(
    IGetMovieByIdService getMovieByIdService,
    IGetTvShowByIdService getTvShowByIdService,
    IGetMovieWatchProvidersService getMovieWatchProvidersService,
    IGetTvShowWatchProvidersService getTvShowWatchProvidersService,
    IOptions<CatalogShareOptions> catalogShareOptions,
    ILogger<CatalogPublicSharePageService> logger) : ICatalogPublicSharePageService
{
    /// <summary>The public page lists Turkish availability only. Other regions are not shown.</summary>
    private const string WatchRegion = "TR";

    public async Task<CatalogPublicSharePageModel?> TryGetMoviePageAsync(
        Guid movieId,
        string? contentLocale,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var movie = string.IsNullOrWhiteSpace(contentLocale)
                ? await getMovieByIdService.GetByIdAsync(movieId, cancellationToken)
                : await getMovieByIdService.GetByIdAsync(movieId, contentLocale, cancellationToken);

            // The slug comes from the default-locale title so the canonical URL is the same in every language.
            var slugTitle = string.IsNullOrWhiteSpace(contentLocale)
                ? movie.Title
                : (await getMovieByIdService.GetByIdAsync(movieId, cancellationToken)).Title;

            var options = catalogShareOptions.Value;
            var year = movie.ReleaseDate?.Year;
            var segment = CatalogPathSegment.Build(slugTitle, year, movieId);
            var pageUrl = CatalogShareWebUrls.BuildCanonicalUrl(options, "movie", movieId, slugTitle, year);
            var openInAppUrl = CatalogShareWebUrls.BuildAppOpenUrl(options, "movie", movieId);
            var providers = await LoadProvidersAsync(
                () => getMovieWatchProvidersService.GetWatchProvidersAsync(movieId, WatchRegion, cancellationToken),
                movieId);
            return new CatalogPublicSharePageModel(
                CatalogShareContentKind.Movie,
                movieId,
                movie.Title,
                movie.Overview,
                year,
                movie.Genres,
                movie.PosterPath,
                movie.VoteAverage,
                pageUrl,
                openInAppUrl,
                segment,
                movie.VoteCount,
                movie.ReleaseDate,
                movie.RuntimeMinutes,
                movie.OriginalTitle,
                providers);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    public async Task<CatalogPublicSharePageModel?> TryGetTvShowPageAsync(
        Guid tvShowId,
        string? contentLocale,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var show = string.IsNullOrWhiteSpace(contentLocale)
                ? await getTvShowByIdService.GetByIdAsync(tvShowId, cancellationToken)
                : await getTvShowByIdService.GetByIdAsync(tvShowId, contentLocale, cancellationToken);

            var slugTitle = string.IsNullOrWhiteSpace(contentLocale)
                ? show.Title
                : (await getTvShowByIdService.GetByIdAsync(tvShowId, cancellationToken)).Title;

            var options = catalogShareOptions.Value;
            var year = show.FirstAirDate?.Year;
            var segment = CatalogPathSegment.Build(slugTitle, year, tvShowId);
            var pageUrl = CatalogShareWebUrls.BuildCanonicalUrl(options, "tv", tvShowId, slugTitle, year);
            var openInAppUrl = CatalogShareWebUrls.BuildAppOpenUrl(options, "tv", tvShowId);
            var providers = await LoadProvidersAsync(
                () => getTvShowWatchProvidersService.GetWatchProvidersAsync(tvShowId, WatchRegion, cancellationToken),
                tvShowId);
            return new CatalogPublicSharePageModel(
                CatalogShareContentKind.TvShow,
                tvShowId,
                show.Title,
                show.Overview,
                year,
                show.Genres,
                show.PosterPath,
                show.VoteAverage,
                pageUrl,
                openInAppUrl,
                segment,
                show.VoteCount,
                show.FirstAirDate,
                RuntimeMinutes: null,
                show.OriginalTitle,
                providers);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    /// <summary>A provider outage must not break the page: no data means the section is simply not shown.</summary>
    private async Task<IReadOnlyList<CatalogShareWatchProvider>> LoadProvidersAsync(
        Func<Task<WatchProvidersResult>> load,
        Guid contentId)
    {
        try
        {
            var result = await load();
            return result.Providers
                .Where(provider => !string.IsNullOrWhiteSpace(provider.Name) && provider.AvailabilityTypes.Count > 0)
                .OrderBy(provider => provider.DisplayPriority)
                .Select(provider => new CatalogShareWatchProvider(provider.Name, provider.AvailabilityTypes))
                .ToList();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogProvidersUnavailable(logger, exception, contentId);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Watch providers unavailable for public page {ContentId}.")]
    private static partial void LogProvidersUnavailable(ILogger logger, Exception exception, Guid contentId);
}
