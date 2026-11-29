using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.Application.Abstractions.Providers;

public sealed record ImportTitleCandidate(
    string ExternalId,
    string Title,
    string? OriginalTitle,
    int? Year);

public sealed record ImportEpisodeCandidate(int EpisodeNumber, string? Name);

/// <summary>Read-only provider lookups used to match third-party library exports.</summary>
public interface IImportCatalogLookup
{
    /// <summary>TMDB id encoded in a provider id, used to skip a fetch for titles already in the catalog.</summary>
    int? GetTmdbId(string externalId);

    /// <summary>Provider external id for a TMDB catalog id (Trakt exports carry these).</summary>
    string ToExternalId(int tmdbId);

    Task<ImportMatch?> FindByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default);

    /// <summary>TV Time exports identify shows by TheTVDB id.</summary>
    Task<ImportMatch?> FindByTvdbIdAsync(int tvdbId, CancellationToken cancellationToken = default);

    /// <param name="kind">Movie or Show.</param>
    /// <param name="language">Language the exported title is written in, for example "tr-TR".</param>
    Task<IReadOnlyList<ImportTitleCandidate>> SearchAsync(
        ImportItemKind kind,
        string query,
        string language,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
        string showExternalId,
        int seasonNumber,
        string language,
        CancellationToken cancellationToken = default);
}
