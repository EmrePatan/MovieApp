using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Application.Services.ShareIntake;

namespace MovieApp.UnitTests.ShareIntake;

public sealed class SharedLinkParserTests
{
    private static readonly string[] OwnHosts = ["moviecaveapp.com", "open.moviecaveapp.com"];
    private static readonly Guid CatalogId = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    public static TheoryData<string, SharedLinkSource, string?> IdLinks => new()
    {
        { "https://www.imdb.com/title/tt0068646/", SharedLinkSource.Imdb, "tt0068646" },
        { "https://m.imdb.com/title/tt0068646/?ref_=ext_shr_lnk", SharedLinkSource.Imdb, "tt0068646" },
        { "imdb.com/title/tt0113277", SharedLinkSource.Imdb, "tt0113277" },
        { "https://www.imdb.com/TITLE/TT0068646", SharedLinkSource.Imdb, "tt0068646" },
        { "The Godfather (1972) - IMDb https://m.imdb.com/title/tt0068646/", SharedLinkSource.Imdb, "tt0068646" },
    };

    [Theory]
    [MemberData(nameof(IdLinks))]
    public void ImdbLinksGiveTheImdbId(string text, SharedLinkSource source, string? imdbId)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.NotNull(reference);
        Assert.Equal(source, reference.Source);
        Assert.Equal(imdbId, reference.ImdbId);
    }

    [Theory]
    [InlineData("https://www.themoviedb.org/movie/949-heat", ImportItemKind.Movie, 949)]
    [InlineData("https://www.themoviedb.org/tv/1396-breaking-bad?language=tr-TR", ImportItemKind.Show, 1396)]
    [InlineData("https://themoviedb.org/movie/949", ImportItemKind.Movie, 949)]
    [InlineData("https://www.themoviedb.org/tr/movie/949-heat/cast", ImportItemKind.Movie, 949)]
    public void TmdbLinksGiveKindAndId(string text, ImportItemKind kind, int tmdbId)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.Equal(SharedLinkSource.Tmdb, reference!.Source);
        Assert.Equal(kind, reference.Kind);
        Assert.Equal(tmdbId, reference.TmdbId);
    }

    [Fact]
    public void OwnLinksGiveTheCatalogId()
    {
        var segment = CatalogPathSegment.Build("Heat", 1995, CatalogId);

        var readable = SharedLinkParser.Parse($"Watch this https://moviecaveapp.com/movie/{segment}", OwnHosts);
        var bareGuid = SharedLinkParser.Parse($"https://open.moviecaveapp.com/tv/{CatalogId:D}", OwnHosts);
        var www = SharedLinkParser.Parse($"https://www.moviecaveapp.com/movie/{segment}", OwnHosts);
        var scheme = SharedLinkParser.Parse($"movieapp://movie/{segment}", OwnHosts);

        Assert.Equal((SharedLinkSource.Catalog, ImportItemKind.Movie, CatalogId), (readable!.Source, readable.Kind, readable.CatalogId!.Value));
        Assert.Equal((SharedLinkSource.Catalog, ImportItemKind.Show, CatalogId), (bareGuid!.Source, bareGuid.Kind, bareGuid.CatalogId!.Value));
        Assert.Equal(CatalogId, www!.CatalogId);
        Assert.Equal(CatalogId, scheme!.CatalogId);
    }

    [Fact]
    public void OurPathOnSomeoneElsesHostIsNotACatalogLink()
    {
        var segment = CatalogPathSegment.Build("Heat", 1995, CatalogId);

        Assert.Null(SharedLinkParser.Parse($"https://moviecaveapp.com.evil.example/movie/{segment}", OwnHosts));
        Assert.Null(SharedLinkParser.Parse($"https://evilmoviecaveapp.com/movie/{segment}", OwnHosts));
    }

    [Theory]
    [InlineData("https://letterboxd.com/film/the-godfather/", "the godfather", null, null)]
    [InlineData("https://letterboxd.com/film/dune-2021/", "dune", 2021, "dune 2021")]
    [InlineData("https://letterboxd.com/film/blade-runner-2049/", "blade runner", 2049, "blade runner 2049")]
    [InlineData("https://letterboxd.com/someone/film/heat/", "heat", null, null)]
    [InlineData("letterboxd.com/film/parasite-2019", "parasite", 2019, "parasite 2019")]
    [InlineData("https://letterboxd.com/film/1917/", "1917", null, null)]
    public void LetterboxdSlugsBecomeTitles(string text, string title, int? year, string? fallback)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.Equal(SharedLinkSource.Letterboxd, reference!.Source);
        Assert.Equal(ImportItemKind.Unknown, reference.Kind);
        Assert.Equal(title, reference.Title);
        Assert.Equal(year, reference.Year);
        Assert.Equal(fallback, reference.FallbackTitle);
    }

    [Theory]
    [InlineData("https://www.justwatch.com/us/movie/heat", ImportItemKind.Movie, "heat")]
    [InlineData("https://www.justwatch.com/tr/film/baba", ImportItemKind.Movie, "baba")]
    [InlineData("https://www.justwatch.com/tr/dizi/breaking-bad", ImportItemKind.Show, "breaking bad")]
    [InlineData("https://www.justwatch.com/us/tv-show/breaking-bad", ImportItemKind.Show, "breaking bad")]
    [InlineData("https://www.justwatch.com/de/serie/dark", ImportItemKind.Show, "dark")]
    [InlineData("https://www.justwatch.com/es/pelicula/el-padrino", ImportItemKind.Movie, "el padrino")]
    public void JustWatchPathsGiveKindAndTitle(string text, ImportItemKind kind, string title)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.Equal(SharedLinkSource.JustWatch, reference!.Source);
        Assert.Equal(kind, reference.Kind);
        Assert.Equal(title, reference.Title);
    }

    [Theory]
    [InlineData("Heat (1995)", "Heat", 1995)]
    [InlineData("  “Heat (1995)”  ", "Heat", 1995)]
    [InlineData("Blade Runner 2049", "Blade Runner 2049", null)]
    [InlineData("Babam ve Oğlum (2005)", "Babam ve Oğlum", 2005)]
    [InlineData("千と千尋の神隠し (2001)", "千と千尋の神隠し", 2001)]
    [InlineData("Heat (1995) - IMDb", "Heat", 1995)]
    [InlineData("Parasite on Letterboxd", "Parasite", null)]
    [InlineData("Heat (3000)", "Heat (3000)", null)]
    public void PlainTextGivesTitleAndYear(string text, string title, int? year)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.Equal(SharedLinkSource.Text, reference!.Source);
        Assert.Equal(title, reference.Title);
        Assert.Equal(year, reference.Year);
    }

    [Fact]
    public void FirstReadableUrlWinsInMixedText()
    {
        const string text = "Saw this on https://example.com/x and then https://www.imdb.com/title/tt0113277/ "
            + "also https://letterboxd.com/film/heat/";

        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.Equal(SharedLinkSource.Imdb, reference!.Source);
        Assert.Equal("tt0113277", reference.ImdbId);
    }

    [Fact]
    public void ShortLinkFallsBackToTheTitleNextToIt()
    {
        var withTitle = SharedLinkParser.Parse("Parasite (2019) on Letterboxd\nhttps://boxd.it/hTha", OwnHosts);
        var alone = SharedLinkParser.Parse("https://boxd.it/hTha", OwnHosts);

        Assert.Equal((SharedLinkSource.Text, "Parasite", 2019), (withTitle!.Source, withTitle.Title, withTitle.Year));
        Assert.Null(alone);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t ")]
    [InlineData("https://example.com/movie/heat")]
    [InlineData("https://www.imdb.com/name/nm0000199/")]
    [InlineData("https://www.imdb.com/title/tt12/")]
    [InlineData("https://www.themoviedb.org/person/1158")]
    [InlineData("https://www.themoviedb.org/movie/99999999999")]
    [InlineData("https://letterboxd.com/someone/list/favorites/")]
    [InlineData("https://www.justwatch.com/us/provider/netflix")]
    [InlineData("ftp://imdb.com/title/tt0068646/")]
    [InlineData("javascript:alert(1)//imdb.com/title/tt0068646")]
    [InlineData("--- ... !!!")]
    public void UnreadableTextGivesNothing(string text)
    {
        var reference = SharedLinkParser.Parse(text, OwnHosts);

        Assert.True(reference is null || reference.Source == SharedLinkSource.Text && reference.ImdbId is null,
            $"Unexpected {reference}");
        if (reference is not null)
        {
            // Only "javascript:alert(1)//imdb.com/..." style junk can fall back to text; it never becomes an id.
            Assert.Null(reference.TmdbId);
            Assert.Null(reference.CatalogId);
        }
    }

    [Fact]
    public void LookAlikeUnicodeHostIsNotImdb()
    {
        // Cyrillic "і" in the host: the punycode form never equals imdb.com.
        var reference = SharedLinkParser.Parse("https://www.іmdb.com/title/tt0068646/", OwnHosts);

        Assert.True(reference is null || reference.ImdbId is null);
    }

    [Fact]
    public void UnicodeSlugIsDecoded()
    {
        var reference = SharedLinkParser.Parse("https://www.justwatch.com/tr/film/babam-ve-o%C4%9Flum", OwnHosts);

        Assert.Equal("babam ve oğlum", reference!.Title);
    }

    [Fact]
    public void VeryLongTextIsCutAndNeverThrows()
    {
        var noise = new string('a', 50_000);
        var urlAfterTheCut = SharedLinkParser.Parse(noise + " https://www.imdb.com/title/tt0068646/", OwnHosts);
        var longTitle = SharedLinkParser.Parse(new string('x', SharedLinkParser.MaxTitleLength + 1), OwnHosts);
        var longSlug = SharedLinkParser.Parse("https://letterboxd.com/film/" + new string('a', 5000) + "/", OwnHosts);

        Assert.Null(urlAfterTheCut);
        Assert.Null(longTitle);
        Assert.Null(longSlug);
    }

    [Fact]
    public void BrokenUrlsDoNotThrow()
    {
        string[] inputs =
        [
            "https://",
            "https://[::1",
            "https://www.imdb.com/title/tt0068646/%E0%A4%A",
            "https://letterboxd.com/film/%ZZ/",
            "movieapp://",
            "movieapp://movie/",
            "https://moviecaveapp.com/movie/not-an-id",
        ];

        foreach (var input in inputs)
        {
            var exception = Record.Exception(() => SharedLinkParser.Parse(input, OwnHosts));
            Assert.Null(exception);
        }
    }
}
