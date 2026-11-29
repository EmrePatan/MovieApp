using System.IO.Compression;
using System.Text;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class TraktExportParserTests
{
    private static readonly DateOnly Today = new(2026, 11, 28);

    [Fact]
    public void JsonHistoryAndRatingsMergeByTmdbId()
    {
        var history = """
            [
              {
                "watched_at": "2020-03-14T12:00:00.000Z",
                "type": "movie",
                "movie": { "title": "The Matrix", "year": 1999, "ids": { "imdb": "tt0133093", "tmdb": 900060 } }
              }
            ]
            """;
        var ratings = """
            [
              {
                "rated_at": "2020-03-15T12:00:00.000Z",
                "rating": 9,
                "type": "movie",
                "movie": { "title": "The Matrix", "year": 1999, "ids": { "tmdb": 900060 } }
              }
            ]
            """;

        var result = ImportFileParser.Parse(
            [
                new ImportFile("watched-history-1.json", history),
                new ImportFile("ratings-movies.json", ratings),
            ],
            netflixDayFirstHint: false,
            Today);

        Assert.All(result.Sources, source => Assert.Equal(ImportSource.Trakt, source));
        var item = Assert.Single(result.Items);
        Assert.Equal(ImportItemKind.Movie, item.Kind);
        Assert.Equal(900060, item.TmdbId);
        Assert.Equal("tt0133093", item.ImdbId);
        Assert.Equal(9, item.Rating);
        Assert.True(item.Watched);
        Assert.Equal(new DateOnly(2020, 3, 14), item.WatchedOn);
    }

    [Fact]
    public void ZipExportReadsWatchlistAndEpisodeHistory()
    {
        var zip = Zip(
            ("watched-history-1.json",
                """
                [
                  {
                    "watched_at": "2021-01-02T00:00:00.000Z",
                    "type": "episode",
                    "episode": { "season": 1, "number": 1, "title": "Pilot" },
                    "show": { "title": "Breaking Bad", "year": 2008, "ids": { "tmdb": 1396, "imdb": "tt0903747" } }
                  }
                ]
                """),
            ("lists-watchlist.json",
                """
                [
                  {
                    "listed_at": "2024-01-01T00:00:00.000Z",
                    "type": "movie",
                    "movie": { "title": "The Matrix", "year": 1999, "ids": { "tmdb": 900060 } }
                  }
                ]
                """));

        var result = ImportFileParser.Parse(
            [new ImportFile("trakt-export.zip", Convert.ToBase64String(zip), IsBase64: true)],
            netflixDayFirstHint: false,
            Today);

        Assert.Equal(ImportSource.Trakt, Assert.Single(result.Sources));
        Assert.Equal(2, result.Items.Count);
        var episode = Assert.Single(result.Items, item => item.Kind == ImportItemKind.Episode);
        Assert.Equal(1, episode.SeasonNumber);
        Assert.Equal(1, episode.EpisodeNumber);
        Assert.Equal(1396, episode.TmdbId);
        Assert.True(Assert.Single(result.Items, item => item.Watchlist).Watchlist);
    }

    [Fact]
    public void RealExportShape_UnnumberedHistoryAndNestedPlexIds()
    {
        // Official Raw Export uses watched-history.json (no -1) and ids.plex as { guid, slug }.
        var zip = Zip(
            ("watched-history.json",
                """
                [
                  {
                    "id": 1,
                    "watched_at": "2026-11-29T01:27:00.000Z",
                    "action": "watch",
                    "type": "movie",
                    "movie": {
                      "title": "You Can See Everything",
                      "year": 2026,
                      "ids": {
                        "imdb": "tt45368240",
                        "tmdb": 1765072,
                        "trakt": 1398468,
                        "plex": { "guid": "6a9fd4ec7571c8758b8c2589", "slug": "you-can-see-everything-2026" }
                      }
                    }
                  },
                  {
                    "id": 2,
                    "watched_at": "2026-11-29T01:26:00.000Z",
                    "action": "watch",
                    "type": "episode",
                    "episode": { "season": 1, "number": 1, "title": "Pilot" },
                    "show": {
                      "title": "Lanterns",
                      "year": 2026,
                      "ids": { "tmdb": 95350, "imdb": "tt26545992", "plex": { "guid": "6475f4e274668225adb2c0e0" } }
                    }
                  }
                ]
                """),
            ("ratings-movies.json",
                """
                [
                  {
                    "rated_at": "2026-11-29T01:27:22.000Z",
                    "rating": 9,
                    "type": "movie",
                    "movie": {
                      "title": "You Can See Everything",
                      "year": 2026,
                      "ids": { "tmdb": 1765072, "imdb": "tt45368240" }
                    }
                  }
                ]
                """),
            ("lists-watchlist.json", "[]"),
            ("watched-movies.json",
                """
                [
                  {
                    "plays": 1,
                    "last_watched_at": "2026-11-29T01:27:00.000Z",
                    "movie": {
                      "title": "You Can See Everything",
                      "year": 2026,
                      "ids": { "tmdb": 1765072 }
                    }
                  }
                ]
                """),
            ("watched-shows.json",
                """
                [
                  {
                    "plays": 1,
                    "last_watched_at": "2026-11-29T01:26:00.000Z",
                    "show": { "title": "Lanterns", "year": 2026, "ids": { "tmdb": 95350 } }
                  }
                ]
                """));

        var result = ImportFileParser.Parse(
            [new ImportFile("trakt-export.zip", Convert.ToBase64String(zip), IsBase64: true)],
            netflixDayFirstHint: false,
            new DateOnly(2026, 11, 29));

        Assert.Equal(ImportSource.Trakt, Assert.Single(result.Sources));
        Assert.Equal(2, result.Items.Count);
        var movie = Assert.Single(result.Items, item => item.Kind == ImportItemKind.Movie);
        Assert.Equal(1765072, movie.TmdbId);
        Assert.Equal("tt45368240", movie.ImdbId);
        Assert.Equal(9, movie.Rating);
        Assert.True(movie.Watched);
        var episode = Assert.Single(result.Items, item => item.Kind == ImportItemKind.Episode);
        Assert.Equal(95350, episode.TmdbId);
        Assert.Equal(1, episode.SeasonNumber);
        Assert.Equal(1, episode.EpisodeNumber);
    }

    [Fact]
    public async Task TmdbIdSkipsTitleSearchInMatcher()
    {
        var lookup = new PassThroughLookup();
        var match = await new ImportTitleMatcher(lookup).MatchAsync(
            new ImportItem(ImportItemKind.Movie, "Anything", 1999, TmdbId: 900060),
            "en-US");

        Assert.Equal("tmdb-900060", match!.ExternalId);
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

    private sealed class PassThroughLookup : MovieApp.Application.Abstractions.Providers.IImportCatalogLookup
    {
        public int SearchCalls { get; private set; }

        public int? GetTmdbId(string externalId) => null;

        public string ToExternalId(int tmdbId) => $"tmdb-{tmdbId}";

        public Task<MovieApp.Application.Services.LibraryImports.ImportMatch?> FindByImdbIdAsync(
            string imdbId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<MovieApp.Application.Services.LibraryImports.ImportMatch?>(null);

        public Task<MovieApp.Application.Services.LibraryImports.ImportMatch?> FindByTvdbIdAsync(
            int tvdbId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<MovieApp.Application.Services.LibraryImports.ImportMatch?>(null);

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
