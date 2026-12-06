using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class PublicWebSiteRendererTests
{
    private readonly PublicWebSiteRenderer _renderer = new(
        Options.Create(new CatalogShareOptions
        {
            PublicWebBaseUrl = "https://moviecaveapp.com",
            ImageCdnBaseUrl = "https://image.tmdb.org/t/p/w500",
        }),
        Options.Create(PublicStoreLinksTests.StoreConfig()));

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

    [Fact]
    public void RenderContentPage_AddsStoreButtonsWithMovieCampaign()
    {
        var movieId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        var model = new CatalogPublicSharePageModel(
            CatalogShareContentKind.Movie,
            movieId,
            "Example",
            "Overview",
            2020,
            [],
            "/poster.jpg",
            8.1m,
            $"https://moviecaveapp.com/movie/{movieId}",
            $"https://open.moviecaveapp.com/movie/{movieId}");

        var html = _renderer.RenderContentPage(model, "en");

        Assert.Contains(
            "class=\"button-secondary\" href=\"https://apps.apple.com/app/id6814454427?mt=8&amp;ct=web_movie\">App Store</a>",
            html,
            StringComparison.Ordinal);
        Assert.Contains(
            "href=\"https://play.google.com/store/apps/details?id=com.movieapp.mobile&amp;referrer=utm_source%3Dmoviecaveapp_web%26utm_medium%3Dweb%26utm_campaign%3Dweb_movie\">Google Play</a>",
            html,
            StringComparison.Ordinal);
    }

    [Fact]
    public void RenderContentPage_SeriesUsesTvCampaignAndAppArgument()
    {
        var tvId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var model = new CatalogPublicSharePageModel(
            CatalogShareContentKind.TvShow,
            tvId,
            "Series",
            "Overview",
            2021,
            [],
            "/poster.jpg",
            7.0m,
            $"https://moviecaveapp.com/tv/{tvId}",
            $"https://open.moviecaveapp.com/tv/{tvId}");

        var html = _renderer.RenderContentPage(model, "en");

        Assert.Contains("ct=web_tv", html, StringComparison.Ordinal);
        Assert.Contains(
            $"<meta name=\"apple-itunes-app\" content=\"app-id=6814454427, app-argument=https://moviecaveapp.com/tv/{tvId}\" />",
            html,
            StringComparison.Ordinal);
    }

    [Fact]
    public void RenderLanding_AddsSmartBannerWithoutAppArgumentAndHomeCampaign()
    {
        var model = new PublicWebLandingPageModel("https://moviecaveapp.com/", "https://moviecaveapp.com/app", [], []);

        var html = _renderer.RenderLanding(model, "en");

        Assert.Contains("<meta name=\"apple-itunes-app\" content=\"app-id=6814454427\" />", html, StringComparison.Ordinal);
        Assert.Contains("ct=web_home", html, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderListing_AddsStoreButtonsWithListingCampaignAndNoBanner()
    {
        var model = new PublicWebCatalogListingPageModel(
            "https://moviecaveapp.com/movies",
            "Trending Movies — Movie Cave",
            "Explore",
            "movie",
            []);

        var html = _renderer.RenderListing(model, "en");

        Assert.Contains("ct=web_listing", html, StringComparison.Ordinal);
        Assert.DoesNotContain("apple-itunes-app", html, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderWithoutStoreConfig_OmitsBannerAndStoreButtons()
    {
        var renderer = new PublicWebSiteRenderer(
            Options.Create(new CatalogShareOptions { PublicWebBaseUrl = "https://moviecaveapp.com" }),
            Options.Create(new MobileAppConfigOptions
            {
                Versions = new MobileAppConfigVersionsOptions
                {
                    Ios = new MobileAppConfigPlatformVersionOptions { StoreUrl = string.Empty },
                    Android = new MobileAppConfigPlatformVersionOptions { StoreUrl = string.Empty },
                },
            }));
        var model = new PublicWebLandingPageModel("https://moviecaveapp.com/", "https://moviecaveapp.com/app", [], []);

        var html = renderer.RenderLanding(model, "en");

        Assert.DoesNotContain("apple-itunes-app", html, StringComparison.Ordinal);
        Assert.DoesNotContain("apps.apple.com", html, StringComparison.Ordinal);
        Assert.DoesNotContain("play.google.com", html, StringComparison.Ordinal);
    }
}
