namespace MovieApp.Domain.Enums;

public enum CatalogReleaseEventType
{
    NewEpisode,
    NewSeasonPremiere,

    /// <summary>A release with no regional theatrical or digital date to tell them apart.</summary>
    MovieReleased,
    MovieInTheaters,
    MovieDigital,
    MovieDateChanged,
    SeasonDateAnnounced,
    Trailer
}
