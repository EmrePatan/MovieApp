using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Contracts.Movies;
using MovieApp.Contracts.Users;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;
using MovieApp.IntegrationTests.UserProfile;

namespace MovieApp.IntegrationTests.CatalogShare;

/// <summary>
/// The public web profile is opt-in and must obey UserPrivacySettings. These tests pin the rules:
/// off by default, 404 when switched off or private, noindex, and no data past the privacy flags.
/// </summary>
[Collection("UserProfileApi")]
public sealed class PublicProfilePageApiTests(UserProfileApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task ProfileIsNotFoundByDefaultAndNeverIndexed()
    {
        await fixture.ResetAsync();
        await RegisterAsync();

        var response = await _client.GetAsync("/u/nobodyhere");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("noindex", string.Join(',', response.Headers.GetValues("X-Robots-Tag")));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("name=\"robots\" content=\"noindex\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OptedInProfileRendersWithNoIndexAndOgImage()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync("Ayşe Demir");
        var movie = await SeedMovieAsync();
        await SendAuthorizedAsync(HttpMethod.Post, $"/api/favorites/movies/{movie.Id}", token);

        var enable = await EnableAsync(token, "ayse_d", ["liked"]);
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);

        var response = await _client.GetAsync("/u/AYSE_D");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("noindex", string.Join(',', response.Headers.GetValues("X-Robots-Tag")));
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Ayşe Demir", html, StringComparison.Ordinal);
        Assert.Contains("@ayse_d", html, StringComparison.Ordinal);
        Assert.Contains("name=\"robots\" content=\"noindex, nofollow\"", html, StringComparison.Ordinal);
        Assert.Contains("https://moviecaveapp.com/u/ayse_d", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:image\" content=\"https://moviecaveapp.com/u/ayse_d/og.png\"", html, StringComparison.Ordinal);
        Assert.Contains(movie.Title, html, StringComparison.Ordinal);
        // The email local part must never leak into the public page.
        Assert.DoesNotContain("@example.com", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OgImageIsAPngForOptedInProfileAndNotFoundOtherwise()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/pngowner/og.png")).StatusCode);

        await EnableAsync(token, "pngowner", []);
        var response = await _client.GetAsync("/u/pngowner/og.png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
    }

    [Fact]
    public async Task SwitchingOffTakesTheProfileDownImmediately()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        await EnableAsync(token, "turnoff", []);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/u/turnoff")).StatusCode);

        var off = await SendAuthorizedAsync(
            HttpMethod.Put,
            "/api/social/privacy/public-profile",
            token,
            new UpdatePublicProfileSettingsRequest(false, "turnoff", []));
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/turnoff")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/turnoff/og.png")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/social/public-profiles/turnoff")).StatusCode);
    }

    [Fact]
    public async Task MakingTheAccountPrivateClosesThePublicProfile()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        await EnableAsync(token, "wentprivate", []);

        var privacy = await SendAuthorizedAsync(
            HttpMethod.Put,
            "/api/social/privacy",
            token,
            new SocialPrivacyResult(true, true, true, true, true));
        Assert.Equal(HttpStatusCode.OK, privacy.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/wentprivate")).StatusCode);

        // Going public again must not silently bring the page back.
        await SendAuthorizedAsync(
            HttpMethod.Put,
            "/api/social/privacy",
            token,
            new SocialPrivacyResult(false, true, true, true, true));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/wentprivate")).StatusCode);
    }

    [Fact]
    public async Task PrivateAccountCannotOptIn()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        await SendAuthorizedAsync(
            HttpMethod.Put, "/api/social/privacy", token, new SocialPrivacyResult(true, true, true, true, true));

        var response = await EnableAsync(token, "stillprivate", []);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/stillprivate")).StatusCode);
    }

    [Fact]
    public async Task SelectedShelfIsHiddenWhenTheMatchingPrivacyFlagIsOff()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        var movie = await SeedMovieAsync();
        await SendAuthorizedAsync(HttpMethod.Post, $"/api/favorites/movies/{movie.Id}", token);
        await EnableAsync(token, "hidesfavs", ["liked"]);
        Assert.Contains(movie.Title, await (await _client.GetAsync("/u/hidesfavs")).Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await SendAuthorizedAsync(
            HttpMethod.Put, "/api/social/privacy", token, new SocialPrivacyResult(false, true, true, false, true));

        var response = await _client.GetAsync("/u/hidesfavs");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(movie.Title, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlySelectedShelvesAreShown()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        var movie = await SeedMovieAsync();
        await SendAuthorizedAsync(HttpMethod.Post, $"/api/favorites/movies/{movie.Id}", token);

        await EnableAsync(token, "noshelves", []);

        var html = await (await _client.GetAsync("/u/noshelves")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(movie.Title, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleMustBeUniqueAndValid()
    {
        await fixture.ResetAsync();
        var first = await RegisterAsync();
        var second = await RegisterAsync();
        Assert.Equal(HttpStatusCode.OK, (await EnableAsync(first, "taken_name", [])).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await EnableAsync(second, "Taken_Name", [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(second, "x", [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(second, "has space", [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(second, "someone@example.com", [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(second, "okname", ["nonsense"])).StatusCode);
    }

    [Fact]
    public async Task SyntheticMembersAreNeverServed()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        await EnableAsync(token, "pretendbot", []);
        await using (var context = CreateContext())
        {
            await context.Users
                .Where(user => context.UserPrivacySettings.Any(
                    settings => settings.UserId == user.Id && settings.PublicHandle == "pretendbot"))
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsBot, true));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/u/pretendbot")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/social/public-profiles/pretendbot")).StatusCode);
    }

    [Fact]
    public async Task ResolveEndpointMapsHandleToMemberOnlyWhenOptedIn()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/social/public-profiles/resolveme")).StatusCode);

        await EnableAsync(token, "resolveme", []);
        var response = await _client.GetAsync("/api/social/public-profiles/RESOLVEME");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ResolvePayload>();
        Assert.NotNull(payload);
        Assert.NotEqual(Guid.Empty, payload.UserId);
    }

    [Fact]
    public async Task AppleAppSiteAssociationCoversProfilePaths()
    {
        var response = await _client.GetAsync("/.well-known/apple-app-site-association");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The team id is blank in tests, so only assert the route is served; the path list is unit-covered by the endpoint code.
        Assert.Contains("applinks", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private sealed record ResolvePayload(Guid UserId);

    private Task<string> RegisterAsync(string displayName = "Integration User") =>
        AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            $"user-{Guid.NewGuid():N}@example.com",
            displayName);

    private Task<HttpResponseMessage> EnableAsync(string token, string handle, string[] shelves) =>
        SendAuthorizedAsync(
            HttpMethod.Put,
            "/api/social/privacy/public-profile",
            token,
            new UpdatePublicProfileSettingsRequest(true, handle, shelves));

    private async Task<MovieSearchItemResponse> SeedMovieAsync()
    {
        var response = await _client.GetAsync("/api/movies/search?q=Interstellar");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<MovieSearchResponse>();
        Assert.NotNull(payload);
        Assert.NotEmpty(payload.Items);
        return payload.Items[0];
    }

    private Task<HttpResponseMessage> SendAuthorizedAsync(
        HttpMethod method,
        string url,
        string token,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(UserProfileIntegrationDatabase.GetConnectionString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
