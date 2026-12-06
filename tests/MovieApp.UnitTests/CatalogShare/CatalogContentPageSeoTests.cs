using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.WatchProviders;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class CatalogContentPageSeoTests
{
    private static readonly Guid Id = Guid.Parse("62c1356d-1111-4222-8333-444455556666");

    private readonly PublicWebSiteRenderer _renderer = new(
        Options.Create(new CatalogShareOptions
        {
            PublicWebBaseUrl = "https://moviecaveapp.com",
            ImageCdnBaseUrl = "https://image.tmdb.org/t/p/w500",
        }),
        Options.Create(PublicStoreLinksTests.StoreConfig()));

    private static CatalogPublicSharePageModel Model(
        CatalogShareContentKind kind = CatalogShareContentKind.Movie,
        string title = "Interstellar",
        string? overview = "A team travels through a wormhole.",
        IReadOnlyList<CatalogShareWatchProvider>? providers = null,
        int voteCount = 35000,
        decimal vote = 8.4m)
    {
        var segment = kind == CatalogShareContentKind.Movie ? "movie" : "tv";
        var canonicalSegment = CatalogPathSegment.Build(title, 2014, Id);
        return new CatalogPublicSharePageModel(
            kind,
            Id,
            title,
            overview,
            2014,
            ["Science Fiction", "Drama"],
            "/poster.jpg",
            vote,
            $"https://moviecaveapp.com/{segment}/{canonicalSegment}",
            $"https://open.moviecaveapp.com/{segment}/{Id}",
            canonicalSegment,
            voteCount,
            new DateOnly(2014, 11, 5),
            kind == CatalogShareContentKind.Movie ? 169 : null,
            "Interstellar",
            providers);
    }

    private static string ExtractJsonLd(string html)
    {
        var match = Regex.Match(html, "<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    [Fact]
    public void Movie_EmitsMovieJsonLdWithCanonicalUrlAndRating()
    {
        var html = _renderer.RenderContentPage(Model(), "en");

        using var json = JsonDocument.Parse(ExtractJsonLd(html));
        var root = json.RootElement;
        Assert.Equal("https://schema.org", root.GetProperty("@context").GetString());
        Assert.Equal("Movie", root.GetProperty("@type").GetString());
        Assert.Equal("Interstellar", root.GetProperty("name").GetString());
        Assert.Equal(Model().CanonicalPageUrl, root.GetProperty("url").GetString());
        Assert.Equal("2014-11-05", root.GetProperty("datePublished").GetString());
        Assert.Equal("PT169M", root.GetProperty("duration").GetString());
        Assert.Equal(35000, root.GetProperty("aggregateRating").GetProperty("ratingCount").GetInt32());
        Assert.Contains($"<link rel=\"canonical\" href=\"{Model().CanonicalPageUrl}\" />", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Series_EmitsTvSeriesJsonLdWithoutDuration()
    {
        var html = _renderer.RenderContentPage(Model(CatalogShareContentKind.TvShow, "Breaking Bad"), "en");

        using var json = JsonDocument.Parse(ExtractJsonLd(html));
        Assert.Equal("TVSeries", json.RootElement.GetProperty("@type").GetString());
        Assert.False(json.RootElement.TryGetProperty("duration", out _));
    }

    [Fact]
    public void JsonLd_OmitsRatingWithoutVotes()
    {
        var html = _renderer.RenderContentPage(Model(voteCount: 0), "en");

        using var json = JsonDocument.Parse(ExtractJsonLd(html));
        Assert.False(json.RootElement.TryGetProperty("aggregateRating", out _));
    }

    [Fact]
    public void JsonLd_CannotBreakOutOfScriptTag()
    {
        var html = _renderer.RenderContentPage(
            Model(title: "</script><script>alert(1)</script>", overview: "</script><b>x</b>"),
            "en");

        var jsonLd = ExtractJsonLd(html);
        Assert.DoesNotContain("</script", jsonLd, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(jsonLd);
        Assert.Equal("</script><script>alert(1)</script>", json.RootElement.GetProperty("name").GetString());
        Assert.Equal(1, Regex.Matches(html, "<script", RegexOptions.IgnoreCase).Count);
    }

    [Fact]
    public void WatchSection_IsHiddenWhenNoProviders()
    {
        Assert.DoesNotContain("where-to-watch", _renderer.RenderContentPage(Model(), "tr"), StringComparison.Ordinal);
        Assert.DoesNotContain(
            "where-to-watch",
            _renderer.RenderContentPage(Model(providers: []), "tr"),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tr", "Türkiye'de nerede izlenir", "Abonelikle · Kirala")]
    [InlineData("en", "Where to watch in Türkiye", "Stream · Rent")]
    [InlineData("de", "Wo man es in der Türkei sehen kann", "Streaming · Leihen")]
    [InlineData("es", "Dónde ver en Turquía", "Streaming · Alquilar")]
    [InlineData("fr", "Où regarder en Turquie", "Streaming · Louer")]
    [InlineData("it", "Dove guardarlo in Turchia", "Streaming · Noleggia")]
    [InlineData("pt", "Onde assistir na Turquia", "Streaming · Alugar")]
    public void WatchSection_ListsProvidersInEveryLanguage(string language, string heading, string labels)
    {
        var providers = new[]
        {
            new CatalogShareWatchProvider(
                "Netflix",
                [WatchProviderAvailabilityType.Rent, WatchProviderAvailabilityType.Flatrate]),
        };

        var html = _renderer.RenderContentPage(Model(providers: providers), language);

        Assert.Contains("id=\"where-to-watch\"", html, StringComparison.Ordinal);
        var decoded = System.Net.WebUtility.HtmlDecode(html);
        Assert.Contains($"<h2>{heading}</h2>", decoded, StringComparison.Ordinal);
        Assert.Contains("<strong>Netflix</strong>", decoded, StringComparison.Ordinal);
        Assert.Contains(labels, decoded, StringComparison.Ordinal);
    }

    [Fact]
    public void Description_FallsBackWhenOverviewIsEmpty()
    {
        var html = _renderer.RenderContentPage(Model(overview: null), "en");

        Assert.Contains(
            "<meta name=\"description\" content=\"Interstellar (2014) — Movie · Science Fiction · Drama\" />",
            html,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DoesNotEmitHreflang_BecauseLanguagesShareOneUrl()
    {
        var html = _renderer.RenderContentPage(Model(), "tr");

        Assert.DoesNotContain("hreflang", html, StringComparison.OrdinalIgnoreCase);
    }
}
