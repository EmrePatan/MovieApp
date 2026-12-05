using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Contracts.DailyGuess;
using MovieApp.Contracts.Insights;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.DailyGuess;

[Collection("DailyGuessApi")]
public sealed class DailyGuessAccountApiTests(DailyGuessApiFixture fixture)
{
    private const string PlayerHeader = "X-Daily-Player";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NewKey() => "p" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task LinkWithoutAnAccountIsRejected()
    {
        await fixture.ResetAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/daily-guess/link");
        request.Headers.Add(PlayerHeader, NewKey());
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LinkClaimsTheKeysResultsOnceAndTheyCountTowardAchievementsAndStreaks()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        var key = NewKey();
        await WinAsync(key);

        var first = await LinkAsync(token, key);
        Assert.Equal(HttpStatusCode.OK, first.Response.StatusCode);
        Assert.Equal(1, first.Body!.Linked);

        var again = await LinkAsync(token, key);
        Assert.Equal(0, again.Body!.Linked);

        await using (var context = DailyGuessApiFixture.CreateContext())
        {
            var stored = await context.DailyPuzzleAttempts.SingleAsync();
            Assert.NotNull(stored.UserId);
        }

        var insights = await GetInsightsAsync(token);
        Assert.NotNull(insights.Streaks);
        Assert.Equal(1, insights.Streaks.DailyPuzzlesSolved);
        Assert.Equal(1, insights.Streaks.LongestDailyStreakDays);
        Assert.Equal(1, insights.Streaks.CurrentDailyStreakDays);
        Assert.Contains(insights.Achievements, item => item.Id == "daily-solved-1" && item.Achieved);
        Assert.DoesNotContain(insights.Achievements, item => item.Id == "daily-streak-3" && item.Achieved);
    }

    [Fact]
    public async Task AnotherAccountCannotTakeOverRowsAlreadyClaimed()
    {
        await fixture.ResetAsync();
        var owner = await RegisterAsync();
        var other = await RegisterAsync();
        var key = NewKey();
        await WinAsync(key);
        await LinkAsync(owner, key);

        var stolen = await LinkAsync(other, key);

        Assert.Equal(0, stolen.Body!.Linked);
        var insights = await GetInsightsAsync(other);
        Assert.Equal(0, insights.Streaks!.DailyPuzzlesSolved);
    }

    [Fact]
    public async Task AGameThatIsStillInProgressDoesNotCountAsAWin()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();
        var key = NewKey();
        await SkipAsync(key);

        await LinkAsync(token, key);

        var insights = await GetInsightsAsync(token);
        Assert.Equal(0, insights.Streaks!.DailyPuzzlesSolved);
    }

    [Fact]
    public async Task LinkWithAMalformedKeyIsRejected()
    {
        await fixture.ResetAsync();
        var token = await RegisterAsync();

        var result = await LinkAsync(token, "short");

        Assert.Equal(HttpStatusCode.BadRequest, result.Response.StatusCode);
    }

    private Task<string> RegisterAsync() =>
        AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            $"daily-{Guid.NewGuid():N}@example.test");

    private async Task<(HttpResponseMessage Response, DailyGuessLinkResponse? Body)> LinkAsync(string token, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/daily-guess/link");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(PlayerHeader, key);
        var response = await _client.SendAsync(request);
        var body = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<DailyGuessLinkResponse>() : null;
        return (response, body);
    }

    private async Task<InsightsV3Response> GetInsightsAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/insights/v3?timeZone=UTC");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<InsightsV3Response>())!;
    }

    private async Task WinAsync(string key)
    {
        using (var open = new HttpRequestMessage(HttpMethod.Get, $"/api/public/daily-guess?date={Today}"))
        {
            open.Headers.Add(PlayerHeader, key);
            (await _client.SendAsync(open)).EnsureSuccessStatusCode();
        }

        Guid answerId;
        await using (var context = DailyGuessApiFixture.CreateContext())
        {
            answerId = (await context.DailyPuzzles.SingleAsync()).MovieId;
        }

        using var guess = new HttpRequestMessage(HttpMethod.Post, "/api/public/daily-guess/guess")
        {
            Content = JsonContent.Create(new DailyGuessGuessRequest(Today, answerId)),
        };
        guess.Headers.Add(PlayerHeader, key);
        var response = await _client.SendAsync(guess);
        response.EnsureSuccessStatusCode();
        var state = await response.Content.ReadFromJsonAsync<DailyGuessStateResponse>();
        Assert.Equal("won", state!.Status);
    }

    private async Task SkipAsync(string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/daily-guess/skip")
        {
            Content = JsonContent.Create(new DailyGuessSkipRequest(Today)),
        };
        request.Headers.Add(PlayerHeader, key);
        (await _client.SendAsync(request)).EnsureSuccessStatusCode();
    }
}
