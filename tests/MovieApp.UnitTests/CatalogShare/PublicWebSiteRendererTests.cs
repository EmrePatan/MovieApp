using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class PublicWebSiteRendererTests
{
    private readonly PublicWebSiteRenderer _renderer = new(Options.Create(new CatalogShareOptions
    {
        PublicWebBaseUrl = "https://moviecaveapp.com",
        ImageCdnBaseUrl = "https://image.tmdb.org/t/p/w500",
    }));

    [Fact]
    public void RenderLanding_IncludesCanonicalTrendingAndGetAppCta()
    {
        var movieId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var model = new PublicWebLandingPageModel(
            "https://moviecaveapp.com/",
            "https://moviecaveapp.com/app",
            [
                new PublicWebCatalogCard(
                    movieId,
                    "Test Movie",
                    2024,
                    7.5m,
                    "/poster.jpg",
                    "https://moviecaveapp.com/movie/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            ],
            []);

        var html = _renderer.RenderLanding(model, "tr");

        Assert.Contains("rel=\"canonical\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://moviecaveapp.com/", html, StringComparison.Ordinal);
        Assert.Contains("Trend Filmler", html, StringComparison.Ordinal);
        Assert.Contains("/movie/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", html, StringComparison.Ordinal);
        Assert.Contains("Movie Cave", html, StringComparison.Ordinal);
        Assert.Contains("https://moviecaveapp.com/app", html, StringComparison.Ordinal);
        Assert.Contains("Tümünü gör", html, StringComparison.Ordinal);
        Assert.Contains("--accent:#C4A35A", html, StringComparison.Ordinal);
        Assert.Contains("--bg:#050508", html, StringComparison.Ordinal);
        Assert.Contains("theme-color", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenderContentPage_KeepsOpenInAppDeepLinkAndGetAppSecondary()
    {
        var movieId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var model = new CatalogPublicSharePageModel(
            CatalogShareContentKind.Movie,
            movieId,
            "Example",
            "Overview text",
            2020,
            ["Drama"],
            "/poster.jpg",
            8.1m,
            "https://moviecaveapp.com/movie/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
            "https://open.moviecaveapp.com/movie/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        var html = _renderer.RenderContentPage(model, "en");

        Assert.Contains("open.moviecaveapp.com/movie/", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://moviecaveapp.com/app", html, StringComparison.Ordinal);
        Assert.Contains("Get the app", html, StringComparison.Ordinal);
    }
}
