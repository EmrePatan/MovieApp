using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Contracts.Movies;
using MovieApp.Contracts.TvShows;
using MovieApp.IntegrationTests.MovieSearch;

namespace MovieApp.IntegrationTests.CatalogShare;

[Collection("MovieSearchApi")]
public sealed class CatalogSharePublicPageApiTests(MovieSearchApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    // Old GUID links answer 301 to an absolute canonical URL on the public host, so redirects are followed by hand.
    private readonly HttpClient _noRedirectClient = fixture.Factory.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Requests a GUID URL, checks the 301, then loads the readable canonical page it points to.</summary>
    private async Task<(HttpResponseMessage Page, string CanonicalUrl)> GetCanonicalPageAsync(string guidPath)
    {
        var redirect = await _noRedirectClient.GetAsync(guidPath);
        Assert.Equal(HttpStatusCode.MovedPermanently, redirect.StatusCode);
        var canonicalUrl = redirect.Headers.Location?.ToString();
        Assert.NotNull(canonicalUrl);
        var page = await _client.GetAsync(new Uri(canonicalUrl).PathAndQuery);
        return (page, canonicalUrl);
    }

    [Fact]
    public async Task GetHomeReturnsHtmlWithCanonicalAndTrendingLinks()
    {
        await fixture.ResetAsync();
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("rel=\"canonical\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://moviecaveapp.test/", html, StringComparison.Ordinal);
        Assert.Contains("og:title", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/movies", html, StringComparison.Ordinal);
        Assert.Contains("/tv", html, StringComparison.Ordinal);
        Assert.Contains("class=\"cta\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMoviesListingReturnsHtmlWithMovieLinks()
    {
        await fixture.ResetAsync();
        _ = await SeedMovieIdAsync();
        var response = await _client.GetAsync("/movies");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("rel=\"canonical\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://moviecaveapp.test/movies", html, StringComparison.Ordinal);
        Assert.Contains("/movie/", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTvListingReturnsHtmlWithTvLinks()
    {
        await fixture.ResetAsync();
        _ = await SeedTvIdAsync();
        var response = await _client.GetAsync("/tv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("https://moviecaveapp.test/tv", html, StringComparison.Ordinal);
        Assert.Contains("/tv/", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMovieReturnsHtmlWithTitleAndOpenGraph()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();
        var (response, _) = await GetCanonicalPageAsync($"/movie/{movieId:D}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("og:title", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("og:image", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Movie Cave", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTvReturnsHtmlWithTitleAndOpenGraph()
    {
        await fixture.ResetAsync();
        var tvId = await SeedTvIdAsync();
        var (response, _) = await GetCanonicalPageAsync($"/tv/{tvId:D}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("og:title", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("og:description", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"@type\":\"TVSeries\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMovieByGuidRedirectsPermanentlyToReadableUrlKeepingQuery()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();

        var response = await _noRedirectClient.GetAsync($"/movie/{movieId:D}?utm_source=share");

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);
        Assert.StartsWith("https://moviecaveapp.test/movie/", location, StringComparison.Ordinal);
        Assert.EndsWith($"-{CatalogPathSegment.EncodeId(movieId)}?utm_source=share", location, StringComparison.Ordinal);
        Assert.DoesNotContain(movieId.ToString("D"), location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMovieWithWrongSlugRedirectsToCanonicalAndCanonicalServesPage()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();
        var wrong = await _noRedirectClient.GetAsync($"/movie/wrong-title-1999-{CatalogPathSegment.EncodeId(movieId)}");
        Assert.Equal(HttpStatusCode.MovedPermanently, wrong.StatusCode);
        var canonical = wrong.Headers.Location!.ToString();

        var page = await _noRedirectClient.GetAsync(new Uri(canonical).PathAndQuery);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains($"<link rel=\"canonical\" href=\"{canonical}\" />", html, StringComparison.Ordinal);
        Assert.Contains("<script type=\"application/ld+json\">", html, StringComparison.Ordinal);
        Assert.Contains("\"@type\":\"Movie\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("hreflang", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMovieWithUnknownEncodedIdReturnsNotFound()
    {
        var response = await _noRedirectClient.GetAsync($"/movie/some-title-2020-{CatalogPathSegment.EncodeId(Guid.NewGuid())}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/movie/not-an-id")]
    [InlineData("/tv/12345")]
    [InlineData("/movie/%E2%9C%93%E2%9C%93")]
    public async Task GetCatalogPageWithMalformedSegmentReturnsSafeNotFound(string path)
    {
        var response = await _noRedirectClient.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMoviePageCarriesStoreButtonsSmartBannerAndMovieCampaign()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();
        var (response, canonicalUrl) = await GetCanonicalPageAsync($"/movie/{movieId:D}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(
            $"<meta name=\"apple-itunes-app\" content=\"app-id=6814454427, app-argument={canonicalUrl}\" />",
            html,
            StringComparison.Ordinal);
        Assert.Contains("https://apps.apple.com/app/id6814454427?mt=8&amp;ct=web_movie", html, StringComparison.Ordinal);
        Assert.Contains("play.google.com/store/apps/details?id=com.movieapp.mobile&amp;referrer=", html, StringComparison.Ordinal);
        Assert.Contains("utm_campaign%3Dweb_movie", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSitemapListsHomeMoviesAndSeriesOnly()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();
        var tvId = await SeedTvIdAsync();
        var response = await _client.GetAsync("/sitemap.xml");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        var xml = await response.Content.ReadAsStringAsync();
        Assert.Contains("<loc>https://moviecaveapp.test/</loc>", xml, StringComparison.Ordinal);
        // The sitemap must list exactly the URL the page declares as canonical (same slug, same year).
        var (_, movieCanonical) = await GetCanonicalPageAsync($"/movie/{movieId:D}");
        var (_, tvCanonical) = await GetCanonicalPageAsync($"/tv/{tvId:D}");
        Assert.Contains($"<loc>{movieCanonical}</loc>", xml, StringComparison.Ordinal);
        Assert.Contains($"<loc>{tvCanonical}</loc>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain(movieId.ToString("D"), xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/u/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/watch/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/watchlist/", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMovieInvalidIdReturnsSafeNotFoundHtml()
    {
        var response = await _client.GetAsync($"/movie/{Guid.Empty:D}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AppleAppSiteAssociationReturnsJson()
    {
        var response = await _client.GetAsync("/.well-known/apple-app-site-association");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("applinks", out _));
    }

    [Fact]
    public async Task AssetLinksReturnsJsonArray()
    {
        var response = await _client.GetAsync("/.well-known/assetlinks.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
    }

    private async Task<Guid> SeedMovieIdAsync()
    {
        var response = await _client.GetAsync("/api/movies/search?q=Interstellar");
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<MovieSearchResponse>();
        Assert.NotNull(payload);
        Assert.NotEmpty(payload.Items);
        return payload.Items[0].Id;
    }

    private async Task<Guid> SeedTvIdAsync()
    {
        var response = await _client.GetAsync("/api/tvshows/search?q=breaking");
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<TvShowSearchResponse>();
        Assert.NotNull(payload);
        Assert.NotEmpty(payload.Items);
        return payload.Items[0].Id;
    }
}
