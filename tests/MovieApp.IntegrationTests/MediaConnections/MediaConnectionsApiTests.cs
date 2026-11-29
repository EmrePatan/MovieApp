using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Contracts.MediaConnections;
using MovieApp.Contracts.WatchHistory;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.MediaConnections;

[CollectionDefinition("MediaConnectionsApi")]
public sealed class MediaConnectionsApiTestsFixture : ICollectionFixture<MediaConnectionsApiFixture>;

[Collection("MediaConnectionsApi")]
public sealed class MediaConnectionsApiTests(MediaConnectionsApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task ConnectRotateDisconnectPlexWebhookLifecycle()
    {
        await MediaConnectionsApiFixture.ResetAsync();
        var token = await RegisterAndGetTokenAsync("plex-lifecycle");

        var connectResponse = await SendAuthorizedPostAsync("/api/connections/plex", token);
        Assert.Equal(HttpStatusCode.OK, connectResponse.StatusCode);
        var credentials = await connectResponse.Content.ReadFromJsonAsync<MediaConnectionCredentialsResponse>();
        Assert.NotNull(credentials);
        Assert.Equal("plex", credentials.Provider);
        Assert.False(string.IsNullOrWhiteSpace(credentials.WebhookToken));
        Assert.Contains(credentials.WebhookToken, credentials.WebhookUrl, StringComparison.Ordinal);
        Assert.StartsWith("https://api.test.moviecave.local/api/webhooks/plex/", credentials.WebhookUrl);

        var listResponse = await SendAuthorizedGetAsync("/api/connections", token);
        var list = await listResponse.Content.ReadFromJsonAsync<MediaConnectionListResponse>();
        Assert.NotNull(list);
        Assert.Single(list.Items);
        Assert.Equal("plex", list.Items[0].Provider);

        var rotateResponse = await SendAuthorizedPostAsync("/api/connections/plex/rotate", token);
        var rotated = await rotateResponse.Content.ReadFromJsonAsync<MediaConnectionCredentialsResponse>();
        Assert.NotNull(rotated);
        Assert.NotEqual(credentials.WebhookToken, rotated.WebhookToken);

        var oldWebhook = await PostPlexWebhookAsync(
            credentials.WebhookToken,
            ScrobbleJson("movie", "tmdb://1"));
        Assert.Equal(HttpStatusCode.NotFound, oldWebhook.StatusCode);

        var disconnectResponse = await SendAuthorizedDeleteAsync("/api/connections/plex", token);
        Assert.Equal(HttpStatusCode.NoContent, disconnectResponse.StatusCode);

        var listAfter = await SendAuthorizedGetAsync("/api/connections", token);
        var empty = await listAfter.Content.ReadFromJsonAsync<MediaConnectionListResponse>();
        Assert.NotNull(empty);
        Assert.Empty(empty.Items);
    }

    [Fact]
    public async Task PlexWebhookScrobbleMarksMovieWatched()
    {
        await MediaConnectionsApiFixture.ResetAsync();
        var token = await RegisterAndGetTokenAsync("plex-scrobble-movie");
        const int tmdbId = 603;
        var movieId = await SeedCatalogMovieAsync(tmdbId, "tt0133093", "The Matrix");

        var connectResponse = await SendAuthorizedPostAsync("/api/connections/plex", token);
        var credentials = await connectResponse.Content.ReadFromJsonAsync<MediaConnectionCredentialsResponse>();
        Assert.NotNull(credentials);

        var webhookResponse = await PostPlexWebhookAsync(
            credentials.WebhookToken,
            ScrobbleJson("movie", $"tmdb://{tmdbId}"));
        Assert.Equal(HttpStatusCode.NoContent, webhookResponse.StatusCode);

        var statusResponse = await SendAuthorizedGetAsync($"/api/watch-history/movies/{movieId}/me", token);
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var status = await statusResponse.Content.ReadFromJsonAsync<MovieWatchStatusResponse>();
        Assert.NotNull(status);
        Assert.True(status.IsWatched);
    }

    [Fact]
    public async Task PlexWebhookIgnoresPlayEventAndBadPayload()
    {
        await MediaConnectionsApiFixture.ResetAsync();
        var token = await RegisterAndGetTokenAsync("plex-ignore");
        const int tmdbId = 550;
        var movieId = await SeedCatalogMovieAsync(tmdbId, "tt0137523", "Fight Club");

        var connectResponse = await SendAuthorizedPostAsync("/api/connections/plex", token);
        var credentials = await connectResponse.Content.ReadFromJsonAsync<MediaConnectionCredentialsResponse>();
        Assert.NotNull(credentials);

        var playResponse = await PostPlexWebhookAsync(
            credentials.WebhookToken,
            "{\"event\":\"media.play\",\"Metadata\":{\"type\":\"movie\",\"Guid\":[{\"id\":\"tmdb://" + tmdbId + "\"}]}}");
        Assert.Equal(HttpStatusCode.NoContent, playResponse.StatusCode);

        var badJson = await PostPlexWebhookAsync(credentials.WebhookToken, "{broken");
        Assert.Equal(HttpStatusCode.NoContent, badJson.StatusCode);

        var statusResponse = await SendAuthorizedGetAsync($"/api/watch-history/movies/{movieId}/me", token);
        var status = await statusResponse.Content.ReadFromJsonAsync<MovieWatchStatusResponse>();
        Assert.NotNull(status);
        Assert.False(status.IsWatched);
    }

    [Fact]
    public async Task PlexWebhookUnknownTokenReturns404()
    {
        await MediaConnectionsApiFixture.ResetAsync();

        var response = await PostPlexWebhookAsync(
            "definitely-not-a-real-token",
            ScrobbleJson("movie", "tmdb://603"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<string> RegisterAndGetTokenAsync(string prefix) =>
        AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            $"{prefix}-{Guid.NewGuid():N}@example.com");

    private async Task<Guid> SeedCatalogMovieAsync(int tmdbId, string imdbId, string title)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var movieId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        context.Movies.Add(new Movie
        {
            Id = movieId,
            TmdbId = tmdbId,
            ImdbId = imdbId,
            Title = title,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        await context.SaveChangesAsync();
        return movieId;
    }

    private static string ScrobbleJson(string type, string guid) =>
        "{\"event\":\"media.scrobble\",\"Metadata\":{\"type\":\"" + type + "\",\"Guid\":[{\"id\":\"" + guid + "\"}]}}";

    private async Task<HttpResponseMessage> PostPlexWebhookAsync(string webhookToken, string payloadJson)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(payloadJson, Encoding.UTF8, "application/json"), "payload");
        return await _client.PostAsync($"/api/webhooks/plex/{webhookToken}", content);
    }

    private Task<HttpResponseMessage> SendAuthorizedGetAsync(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAuthorizedPostAsync(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAuthorizedDeleteAsync(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }
}
