using System.Globalization;

namespace MovieApp.Domain.Notifications;

public static class CatalogReleaseEventDedupeKey
{
    public static string ForEpisode(Guid tvShowId, int seasonNumber, int episodeNumber) =>
        $"tv:{tvShowId}:episode:{seasonNumber}:{episodeNumber}";

    public static string ForSeasonPremiere(Guid tvShowId, int seasonNumber) =>
        $"tv:{tvShowId}:season:{seasonNumber}:premiere";

    public static string ForMovieReleased(Guid movieId, string region) =>
        $"movie:{movieId}:released:{region}";

    public static string ForMovieInTheaters(Guid movieId, string region) =>
        $"movie:{movieId}:theaters:{region}";

    public static string ForMovieDigital(Guid movieId, string region) =>
        $"movie:{movieId}:digital:{region}";

    /// <summary>Keyed by the new date, so a date that flips back and forth is announced once.</summary>
    public static string ForMovieDateChanged(Guid movieId, string region, DateOnly newDate) =>
        string.Create(CultureInfo.InvariantCulture, $"movie:{movieId}:date:{region}:{newDate:yyyy-MM-dd}");

    public static string ForSeasonDateAnnounced(Guid tvShowId, int seasonNumber) =>
        $"tv:{tvShowId}:season:{seasonNumber}:announced";

    /// <summary>One trailer alert per movie.</summary>
    public static string ForMovieTrailer(Guid movieId) =>
        $"movie:{movieId}:trailer";

    /// <summary>A show gets new trailers every season, so at most one alert per calendar quarter.</summary>
    public static string ForTvTrailer(Guid tvShowId, DateTime publishedAtUtc) =>
        $"tv:{tvShowId}:trailer:{publishedAtUtc.Year}q{((publishedAtUtc.Month - 1) / 3) + 1}";
}
