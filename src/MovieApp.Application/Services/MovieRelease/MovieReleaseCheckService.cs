using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.Keywords;
using MovieApp.Application.Services.RegionalRelease;
using MovieApp.Application.Validation;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Domain.Notifications;

namespace MovieApp.Application.Services.MovieRelease;

public sealed class MovieReleaseCheckService(
    ICatalogFollowRepository catalogFollowRepository,
    IMovieRepository movieRepository,
    IMovieRegionalReleaseRepository movieRegionalReleaseRepository,
    IMovieDataProvider movieDataProvider,
    IMovieReleaseDatesProvider movieReleaseDatesProvider,
    ICatalogProviderUpsertService catalogProviderUpsertService,
    ICatalogReleaseEventRepository catalogReleaseEventRepository,
    IRegionalEffectiveReleaseResolver regionalEffectiveReleaseResolver,
    IOptions<ReleaseRegionOptions> releaseRegionOptions) : IMovieReleaseCheckService
{
    private static readonly TimeSpan ReleaseDateRefreshThreshold = TimeSpan.FromHours(24);

    /// <summary>How long a follow waits for a digital release after the theatrical one.</summary>
    internal const int DigitalWaitDays = 180;

    private const int EarlierShiftThresholdDays = 7;

    public async Task<MovieReleaseCheckResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var defaultRegion = WatchProviderRegionValidator.Normalize(releaseRegionOptions.Value.DefaultRegion);
        var followed = await catalogFollowRepository.GetFollowedMovieRegionsAsync(defaultRegion, cancellationToken);

        var moviesChecked = 0;
        var releaseEventsCreated = 0;
        var skippedProviderFailures = 0;
        var skippedNotReleased = 0;

        foreach (var group in followed.GroupBy(follow => follow.MovieId))
        {
            var movie = await movieRepository.GetByIdAsync(group.Key, cancellationToken);
            if (movie is null)
            {
                continue;
            }

            moviesChecked++;

            // One TMDB answer covers every country, so the movie and its dates are fetched once at most.
            var movieRefreshed = false;
            IReadOnlyList<Application.Models.RegionalRelease.RegionalMovieReleaseEntry>? releaseDateEntries = null;

            foreach (var region in group.Select(follow => follow.Region))
            {
                var regionalRelease = await movieRegionalReleaseRepository.GetByMovieIdAndRegionAsync(
                    movie.Id,
                    region,
                    cancellationToken);

                // "Released" and "digital" end the story of a movie. "In theaters" keeps waiting for digital.
                var releaseAlreadyEmitted =
                    await EventExistsAsync(CatalogReleaseEventDedupeKey.ForMovieReleased(movie.Id, region), cancellationToken)
                    || await EventExistsAsync(CatalogReleaseEventDedupeKey.ForMovieDigital(movie.Id, region), cancellationToken);
                var awaitingDigital = !releaseAlreadyEmitted
                    && await EventExistsAsync(
                        CatalogReleaseEventDedupeKey.ForMovieInTheaters(movie.Id, region),
                        cancellationToken);

                if (awaitingDigital
                    && (regionalRelease?.TheatricalReleaseDate ?? regionalRelease?.EffectiveReleaseDate) is { } openedOn
                    && openedOn <= today.AddDays(-DigitalWaitDays))
                {
                    await catalogFollowRepository.RemoveMovieFollowsAsync(
                        movie.Id,
                        region,
                        defaultRegion,
                        cancellationToken);
                    continue;
                }

                var readableEffectiveDate = awaitingDigital
                    ? regionalRelease?.DigitalReleaseDate
                    : GetEffectiveReleaseDate(regionalRelease, movie.ReleaseDate);
                var requiresVerification = readableEffectiveDate is not null
                                           && readableEffectiveDate.Value <= today
                                           && !releaseAlreadyEmitted;

                var needsMovieRefresh = !releaseAlreadyEmitted
                                        && !awaitingDigital
                                        && (requiresVerification || ShouldRefreshReleaseDate(movie));
                // While waiting for digital the theatrical date is already past, so refresh once a day only.
                var needsRegionalRefresh = !releaseAlreadyEmitted
                                           && (awaitingDigital
                                               ? requiresVerification || IsStale(regionalRelease)
                                               : ShouldRefreshRegionalRelease(regionalRelease, readableEffectiveDate));

                if (needsMovieRefresh && !movieRefreshed)
                {
                    var refreshedMovie = await RefreshMovieFromProviderAsync(movie, cancellationToken);
                    if (refreshedMovie is null)
                    {
                        if (requiresVerification)
                        {
                            skippedProviderFailures++;
                            continue;
                        }

                        skippedProviderFailures++;
                    }
                    else
                    {
                        movie = refreshedMovie;
                        movieRefreshed = true;
                    }
                }

                if (needsRegionalRefresh)
                {
                    releaseDateEntries ??= await LoadReleaseDatesAsync(movie, cancellationToken);
                    var refreshedRegionalRelease = await RefreshRegionalReleaseFromProviderAsync(
                        movie,
                        region,
                        regionalRelease,
                        awaitingDigital,
                        today,
                        releaseDateEntries,
                        cancellationToken);

                    if (refreshedRegionalRelease is null)
                    {
                        if (requiresVerification)
                        {
                            skippedProviderFailures++;
                            continue;
                        }
                    }
                    else
                    {
                        regionalRelease = refreshedRegionalRelease;
                    }
                }

                if (releaseAlreadyEmitted)
                {
                    continue;
                }

                var dueEvents = BuildDueReleaseEvents(movie, region, regionalRelease, awaitingDigital, today);
                if (dueEvents.Count == 0)
                {
                    skippedNotReleased++;
                    continue;
                }

                var insertResult = await catalogReleaseEventRepository.TryAddEventsAsync(
                    dueEvents,
                    cancellationToken);

                releaseEventsCreated += insertResult.EventsCreated;
            }
        }

        return new MovieReleaseCheckResult(
            moviesChecked,
            releaseEventsCreated,
            skippedProviderFailures,
            skippedNotReleased);
    }

    private static List<CatalogReleaseEvent> BuildDueReleaseEvents(
        Movie movie,
        string region,
        MovieRegionalRelease? regionalRelease,
        bool awaitingDigital,
        DateOnly today)
    {
        var detectedAtUtc = DateTime.UtcNow;
        var theatrical = regionalRelease?.TheatricalReleaseDate;
        var digital = regionalRelease?.DigitalReleaseDate;
        var events = new List<CatalogReleaseEvent>();

        // Without a regional split there is only one date, so it stays a plain "released".
        if (theatrical is null && digital is null)
        {
            var effective = GetEffectiveReleaseDate(regionalRelease, movie.ReleaseDate);
            if (!awaitingDigital && effective <= today)
            {
                events.Add(CatalogReleaseEventFactory.CreateMovieReleasedEvent(
                    movie.Id,
                    effective.Value,
                    CatalogReleaseEventSource.BoundaryDetection,
                    detectedAtUtc,
                    region));
            }

            return events;
        }

        if (!awaitingDigital && theatrical <= today)
        {
            events.Add(CatalogReleaseEventFactory.CreateMovieInTheatersEvent(
                movie.Id,
                theatrical.Value,
                detectedAtUtc,
                region));
        }

        if (digital <= today)
        {
            events.Add(CatalogReleaseEventFactory.CreateMovieDigitalEvent(movie.Id, digital.Value, detectedAtUtc, region));
        }

        return events;
    }

    /// <summary>Only a date that was still ahead and moved: any postponement, or a pull forward over a week.</summary>
    private static DateOnly? FindMovedDate(
        MovieRegionalRelease? previous,
        MovieRegionalRelease current,
        bool awaitingDigital,
        DateOnly today)
    {
        // A global fallback giving way to a regional date is new information, not a moved date.
        if (previous is null || previous.IsFallbackGlobal || current.IsFallbackGlobal)
        {
            return null;
        }

        var before = awaitingDigital ? previous.DigitalReleaseDate : previous.EffectiveReleaseDate;
        var after = awaitingDigital ? current.DigitalReleaseDate : current.EffectiveReleaseDate;
        if (before is null || after is null || before.Value <= today || after.Value <= today)
        {
            return null;
        }

        var shift = after.Value.DayNumber - before.Value.DayNumber;
        return shift > 0 || shift < -EarlierShiftThresholdDays ? after : null;
    }

    private Task<bool> EventExistsAsync(string dedupeKey, CancellationToken cancellationToken) =>
        catalogReleaseEventRepository.ExistsByDedupeKeyAsync(dedupeKey, cancellationToken);

    private static bool IsStale(MovieRegionalRelease? regionalRelease) =>
        regionalRelease is null || DateTime.UtcNow - regionalRelease.SyncedAtUtc >= ReleaseDateRefreshThreshold;

    private async Task<Movie?> RefreshMovieFromProviderAsync(
        Movie movie,
        CancellationToken cancellationToken)
    {
        if (!movie.TmdbId.HasValue)
        {
            return null;
        }

        var providerDetails = await movieDataProvider.GetMovieAsync(
            movie.TmdbId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            cancellationToken: cancellationToken);

        if (providerDetails is null)
        {
            return null;
        }

        return await catalogProviderUpsertService.UpsertMovieFromProviderAsync(
            providerDetails,
            cancellationToken: cancellationToken);
    }

    /// <summary>Null when TMDB could not be asked, so nothing is concluded from silence.</summary>
    private async Task<IReadOnlyList<Application.Models.RegionalRelease.RegionalMovieReleaseEntry>?> LoadReleaseDatesAsync(
        Movie movie,
        CancellationToken cancellationToken)
    {
        if (!movie.TmdbId.HasValue)
        {
            return null;
        }

        try
        {
            return await movieReleaseDatesProvider.GetMovieReleaseDatesAsync(movie.TmdbId.Value, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private async Task<MovieRegionalRelease?> RefreshRegionalReleaseFromProviderAsync(
        Movie movie,
        string region,
        MovieRegionalRelease? previous,
        bool awaitingDigital,
        DateOnly today,
        IReadOnlyList<Application.Models.RegionalRelease.RegionalMovieReleaseEntry>? releaseDateEntries,
        CancellationToken cancellationToken)
    {
        if (releaseDateEntries is null)
        {
            return null;
        }

        var effectiveRelease = regionalEffectiveReleaseResolver.Resolve(
            region,
            releaseDateEntries,
            movie.ReleaseDate);

        var regionalRelease = new MovieRegionalRelease
        {
            MovieId = movie.Id,
            Region = region,
            EffectiveReleaseDate = effectiveRelease.EffectiveReleaseDate,
            EffectiveReleaseType = effectiveRelease.EffectiveReleaseType,
            Certification = effectiveRelease.Certification,
            IsFallbackGlobal = effectiveRelease.IsFallbackGlobal,
            TheatricalReleaseDate = effectiveRelease.TheatricalReleaseDate,
            DigitalReleaseDate = effectiveRelease.DigitalReleaseDate,
            SyncedAtUtc = DateTime.UtcNow
        };

        // Event before upsert: if the process dies in between, the next run sees the old date again
        // and the dedupe key drops the repeat. The other order would lose the alert.
        if (FindMovedDate(previous, regionalRelease, awaitingDigital, today) is { } movedTo)
        {
            await catalogReleaseEventRepository.TryAddEventsAsync(
                [CatalogReleaseEventFactory.CreateMovieDateChangedEvent(movie.Id, movedTo, DateTime.UtcNow, region)],
                cancellationToken);
        }

        return await movieRegionalReleaseRepository.UpsertAsync(regionalRelease, cancellationToken);
    }

    private static DateOnly? GetEffectiveReleaseDate(
        MovieRegionalRelease? regionalRelease,
        DateOnly? globalReleaseDate)
    {
        if (regionalRelease is not null)
        {
            return regionalRelease.EffectiveReleaseDate;
        }

        return globalReleaseDate;
    }

    private static bool ShouldRefreshRegionalRelease(
        MovieRegionalRelease? regionalRelease,
        DateOnly? readableEffectiveDate)
    {
        if (regionalRelease is null)
        {
            return true;
        }

        if (readableEffectiveDate is not null
            && readableEffectiveDate.Value <= DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return true;
        }

        if (DateTime.UtcNow - regionalRelease.SyncedAtUtc < ReleaseDateRefreshThreshold)
        {
            return false;
        }

        return readableEffectiveDate is null
               || readableEffectiveDate.Value > DateOnly.FromDateTime(DateTime.UtcNow)
               || regionalRelease.IsFallbackGlobal;
    }

    private static bool ShouldRefreshReleaseDate(Movie movie)
    {
        if (movie.ReleaseDate is null)
        {
            return true;
        }

        return DateTime.UtcNow - movie.UpdatedAt >= ReleaseDateRefreshThreshold;
    }
}
