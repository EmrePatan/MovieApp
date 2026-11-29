using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class ImportTitleMatcherTests
{
    [Fact]
    public async Task OnlyAnExactTitleIsAccepted()
    {
        var lookup = new StubLookup();
        lookup.Titles["movie|en-US"] = [new ImportTitleCandidate("1", "Heat Wave", null, 1995)];

        var match = await new ImportTitleMatcher(lookup)
            .MatchAsync(new ImportItem(ImportItemKind.Movie, "Heat", 1995), "en-US");

        Assert.Null(match);
    }

    [Fact]
    public async Task YearPrefersExactThenAllowsOneYearOfDrift()
    {
        var lookup = new StubLookup();
        lookup.Titles["movie|en-US"] =
        [
            new ImportTitleCandidate("remake", "Heat", null, 2020),
            new ImportTitleCandidate("drift", "Heat", null, 1996),
            new ImportTitleCandidate("exact", "Heat", null, 1995),
        ];
        var matcher = new ImportTitleMatcher(lookup);

        var exact = await matcher.MatchAsync(new ImportItem(ImportItemKind.Movie, "Heat", 1995), "en-US");
        var drift = await matcher.MatchAsync(new ImportItem(ImportItemKind.Movie, "Heat", 1997), "en-US");
        var none = await matcher.MatchAsync(new ImportItem(ImportItemKind.Movie, "Heat", 2005), "en-US");

        Assert.Equal("exact", exact!.ExternalId);
        Assert.Equal("drift", drift!.ExternalId);
        Assert.Null(none);
    }

    [Fact]
    public async Task LocalizedEpisodeNameResolvesTheEpisodeNumber()
    {
        var lookup = new StubLookup();
        lookup.Titles["show|tr-TR"] = [new ImportTitleCandidate("dark", "Dark", "Dark", 2017)];
        lookup.Seasons["dark|1|tr-TR"] = [new ImportEpisodeCandidate(1, "Sırlar"), new ImportEpisodeCandidate(2, "Yalanlar")];

        var match = await new ImportTitleMatcher(lookup).MatchAsync(
            new ImportItem(ImportItemKind.Episode, "Dark", SeasonNumber: 1, EpisodeTitle: "YALANLAR"), "tr-TR");

        Assert.Equal(2, match!.EpisodeNumber);
        Assert.Equal(1, match.SeasonNumber);
    }

    [Fact]
    public async Task NumberedPlaceholderFallsBackToTheEpisodeNumber()
    {
        var lookup = new StubLookup();
        lookup.Titles["show|en-US"] = [new ImportTitleCandidate("x", "X", null, null)];
        lookup.Seasons["x|1|en-US"] = [new ImportEpisodeCandidate(3, "Named")];

        var match = await new ImportTitleMatcher(lookup).MatchAsync(
            new ImportItem(ImportItemKind.Episode, "X", SeasonNumber: 1, EpisodeTitle: "Episode 3"), "en-US");

        Assert.Equal(3, match!.EpisodeNumber);
    }

    [Fact]
    public void NormalizationIgnoresCaseAccentsPunctuationAndTurkishI()
    {
        Assert.Equal(ImportTitleMatcher.Normalize("Amélie!"), ImportTitleMatcher.Normalize("AMELIE"));
        Assert.Equal(ImportTitleMatcher.Normalize("Kış Uykusu"), ImportTitleMatcher.Normalize("KIŞ UYKUSU"));
        Assert.Equal(ImportTitleMatcher.Normalize("İklimler"), ImportTitleMatcher.Normalize("iklimler"));
    }

    private sealed class StubLookup : IImportCatalogLookup
    {
        public Dictionary<string, ImportTitleCandidate[]> Titles { get; } = [];

        public Dictionary<string, ImportEpisodeCandidate[]> Seasons { get; } = [];

        public int? GetTmdbId(string externalId) => null;

        public string ToExternalId(int tmdbId) => $"tmdb-{tmdbId}";

        public Task<ImportMatch?> FindByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ImportMatch?>(null);

        public Task<ImportMatch?> FindByTvdbIdAsync(int tvdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ImportMatch?>(null);

        public Task<IReadOnlyList<ImportTitleCandidate>> SearchAsync(
            ImportItemKind kind,
            string query,
            string language,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ImportTitleCandidate>>(
                Titles.GetValueOrDefault($"{kind.ToString().ToLowerInvariant()}|{language}") ?? []);

        public Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
            string showExternalId,
            int seasonNumber,
            string language,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ImportEpisodeCandidate>>(
                Seasons.GetValueOrDefault($"{showExternalId}|{seasonNumber}|{language}") ?? []);
    }
}
