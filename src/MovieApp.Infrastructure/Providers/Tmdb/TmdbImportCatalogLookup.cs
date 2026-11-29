using System.Globalization;
using System.Net;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Infrastructure.Providers.Tmdb.TmdbMapping;
using MovieApp.Infrastructure.Providers.Tmdb.TmdbModels;

namespace MovieApp.Infrastructure.Providers.Tmdb;

public sealed class TmdbImportCatalogLookup(TmdbApiClient apiClient) : IImportCatalogLookup
{
    public int? GetTmdbId(string externalId) =>
        TmdbExternalIdFormatter.TryParseExternalId(externalId, out var tmdbId) ? tmdbId : null;

    public string ToExternalId(int tmdbId) => TmdbExternalIdFormatter.ToExternalId(tmdbId);

    public Task<ImportMatch?> FindByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
        FindByExternalIdAsync(imdbId, "imdb_id", cancellationToken);

    public Task<ImportMatch?> FindByTvdbIdAsync(int tvdbId, CancellationToken cancellationToken = default) =>
        FindByExternalIdAsync(tvdbId.ToString(CultureInfo.InvariantCulture), "tvdb_id", cancellationToken);

    private async Task<ImportMatch?> FindByExternalIdAsync(
        string externalId,
        string externalSource,
        CancellationToken cancellationToken)
    {
        var response = await apiClient.GetAsync<TmdbFindResponseJson>(
            $"find/{Uri.EscapeDataString(externalId)}?external_source={externalSource}",
            cancellationToken);
        if (response is null)
        {
            return null;
        }

        if (response.MovieResults.FirstOrDefault() is { } movie)
        {
            return new ImportMatch(
                ImportItemKind.Movie,
                TmdbExternalIdFormatter.ToExternalId(movie.Id),
                movie.Title ?? string.Empty,
                ParseYear(movie.ReleaseDate));
        }

        if (response.TvResults.FirstOrDefault() is { } show)
        {
            return new ImportMatch(
                ImportItemKind.Show,
                TmdbExternalIdFormatter.ToExternalId(show.Id),
                show.Name ?? string.Empty,
                ParseYear(show.FirstAirDate));
        }

        return response.TvEpisodeResults.FirstOrDefault() is { ShowId: > 0, EpisodeNumber: > 0 } episode
            ? new ImportMatch(
                ImportItemKind.Episode,
                TmdbExternalIdFormatter.ToExternalId(episode.ShowId),
                episode.Name ?? string.Empty,
                ParseYear(episode.AirDate),
                episode.SeasonNumber,
                episode.EpisodeNumber)
            : null;
    }

    public async Task<IReadOnlyList<ImportTitleCandidate>> SearchAsync(
        ImportItemKind kind,
        string query,
        string language,
        CancellationToken cancellationToken = default)
    {
        var segment = kind == ImportItemKind.Show ? "tv" : "movie";
        var response = await apiClient.GetLocalizedAsync<TmdbImportSearchResponseJson>(
            $"search/{segment}?query={Uri.EscapeDataString(query)}&include_adult=false",
            language,
            cancellationToken);

        return response?.Results
            .Select(result => new ImportTitleCandidate(
                TmdbExternalIdFormatter.ToExternalId(result.Id),
                result.Title ?? result.Name ?? string.Empty,
                result.OriginalTitle ?? result.OriginalName,
                ParseYear(result.ReleaseDate ?? result.FirstAirDate)))
            .ToList() ?? [];
    }

    public async Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
        string showExternalId,
        int seasonNumber,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (!TmdbExternalIdFormatter.TryParseExternalId(showExternalId, out var tmdbId))
        {
            return [];
        }

        try
        {
            var response = await apiClient.GetLocalizedAsync<TmdbTvSeasonDetailsResponseJson>(
                $"tv/{tmdbId}/season/{seasonNumber}",
                language,
                cancellationToken);
            return response?.Episodes
                .Select(episode => new ImportEpisodeCandidate(episode.EpisodeNumber, episode.Name))
                .ToList() ?? [];
        }
        catch (TmdbApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }
    }

    private static int? ParseYear(string? date) =>
        date is { Length: >= 4 }
        && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            ? year
            : null;
}
