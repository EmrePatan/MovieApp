using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Domain.Notifications;

public static class CatalogReleaseEventFactory
{
    public static CatalogReleaseEvent CreateEpisodeEvent(
        Guid tvShowId,
        int seasonNumber,
        int episodeNumber,
        DateOnly airDate,
        CatalogReleaseEventSource source,
        DateTime detectedAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            TvShowId = tvShowId,
            EventType = CatalogReleaseEventType.NewEpisode,
            SeasonNumber = seasonNumber,
            EpisodeNumber = episodeNumber,
            ReleaseAtUtc = ReleaseDateTime.ToReleaseAtUtc(airDate),
            DetectedAtUtc = detectedAtUtc,
            Source = source,
            DedupeKey = CatalogReleaseEventDedupeKey.ForEpisode(tvShowId, seasonNumber, episodeNumber)
        };

    public static CatalogReleaseEvent CreateSeasonPremiereEvent(
        Guid tvShowId,
        int seasonNumber,
        DateOnly premiereDate,
        CatalogReleaseEventSource source,
        DateTime detectedAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            TvShowId = tvShowId,
            EventType = CatalogReleaseEventType.NewSeasonPremiere,
            SeasonNumber = seasonNumber,
            EpisodeNumber = null,
            ReleaseAtUtc = ReleaseDateTime.ToReleaseAtUtc(premiereDate),
            DetectedAtUtc = detectedAtUtc,
            Source = source,
            DedupeKey = CatalogReleaseEventDedupeKey.ForSeasonPremiere(tvShowId, seasonNumber)
        };

    public static CatalogReleaseEvent CreateMovieReleasedEvent(
        Guid movieId,
        DateOnly releaseDate,
        CatalogReleaseEventSource source,
        DateTime detectedAtUtc,
        string region) =>
        new()
        {
            Id = Guid.NewGuid(),
            MovieId = movieId,
            Region = region,
            EventType = CatalogReleaseEventType.MovieReleased,
            SeasonNumber = 0,
            EpisodeNumber = null,
            ReleaseAtUtc = ReleaseDateTime.ToReleaseAtUtc(releaseDate),
            DetectedAtUtc = detectedAtUtc,
            Source = source,
            DedupeKey = CatalogReleaseEventDedupeKey.ForMovieReleased(movieId, region)
        };

    public static CatalogReleaseEvent CreateMovieInTheatersEvent(
        Guid movieId,
        DateOnly releaseDate,
        DateTime detectedAtUtc,
        string region) =>
        MovieEvent(
            movieId,
            CatalogReleaseEventType.MovieInTheaters,
            ReleaseDateTime.ToReleaseAtUtc(releaseDate),
            detectedAtUtc,
            CatalogReleaseEventDedupeKey.ForMovieInTheaters(movieId, region),
            region);

    public static CatalogReleaseEvent CreateMovieDigitalEvent(
        Guid movieId,
        DateOnly releaseDate,
        DateTime detectedAtUtc,
        string region) =>
        MovieEvent(
            movieId,
            CatalogReleaseEventType.MovieDigital,
            ReleaseDateTime.ToReleaseAtUtc(releaseDate),
            detectedAtUtc,
            CatalogReleaseEventDedupeKey.ForMovieDigital(movieId, region),
            region);

    public static CatalogReleaseEvent CreateMovieDateChangedEvent(
        Guid movieId,
        DateOnly newDate,
        DateTime detectedAtUtc,
        string region) =>
        MovieEvent(
            movieId,
            CatalogReleaseEventType.MovieDateChanged,
            ReleaseDateTime.ToReleaseAtUtc(newDate),
            detectedAtUtc,
            CatalogReleaseEventDedupeKey.ForMovieDateChanged(movieId, region, newDate),
            region);

    public static CatalogReleaseEvent CreateSeasonDateAnnouncedEvent(
        Guid tvShowId,
        int seasonNumber,
        DateOnly premiereDate,
        CatalogReleaseEventSource source,
        DateTime detectedAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            TvShowId = tvShowId,
            EventType = CatalogReleaseEventType.SeasonDateAnnounced,
            SeasonNumber = seasonNumber,
            ReleaseAtUtc = ReleaseDateTime.ToReleaseAtUtc(premiereDate),
            DetectedAtUtc = detectedAtUtc,
            Source = source,
            DedupeKey = CatalogReleaseEventDedupeKey.ForSeasonDateAnnounced(tvShowId, seasonNumber)
        };

    public static CatalogReleaseEvent CreateMovieTrailerEvent(
        Guid movieId,
        DateTime publishedAtUtc,
        DateTime detectedAtUtc) =>
        MovieEvent(
            movieId,
            CatalogReleaseEventType.Trailer,
            publishedAtUtc,
            detectedAtUtc,
            CatalogReleaseEventDedupeKey.ForMovieTrailer(movieId));

    public static CatalogReleaseEvent CreateTvTrailerEvent(
        Guid tvShowId,
        DateTime publishedAtUtc,
        DateTime detectedAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            TvShowId = tvShowId,
            EventType = CatalogReleaseEventType.Trailer,
            ReleaseAtUtc = publishedAtUtc,
            DetectedAtUtc = detectedAtUtc,
            Source = CatalogReleaseEventSource.ProviderRefresh,
            DedupeKey = CatalogReleaseEventDedupeKey.ForTvTrailer(tvShowId, publishedAtUtc)
        };

    private static CatalogReleaseEvent MovieEvent(
        Guid movieId,
        CatalogReleaseEventType eventType,
        DateTime releaseAtUtc,
        DateTime detectedAtUtc,
        string dedupeKey,
        string? region = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            MovieId = movieId,
            Region = region,
            EventType = eventType,
            ReleaseAtUtc = releaseAtUtc,
            DetectedAtUtc = detectedAtUtc,
            Source = CatalogReleaseEventSource.ProviderRefresh,
            DedupeKey = dedupeKey
        };
}
