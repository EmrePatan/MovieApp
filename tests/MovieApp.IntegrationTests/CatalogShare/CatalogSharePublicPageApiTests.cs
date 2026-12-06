using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MovieApp.Contracts.Movies;
using MovieApp.Contracts.TvShows;
using MovieApp.IntegrationTests.MovieSearch;

namespace MovieApp.IntegrationTests.CatalogShare;

[Collection("MovieSearchApi")]
public sealed class CatalogSharePublicPageApiTests(MovieSearchApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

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
        var response = await _client.GetAsync($"/movie/{movieId:D}");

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
        var response = await _client.GetAsync($"/tv/{tvId:D}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("og:title", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("og:description", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMoviePageCarriesStoreButtonsSmartBannerAndMovieCampaign()
    {
        await fixture.ResetAsync();
        var movieId = await SeedMovieIdAsync();
        var response = await _client.GetAsync($"/movie/{movieId:D}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(
            $"<meta name=\"apple-itunes-app\" content=\"app-id=6814454427, app-argument=https://moviecaveapp.test/movie/{movieId:D}\" />",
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
        Assert.Contains($"<loc>https://moviecaveapp.test/movie/{movieId:D}</loc>", xml, StringComparison.Ordinal);
        Assert.Contains($"<loc>https://moviecaveapp.test/tv/{tvId:D}</loc>", xml, StringComparison.Ordinal);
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
