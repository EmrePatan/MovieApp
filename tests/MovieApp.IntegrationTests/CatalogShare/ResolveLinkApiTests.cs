using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Contracts.Catalog;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Providers;
using MovieApp.IntegrationTests.Auth;
using MovieApp.IntegrationTests.UserProfile;

namespace MovieApp.IntegrationTests.CatalogShare;

/// <summary>
/// POST api/catalog/resolve-link turns shared text into catalog titles. The fake provider knows IMDb
/// tt9000060 and the title "The Matrix" (TMDB 900060).
/// </summary>
[Collection("UserProfileApi")]
public sealed class ResolveLinkApiTests(UserProfileApiFixture fixture)
{
    private const string Endpoint = "/api/catalog/resolve-link";
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task SignedOutRequestIsUnauthorized()
    {
        var response = await _client.PostAsJsonAsync(Endpoint, new ResolveLinkRequest("https://www.imdb.com/title/tt9000060/"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ImdbLinkImportsTheTitleOnceEvenWhenSharedTwice()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        var first = await ResolveAsync(token, "The Matrix (1999) - IMDb https://m.imdb.com/title/tt9000060/?ref_=ext_shr");
        var second = await ResolveAsync(token, "https://www.imdb.com/title/tt9000060/");

        Assert.Equal("matched", first.Status);
        Assert.Equal("imdb", first.Source);
        var candidate = Assert.Single(first.Candidates);
        Assert.Equal(("movie", "The Matrix", "exact"), (candidate.Kind, candidate.Title, candidate.Confidence));
        Assert.Equal(candidate.Id, Assert.Single(second.Candidates).Id);

        await using var context = CreateContext();
        Assert.Equal(1, await context.Movies.CountAsync(movie => movie.TmdbId == FakeMovieDataProvider.MatrixTmdbId));
        Assert.True(await context.Movies.AnyAsync(movie => movie.Id == candidate.Id));
    }

    [Fact]
    public async Task PlainTitleAndOwnLinkResolveToTheSameTitle()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        var byImdb = await ResolveAsync(token, "https://www.imdb.com/title/tt9000060/");
        var match = Assert.Single(byImdb.Candidates);
        // The fake provider only finds "matrix" by substring, so the title is a candidate to confirm.
        var byTitle = await ResolveAsync(token, "Matrix (1999)");
        var ownLink = $"https://moviecaveapp.com/movie/{CatalogPathSegment.Build(match.Title, match.Year, match.Id)}";
        var byOwnLink = await ResolveAsync(token, $"Watch this: {ownLink}");

        Assert.Equal(("candidates", "text", "low"), (byTitle.Status, byTitle.Source, Assert.Single(byTitle.Candidates).Confidence));
        Assert.Equal("Matrix", byTitle.Query);
        Assert.Equal(match.Id, byTitle.Candidates[0].Id);
        Assert.Equal(("catalog", "exact"), (byOwnLink.Source, Assert.Single(byOwnLink.Candidates).Confidence));
        Assert.Equal(match.Id, byOwnLink.Candidates[0].Id);
    }

    [Fact]
    public async Task UnreadableAndUnknownInputsSayWhy()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        var shortLink = await ResolveAsync(token, "https://boxd.it/hTha");
        var unknownOwn = await ResolveAsync(token, $"https://moviecaveapp.com/movie/{Guid.NewGuid():D}");

        Assert.Equal(("unsupported", null, 0), (shortLink.Status, shortLink.Source, shortLink.Candidates.Count));
        Assert.Equal(("notFound", "catalog"), (unknownOwn.Status, unknownOwn.Source));
    }

    [Fact]
    public async Task EmptyOrMissingTextIsABadRequest()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(token, new ResolveLinkRequest("   "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(token, new ResolveLinkRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRawAsync(token, "{not json")).StatusCode);
    }

    [Fact]
    public void EndpointCapsTheRequestBodyAtTwoKilobytes()
    {
        // The in-memory test server does not enforce Kestrel's body limit, so pin the attribute itself.
        var method = typeof(MovieApp.Api.Controllers.CatalogLinkController).GetMethod("ResolveLink")!;
        var limit = (Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute)Attribute.GetCustomAttribute(
            method, typeof(Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute))!;

        Assert.NotNull(limit);
        var bytes = (long?)typeof(Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute)
            .GetField("_bytes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(limit);
        Assert.Equal(2048L, bytes);
        Assert.NotNull(Attribute.GetCustomAttribute(method, typeof(Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(
            typeof(MovieApp.Api.Controllers.CatalogLinkController), typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute)));
    }

    [Fact]
    public async Task TextOverTheLimitInsideTwoKilobytesIsABadRequest()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        var response = await SendAsync(token, new ResolveLinkRequest(new string('a', 1500)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ResolveIsRateLimitedPerAccount()
    {
        await fixture.ResetAsync();
        using var limited = fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ShareIntake:RateLimit:ResolvePermitLimit"] = "2",
                    ["ShareIntake:RateLimit:ResolveWindowMinutes"] = "1",
                })));
        using var client = limited.CreateClient();
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, limited.Services, $"user-{Guid.NewGuid():N}@example.com", "Rate Limited");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(token, new ResolveLinkRequest("https://boxd.it/x"), client)).StatusCode);
        }

        var blocked = await SendAsync(token, new ResolveLinkRequest("https://boxd.it/x"), client);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
    }

    private async Task<ResolveLinkResponse> ResolveAsync(string token, string text)
    {
        var response = await SendAsync(token, new ResolveLinkRequest(text));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ResolveLinkResponse>();
        Assert.NotNull(payload);
        return payload;
    }

    private Task<HttpResponseMessage> SendAsync(string token, ResolveLinkRequest body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client ?? _client).SendAsync(request);
    }

    private Task<HttpResponseMessage> SendRawAsync(string token, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<string> RegisterAsync() =>
        AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            $"user-{Guid.NewGuid():N}@example.com",
            "Share Intake");

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(UserProfileIntegrationDatabase.GetConnectionString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
