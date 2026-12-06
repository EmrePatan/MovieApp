namespace MovieApp.Domain.Enums;

public enum UserReleaseNotificationType
{
    NewEpisodes,
    NewSeason,
    MovieReleased,
    WatchlistAvailable,

    /// <summary>Push-only weekly recap. It points at no single title and never shows in the inbox.</summary>
    WeeklyDigest
}
