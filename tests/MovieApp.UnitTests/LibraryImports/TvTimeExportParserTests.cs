using System.IO.Compression;
using System.Text;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class TvTimeExportParserTests
{
    private static readonly DateOnly Today = new(2026, 11, 29);

    [Fact]
    public void GdprV2EpisodeRowsUseRealColumnNames()
    {
        var result = ImportFileParser.Parse(
            [
                new ImportFile(
                    "tracking-prod-records-v2.csv",
                    string.Join(
                        "\n",
                        "key,s_id,ep_id,s_no,ep_no,created_at,series_name",
                        "watch-episode-1,81189,62085,1,1,2021-01-02T00:00:00Z,Breaking Bad")),
            ],
            netflixDayFirstHint: false,
            Today);

        Assert.Equal([ImportSource.TvTime], result.Sources);
        var item = Assert.Single(result.Items);
        Assert.Equal(ImportItemKind.Episode, item.Kind);
        Assert.Equal("Breaking Bad", item.Title);
        Assert.Equal(81189, item.TvdbId);
        Assert.Equal(1, item.SeasonNumber);
        Assert.Equal(1, item.EpisodeNumber);
        Assert.True(item.Watched);
        Assert.Equal(new DateOnly(2021, 1, 2), item.WatchedOn);
    }

    [Fact]
    public void GdprFollowRowsBecomeShowWatchlistEntries()
    {
        var result = ImportFileParser.Parse(
            [
                new ImportFile(
                    "tracking-prod-records-v2.csv",
                    string.Join(
                        "\n",
                        "key,s_id,is_followed,series_name",
                        "user-series-81189,81189,true,Breaking Bad")),
            ],
            netflixDayFirstHint: false,
            Today);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportItemKind.Show, item.Kind);
        Assert.Equal(81189, item.TvdbId);
        Assert.True(item.Watchlist);
        Assert.False(item.Watched);
    }

    [Fact]
    public void GdprMovieRowsUseEntityTypeAndWatchType()
    {
        var result = ImportFileParser.Parse(
            [
                new ImportFile(
                    "tracking-prod-records.csv",
                    string.Join(
                        "\n",
                        "entity_type,movie_name,type,release_date,created_at,rewatch_count",
                        "movie,The Matrix,watch,1999-03-31,2020-03-14T12:00:00Z,0")),
            ],
            netflixDayFirstHint: false,
            Today);

        var item = Assert.Single(result.Items);
        Assert.Equal(ImportItemKind.Movie, item.Kind);
        Assert.Equal("The Matrix", item.Title);
        Assert.Equal(1999, item.Year);
        Assert.True(item.Watched);
        Assert.Equal(new DateOnly(2020, 3, 14), item.WatchedOn);
    }

    [Fact]
    public void UnknownCsvStillRejectedAndMentionsTvTime()
    {
        var error = Assert.Throws<MovieApp.Application.Exceptions.ValidationException>(
            () => ImportFileParser.Parse(
                [new ImportFile("x.csv", "a,b,c\n1,2,3")],
                netflixDayFirstHint: false,
                Today));
        Assert.Contains("TV Time", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ZipExportReadsEpisodeAndMovieFiles()
    {
        var zip = Zip(
            ("tracking-prod-records-v2.csv",
                string.Join(
                    "\n",
                    "key,s_id,ep_id,s_no,ep_no,created_at,series_name",
                    "watch-episode-1,81189,62085,1,1,2021-01-02T00:00:00Z,Breaking Bad")),
            ("tracking-prod-records.csv",
                string.Join(
                    "\n",
                    "entity_type,movie_name,type,release_date,created_at,rewatch_count",
                    "movie,The Matrix,watch,1999-03-31,2020-03-14T12:00:00Z,0")));

        var result = ImportFileParser.Parse(
            [new ImportFile("tv-time-personal-data.zip", Convert.ToBase64String(zip), IsBase64: true)],
            netflixDayFirstHint: false,
            Today);

        Assert.Equal(ImportSource.TvTime, Assert.Single(result.Sources));
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, item => item.Kind == ImportItemKind.Episode && item.TvdbId == 81189);
        Assert.Contains(result.Items, item => item.Kind == ImportItemKind.Movie && item.Title == "The Matrix");
    }

    [Fact]
    public async Task TvdbIdResolvesShowWithoutTitleSearch()
    {
        var lookup = new TvdbPassThroughLookup();
        var match = await new ImportTitleMatcher(lookup).MatchAsync(
            new ImportItem(ImportItemKind.Episode, "TVDB 81189", TvdbId: 81189, SeasonNumber: 1, EpisodeNumber: 1),
            "en-US");

        Assert.Equal("fake-tv-900101", match!.ExternalId);
        Assert.Equal(ImportItemKind.Episode, match.Kind);
        Assert.Equal("Breaking Bad", match.Title);
        Assert.Equal(0, lookup.SearchCalls);
    }

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private sealed class TvdbPassThroughLookup : MovieApp.Application.Abstractions.Providers.IImportCatalogLookup
    {
        public int SearchCalls { get; private set; }

        public int? GetTmdbId(string externalId) => null;

        public string ToExternalId(int tmdbId) => $"tmdb-{tmdbId}";

        public Task<ImportMatch?> FindByImdbIdAsync(
            string imdbId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ImportMatch?>(null);

        public Task<ImportMatch?> FindByTvdbIdAsync(
            int tvdbId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(tvdbId == 81189
                ? new ImportMatch(ImportItemKind.Show, "fake-tv-900101", "Breaking Bad", 2008)
                : null);

        public Task<IReadOnlyList<MovieApp.Application.Abstractions.Providers.ImportTitleCandidate>> SearchAsync(
            ImportItemKind kind,
            string query,
            string language,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            return Task.FromResult<IReadOnlyList<MovieApp.Application.Abstractions.Providers.ImportTitleCandidate>>([]);
        }

        public Task<IReadOnlyList<MovieApp.Application.Abstractions.Providers.ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
            string showExternalId,
            int seasonNumber,
            string language,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MovieApp.Application.Abstractions.Providers.ImportEpisodeCandidate>>([]);
    }
}
