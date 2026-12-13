using System.Globalization;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Caching;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Mapping;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.Providers;
using MovieApp.Application.Services.Catalog;
using MovieApp.Application.Services.Keywords;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.MovieFollows;
using MovieApp.Application.Validation;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.Movies;

public sealed class GetMovieByIdService(
    IMovieRepository movieRepository,
    IMovieRegionalReleaseRepository movieRegionalReleaseRepository,
    IOptions<ReleaseRegionOptions> releaseRegionOptions,
    ICatalogKeywordReadPathScheduler catalogKeywordReadPathScheduler,
    IMovieDataProvider movieDataProvider,
    ICatalogProviderUpsertService catalogProviderUpsertService,
    ICacheService cacheService,
    IContentLocalizedPosterRepository contentLocalizedPosterRepository,
    IDetailKeywordOverlayService detailKeywordOverlayService,
    IDetailLocalizationOverlayService? detailLocalizationOverlayService = null) : IGetMovieByIdService
{
    private static readonly TimeSpan DetailsCacheTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CollectionProbeTtl = TimeSpan.FromHours(24);

    public Task<MovieDetailsResult> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        GetByIdCoreAsync(id, prefetchedMovie: null, contentLocale: null, cancellationToken);

    public Task<MovieDetailsResult> GetByIdAsync(
        Guid id,
        Movie? prefetchedMovie,
        CancellationToken cancellationToken = default) =>
        GetByIdCoreAsync(id, prefetchedMovie, contentLocale: null, cancellationToken);

    public Task<MovieDetailsResult> GetByIdAsync(
        Guid id,
        string contentLocale,
        CancellationToken cancellationToken = default) =>
        GetByIdCoreAsync(id, prefetchedMovie: null, contentLocale, cancellationToken);

    public Task<MovieDetailsResult> GetByIdAsync(
        Guid id,
        Movie? prefetchedMovie,
        string contentLocale,
        CancellationToken cancellationToken = default) =>
        GetByIdCoreAsync(id, prefetchedMovie, contentLocale, cancellationToken);

    private async Task<MovieDetailsResult> GetByIdCoreAsync(
        Guid id,
        Movie? prefetchedMovie,
        string? contentLocale,
        CancellationToken cancellationToken)
    {
        var cacheKey = MovieDetailsCacheKeys.Create(id);
        var cachedEntry = await cacheService.GetAsync<MovieDetailsCacheEntry>(cacheKey, cancellationToken);
        if (cachedEntry is not null)
        {
            return await FinalizeMovieDetailsAsync(
                id,
                cachedEntry.Result,
                contentLocale,
                cancellationToken);
        }

        var movie = prefetchedMovie ?? await movieRepository.GetByIdAsync(id, cancellationToken);
        if (movie is null || movie.Id != id)
        {
            throw new NotFoundException($"Movie with id '{id}' was not found.");
        }

        var overlayTask = StartMovieOverlay(movie.TmdbId, contentLocale, cancellationToken);
        var result = await BuildDetailsAsync(movie, cancellationToken);

        await cacheService.SetAsync(
            cacheKey,
            new MovieDetailsCacheEntry { Result = result },
            DetailsCacheTtl,
            cancellationToken);

        if (overlayTask is null)
        {
            return await FinalizeMovieDetailsAsync(id, result, contentLocale, cancellationToken);
        }

        result = await ApplyRegionAsync(id, result, cancellationToken);
        var localized = detailLocalizationOverlayService!.ApplyLoadedMovieOverlay(
            result,
            await overlayTask,
            contentLocale);
        localized = await ApplyLocalizedPosterOverlayAsync(id, localized, contentLocale, cancellationToken);
        return await detailKeywordOverlayService.ApplyMovieKeywordsAsync(
            id,
            localized,
            contentLocale,
            cancellationToken);
    }

    private async Task<MovieDetailsResult> FinalizeMovieDetailsAsync(
        Guid movieId,
        MovieDetailsResult result,
        string? contentLocale,
        CancellationToken cancellationToken)
    {
        result = await ApplyRegionAsync(movieId, result, cancellationToken);
        result = await ApplyOverlayAsync(movieId, result, contentLocale, cancellationToken);
        return await detailKeywordOverlayService.ApplyMovieKeywordsAsync(
            movieId,
            result,
            contentLocale,
            cancellationToken);
    }

    private Task<Models.Localization.MovieDetailLocalizationData?>? StartMovieOverlay(
        int? tmdbId,
        string? contentLocale,
        CancellationToken cancellationToken)
    {
        if (detailLocalizationOverlayService is null || contentLocale is null)
        {
            return null;
        }

        return detailLocalizationOverlayService.LoadMovieOverlayAsync(tmdbId, contentLocale, cancellationToken);
    }

    private async Task<MovieDetailsResult> ApplyOverlayAsync(
        Guid movieId,
        MovieDetailsResult result,
        string? contentLocale,
        CancellationToken cancellationToken)
    {
        if (detailLocalizationOverlayService is not null && contentLocale is not null)
        {
            result = await detailLocalizationOverlayService.ApplyMovieOverlayAsync(
                result,
                contentLocale,
                cancellationToken);
        }

        return await ApplyLocalizedPosterOverlayAsync(movieId, result, contentLocale, cancellationToken);
    }

    private async Task<MovieDetailsResult> ApplyLocalizedPosterOverlayAsync(
        Guid movieId,
        MovieDetailsResult result,
        string? contentLocale,
        CancellationToken cancellationToken)
    {
        if (contentLocale is null ||
            !ContentLocaleResolver.RequiresLocalization(contentLocale))
        {
            return result;
        }

        var key = new ContentLocalizedPosterKey(CatalogContentType.Movie, movieId);
        var localizedPosters = await LocalizedPosterDisplayOverlay.LoadPosterPathsAsync(
            contentLocalizedPosterRepository,
            [key],
            contentLocale,
            cancellationToken);

        var posterPath = LocalizedPosterDisplayOverlay.ChooseDisplayPosterUrl(
            result.PosterPath,
            key,
            localizedPosters,
            contentLocale,
            new ContentProductionContext(result.OriginalLanguage, result.PrimaryOriginCountryCode));

        return result with { PosterPath = posterPath };
    }

    private async Task<MovieDetailsResult> BuildDetailsAsync(
        Movie movie,
        CancellationToken cancellationToken)
    {
        movie = await TryEnrichMissingDetailsAsync(movie, cancellationToken);

        if (movie.KeywordsSyncedAtUtc is null)
        {
            catalogKeywordReadPathScheduler.ScheduleMovie(movie.Id);
        }

        return MovieMapper.ToDetailsResult(movie);
    }

    private async Task<MovieDetailsResult> ApplyRegionAsync(
        Guid movieId,
        MovieDetailsResult details,
        CancellationToken cancellationToken)
    {
        var region = RequestRegion.Resolve(null, releaseRegionOptions.Value.DefaultRegion);
        var regionalRelease = await movieRegionalReleaseRepository.GetByMovieIdAndRegionAsync(
            movieId,
            region,
            cancellationToken);
        var effectiveReleaseDate = MovieFollowReleaseDateResolver.Resolve(regionalRelease, details.ReleaseDate);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var isReleased = MovieConsumptionReleaseGuardrail.IsReleasedForConsumption(effectiveReleaseDate, today);
        var canFollowForRelease = MovieFollowActionEligibility.CanFollowForRelease(effectiveReleaseDate, today);
        var canSetReleaseAlert = MovieFollowActionEligibility.CanSetReleaseAlert(effectiveReleaseDate, today);

        return details with
        {
            IsReleased = isReleased,
            CanFollowForRelease = canFollowForRelease,
            CanSetReleaseAlert = canSetReleaseAlert
        };
    }

    /// <summary>
    /// Fills what an older or search-ingested row lacks: the collection and the detail extras.
    /// </summary>
    private async Task<Movie> TryEnrichMissingDetailsAsync(
        Movie movie,
        CancellationToken cancellationToken)
    {
        if (movie.TmdbId is not int tmdbId || tmdbId <= 0)
        {
            return movie;
        }

        var needsExtras = movie.DetailExtrasJson is null;
        var probeKey = MovieDetailsCacheKeys.CollectionProbe(movie.Id);
        var needsCollection = !movie.TmdbCollectionId.HasValue &&
            await cacheService.GetAsync<MovieCollectionProbeCacheEntry>(probeKey, cancellationToken) is null;
        if (!needsExtras && !needsCollection)
        {
            return movie;
        }

        MovieProviderDetails? providerDetails;
        try
        {
            providerDetails = await movieDataProvider.GetMovieAsync(
                tmdbId.ToString(CultureInfo.InvariantCulture),
                includeKeywords: false,
                cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The stored movie is enough to show the page; the next uncached read tries again.
            return movie;
        }

        if (providerDetails is null)
        {
            return movie;
        }

        if (needsCollection && providerDetails.TmdbCollectionId is null)
        {
            await cacheService.SetAsync(
                probeKey,
                new MovieCollectionProbeCacheEntry(),
                CollectionProbeTtl,
                cancellationToken);

            if (!needsExtras)
            {
                return movie;
            }
        }

        return await catalogProviderUpsertService.UpsertMovieFromProviderAsync(
            providerDetails,
            enrichKeywords: false,
            cancellationToken);
    }
}
