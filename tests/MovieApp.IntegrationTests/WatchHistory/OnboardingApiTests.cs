using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Onboarding;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchHistory;

[Collection("WatchHistoryApi")]
public sealed class OnboardingApiTests(WatchHistoryApiFixture fixture)
{
    private const string Path = "/api/onboarding";
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task NewEmptyAccountIsEligibleUntilFinished()
    {
        await fixture.ResetAsync();
        var (token, _) = await RegisterAsync("onboarding-new");

        var initial = await SendAsync(token, HttpMethod.Get, Path);
        Assert.True(initial.Eligible);
        Assert.Null(initial.StartedAtUtc);

        var started = await SendAsync(token, HttpMethod.Post, $"{Path}/start");
        Assert.True(started.Eligible);
        Assert.NotNull(started.StartedAtUtc);

        var finished = await SendAsync(token, HttpMethod.Post, $"{Path}/finish");
        Assert.False(finished.Eligible);
        Assert.NotNull(finished.FinishedAtUtc);

        // The state lives on the account, so a new session (reinstall, sign-in elsewhere) sees it too.
        Assert.False((await SendAsync(token, HttpMethod.Get, Path)).Eligible);
    }

    [Fact]
    public async Task RepeatedCallsKeepTheFirstTimes()
    {
        await fixture.ResetAsync();
        var (token, _) = await RegisterAsync("onboarding-repeat");

        var firstStart = await SendAsync(token, HttpMethod.Post, $"{Path}/start");
        var concurrentStarts = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => SendAsync(token, HttpMethod.Post, $"{Path}/start")));
        Assert.All(concurrentStarts, state => Assert.Equal(firstStart.StartedAtUtc, state.StartedAtUtc));

        var firstFinish = await SendAsync(token, HttpMethod.Post, $"{Path}/finish");
        var secondFinish = await SendAsync(token, HttpMethod.Post, $"{Path}/finish");
        Assert.Equal(firstFinish.FinishedAtUtc, secondFinish.FinishedAtUtc);
        Assert.Equal(firstStart.StartedAtUtc, secondFinish.StartedAtUtc);
    }

    [Fact]
    public async Task AccountWithLibraryIsNotEligibleUnlessTheFlowAlreadyStarted()
    {
        await fixture.ResetAsync();
        var (token, email) = await RegisterAsync("onboarding-library");
        await AddRatingAsync(email);

        Assert.False((await SendAsync(token, HttpMethod.Get, Path)).Eligible);

        // Ratings made inside the flow must not hide a flow left half-way.
        var (resumedToken, resumedEmail) = await RegisterAsync("onboarding-resume");
        await SendAsync(resumedToken, HttpMethod.Post, $"{Path}/start");
        await AddRatingAsync(resumedEmail);
        Assert.True((await SendAsync(resumedToken, HttpMethod.Get, Path)).Eligible);
    }

    [Fact]
    public async Task PendingImportMakesAccountNotEligible()
    {
        await fixture.ResetAsync();
        var (token, email) = await RegisterAsync("onboarding-import");
        await WithDbAsync(async db =>
        {
            var userId = await UserIdAsync(db, email);
            db.LibraryImportJobs.Add(new LibraryImportJob
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Status = LibraryImportJobStatus.Matching,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        });

        Assert.False((await SendAsync(token, HttpMethod.Get, Path)).Eligible);
    }

    [Fact]
    public async Task OldAccountIsNotEligible()
    {
        await fixture.ResetAsync();
        var (token, email) = await RegisterAsync("onboarding-old");
        await WithDbAsync(db => db.Users
            .Where(user => user.Email == email)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.CreatedAt, DateTime.UtcNow.AddDays(-8))));

        Assert.False((await SendAsync(token, HttpMethod.Get, Path)).Eligible);
    }

    [Fact]
    public async Task AnonymousRequestsAreRejected()
    {
        await fixture.ResetAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsync($"{Path}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsync($"{Path}/finish", null)).StatusCode);
    }

    private async Task<(string Token, string Email)> RegisterAsync(string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            _client,
            fixture.Factory.Services,
            email);
        return (token, email);
    }

    private async Task<OnboardingStateResult> SendAsync(string token, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<OnboardingStateResult>();
        Assert.NotNull(payload);
        return payload;
    }

    private Task AddRatingAsync(string email) => WithDbAsync(async db =>
    {
        var userId = await UserIdAsync(db, email);
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            TmdbId = Random.Shared.Next(800_000, 900_000),
            Title = "Onboarding rating",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.Movies.Add(movie);
        db.Ratings.Add(new Rating
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movie.Id,
            Score = 8,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    });

    private static Task<Guid> UserIdAsync(ApplicationDbContext db, string email) =>
        db.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();

    private async Task WithDbAsync(Func<ApplicationDbContext, Task> action)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }
}
