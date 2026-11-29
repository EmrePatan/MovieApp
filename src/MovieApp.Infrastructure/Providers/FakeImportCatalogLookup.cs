using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.Infrastructure.Providers;

/// <summary>Offline lookup backed by the fake movie and TV catalogs.</summary>
public sealed class FakeImportCatalogLookup(
    FakeMovieDataProvider movies,
    FakeTvShowDataProvider shows) : IImportCatalogLookup
{
    private const int ProbeSize = 20;

    public int? GetTmdbId(string externalId) =>
        externalId == FakeMovieDataProvider.MatrixExternalId ? FakeMovieDataProvider.MatrixTmdbId : null;

    public string ToExternalId(int tmdbId) =>
        tmdbId == FakeMovieDataProvider.MatrixTmdbId
            ? FakeMovieDataProvider.MatrixExternalId
            : $"fake-tmdb-{tmdbId}";

    public Task<ImportMatch?> FindByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
        Task.FromResult(imdbId == "tt9000060"
            ? new ImportMatch(ImportItemKind.Movie, FakeMovieDataProvider.MatrixExternalId, "The Matrix", 1999)
            : null);

    public Task<ImportMatch?> FindByTvdbIdAsync(int tvdbId, CancellationToken cancellationToken = default) =>
        Task.FromResult(tvdbId == 81189
            ? new ImportMatch(ImportItemKind.Show, "fake-tv-900101", "Breaking Bad", 2008)
            : null);

    public async Task<IReadOnlyList<ImportTitleCandidate>> SearchAsync(
        ImportItemKind kind,
        string query,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (kind == ImportItemKind.Show)
        {
            var tv = await shows.SearchTvShowsAsync(query, 1, ProbeSize, cancellationToken);
            return tv.Results
                .Select(item => new ImportTitleCandidate(item.ExternalId, item.Title, null, item.FirstAirDate?.Year))
                .ToList();
        }

        var found = await movies.SearchMoviesAsync(query, 1, ProbeSize, cancellationToken);
        return found.Results
            .Select(item => new ImportTitleCandidate(
                item.ExternalId, item.Title, item.OriginalTitle, item.ReleaseDate?.Year))
            .ToList();
    }

    public async Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
        string showExternalId,
        int seasonNumber,
        string language,
        CancellationToken cancellationToken = default)
    {
        var season = await shows.GetSeasonAsync(showExternalId, seasonNumber, cancellationToken);
        return season?.Episodes
            .Select(episode => new ImportEpisodeCandidate(episode.EpisodeNumber, episode.Name))
            .ToList() ?? [];
    }
}
