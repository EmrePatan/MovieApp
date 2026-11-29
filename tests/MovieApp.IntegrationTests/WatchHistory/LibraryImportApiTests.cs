using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Contracts.LibraryImports;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Providers;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.WatchHistory;

// The Testing environment runs queued import work before the request returns.
[Collection("WatchHistoryApi")]
public sealed class LibraryImportApiTests(WatchHistoryApiFixture fixture)
{
    private const string Jobs = "/api/library-import/jobs";

    private const string RatingsHeader =
        "Const,Your Rating,Date Rated,Title,Original Title,URL,Title Type,IMDb Rating,Runtime (mins),Year,Genres,Num Votes,Release Date,Directors";

    private const string MatrixRating =
        "tt9000060,9,2020-03-14,The Matrix,The Matrix,u,Movie,8.7,136,1999,Action,1,1999-03-31,x";

    private const string UnknownRating =
        "tt9999999,5,2020-03-14,Nothing,Nothing,u,Movie,5,90,2001,Drama,1,2001-01-01,x";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task ImportPreviewsWithoutWritingThenImportsOnceOnConfirmation()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import");

        var started = await StartAsync("ratings.csv", RatingsHeader, MatrixRating, UnknownRating);

        Assert.Equal("awaitingConfirmation", started.Status);
        Assert.Equal(1, started.Ready);
        Assert.Equal(1, started.NotFound);
        var missing = Assert.Single(started.NotFoundRows);
        Assert.Equal("Nothing", missing.Title);
        Assert.NotEqual(Guid.Empty, missing.Id);
        Assert.Equal(0, await CountAsync(db => db.WatchedMovies.CountAsync()));
        Assert.Equal(0, await CountAsync(db => db.Ratings.CountAsync()));

        var finished = await PostAsync($"{Jobs}/{started.Id}/confirm");
        var confirmedAgain = await PostAsync($"{Jobs}/{started.Id}/confirm");

        Assert.Equal("completed", finished.Status);
        Assert.Equal(1, finished.Imported);
        Assert.Equal(1, finished.AddedWatched);
        Assert.Equal(1, finished.AddedRatings);
        Assert.Equal(1, finished.NotFound);
        Assert.Equal("completed", confirmedAgain.Status);

        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var watched = await context.WatchedMovies.SingleAsync();
        Assert.Equal(new DateTime(2020, 3, 14, 12, 0, 0, DateTimeKind.Utc), watched.WatchedAt);
        Assert.Equal(WatchDatePrecision.Day, watched.WatchedAtPrecision);
        Assert.Equal(9, (await context.Ratings.SingleAsync()).Score);
        Assert.Equal(0, await context.SocialActivities.CountAsync());
    }

    [Fact]
    public async Task ANewImportReplacesTheFinishedOneAndAddsNothingTwice()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-again");
        var first = await StartAsync("ratings.csv", RatingsHeader, MatrixRating);
        await PostAsync($"{Jobs}/{first.Id}/confirm");

        var second = await StartAsync("ratings.csv", RatingsHeader, MatrixRating);
        var finished = await PostAsync($"{Jobs}/{second.Id}/confirm");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(1, finished.AlreadyInLibrary);
        Assert.Equal(0, finished.Imported);
        Assert.Equal(1, await CountAsync(db => db.LibraryImportJobs.CountAsync()));
    }

    [Fact]
    public async Task OneUserCannotSeeOrChangeAnothersImport()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-owner");
        var job = await StartAsync("ratings.csv", RatingsHeader, MatrixRating);

        var stranger = fixture.Factory.CreateClient();
        await AuthenticateAsync(stranger, "library-import-stranger");
        var seen = await stranger.GetFromJsonAsync<CurrentImportJobResponse>($"{Jobs}/current");
        var confirm = await stranger.PostAsync($"{Jobs}/{job.Id}/confirm", null);
        var delete = await stranger.DeleteAsync($"{Jobs}/{job.Id}");

        Assert.Null(seen!.Job);
        Assert.Equal(HttpStatusCode.NotFound, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal(0, await CountAsync(db => db.WatchedMovies.CountAsync()));
    }

    [Fact]
    public async Task DeletingAJobRemovesItsRowsAndKeepsTheLibrary()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-delete");
        var job = await StartAsync("ratings.csv", RatingsHeader, MatrixRating);
        await PostAsync($"{Jobs}/{job.Id}/confirm");

        var response = await _client.DeleteAsync($"{Jobs}/{job.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await CountAsync(db => db.LibraryImportRows.CountAsync()));
        Assert.Equal(1, await CountAsync(db => db.WatchedMovies.CountAsync()));
        Assert.Null((await _client.GetFromJsonAsync<CurrentImportJobResponse>($"{Jobs}/current"))!.Job);
    }

    [Fact]
    public async Task MoreRowsThanOneChunkAreAllProcessed()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-chunks");
        var rows = Enumerable.Range(0, 123).Select(index => $"Unknown Film {index},\"1/1/20\"").ToArray();

        var job = await StartAsync("NetflixViewingHistory.csv", ["Title,Date", .. rows]);

        Assert.Equal("awaitingConfirmation", job.Status);
        Assert.Equal(123, job.Processed);
        Assert.Equal(123, job.NotFound);
        Assert.Equal(100, job.NotFoundRows.Count);
    }

    [Fact]
    public async Task WatchlistRowsLandInOneNamedList()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-list");

        var job = await StartAsync("watchlist.csv", WatchlistLines());
        var finished = await PostAsync($"{Jobs}/{job.Id}/confirm");

        Assert.Equal(1, finished.AddedToWatchlist);
        Assert.Equal(1, await CountAsync(db => db.Watchlists.CountAsync(list => list.Name == "IMDb Watchlist")));
    }

    [Fact]
    public async Task SummaryOnlyCatalogRowIsCompletedByTheImport()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-stub");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.Movies.Add(new Movie
            {
                Id = Guid.NewGuid(),
                TmdbId = 900060,
                Title = "The Matrix",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            });
            await context.SaveChangesAsync();
        }

        var job = await StartAsync("ratings.csv", RatingsHeader, MatrixRating);
        await PostAsync($"{Jobs}/{job.Id}/confirm");

        using var verify = fixture.Factory.Services.CreateScope();
        var movie = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Movies.SingleAsync();
        Assert.Equal(136, movie.RuntimeMinutes);
    }

    [Fact]
    public async Task ImportingOneEpisodeStoresEverySeasonSoTheShowStaysInProgress()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-seasons");

        var job = await StartAsync(
            "NetflixViewingHistory.csv", "Title,Date", "\"Breaking Bad: Season 1: Episode 1\",\"1/2/20\"");
        var finished = await PostAsync($"{Jobs}/{job.Id}/confirm");

        Assert.Equal(1, finished.Imported);
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seasons = await context.Seasons
            .Where(season => season.SeasonNumber >= 1 && season.EpisodeCount != 0)
            .Select(season => new { season.SeasonNumber, Stored = season.Episodes.Count })
            .ToListAsync();
        Assert.True(seasons.Count > 1, "The fake show needs several seasons for this test to mean anything.");
        Assert.All(seasons, season => Assert.True(season.Stored > 0, $"Season {season.SeasonNumber} is empty."));
    }

    [Fact]
    public async Task ConfirmCanExcludeMatchedRowsAndRematchIsUsedOnImport()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-exclude");

        var started = await StartAsync("ratings.csv", RatingsHeader, MatrixRating, UnknownRating);
        Assert.Equal(1, started.Ready);
        var ready = Assert.Single(started.ReadyRows);
        Assert.Equal("The Matrix", ready.MatchTitle);

        var excluded = await _client.PostAsJsonAsync(
            $"{Jobs}/{started.Id}/confirm",
            new ConfirmImportRequest([ready.Id]));
        Assert.True(excluded.IsSuccessStatusCode, await excluded.Content.ReadAsStringAsync());
        var finished = (await excluded.Content.ReadFromJsonAsync<ImportJobResponse>())!;

        Assert.Equal("completed", finished.Status);
        Assert.Equal(1, finished.Rejected);
        Assert.Equal(0, finished.Imported);
        Assert.Equal(0, await CountAsync(db => db.WatchedMovies.CountAsync()));
    }

    [Fact]
    public async Task NotFoundRowCanBeMatchedManuallyBeforeConfirm()
    {
        await fixture.ResetAsync();
        await AuthenticateAsync(_client, "library-import-rematch");

        var started = await StartAsync("ratings.csv", RatingsHeader, UnknownRating);
        Assert.Equal(0, started.Ready);
        Assert.Equal(1, started.NotFound);
        var rowId = Assert.Single(started.NotFoundRows).Id;

        var rematched = await _client.PostAsJsonAsync(
            $"{Jobs}/{started.Id}/rows/{rowId}/match",
            new UpdateImportRowMatchRequest(
                "movie",
                FakeMovieDataProvider.MatrixExternalId,
                "The Matrix",
                1999));
        Assert.True(rematched.IsSuccessStatusCode, await rematched.Content.ReadAsStringAsync());
        var preview = (await rematched.Content.ReadFromJsonAsync<ImportJobResponse>())!;
        Assert.Equal(1, preview.Ready);
        Assert.Equal(0, preview.NotFound);
        Assert.Equal("The Matrix", Assert.Single(preview.ReadyRows).MatchTitle);

        var finished = await PostAsync($"{Jobs}/{started.Id}/confirm");
        Assert.Equal(1, finished.Imported);
        Assert.Equal(1, await CountAsync(db => db.WatchedMovies.CountAsync()));
    }

    [Fact]
    public async Task BadFilesAreRejectedAndImportRequiresSignIn()
    {
        await fixture.ResetAsync();
        var anonymous = await fixture.Factory.CreateClient().PostAsJsonAsync(
            Jobs, new StartImportRequest([new ImportFileRequest("x.csv", "Title,Date\nA,1/1/20")]));
        await AuthenticateAsync(_client, "library-import-bad");

        var unknown = await _client.PostAsJsonAsync(
            Jobs, new StartImportRequest([new ImportFileRequest("x.csv", "a,b\n1,2")]));
        var headerOnly = await _client.PostAsJsonAsync(
            Jobs, new StartImportRequest([new ImportFileRequest("x.csv", "Title,Date")]));
        var none = await _client.PostAsJsonAsync(Jobs, new StartImportRequest([]));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, headerOnly.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(0, await CountAsync(db => db.LibraryImportJobs.CountAsync()));
    }

    internal static string[] WatchlistLines() =>
    [
        "Position,Const,Created,Modified,Description,Title,Original Title,URL,Title Type,IMDb Rating,Runtime (mins),Year,Genres,Num Votes,Release Date,Directors,Your Rating,Date Rated",
        "1,tt9000060,2024-01-01,2024-01-01,,The Matrix,The Matrix,u,Movie,8.7,136,1999,Action,1,1999-03-31,x,,",
    ];

    private async Task<ImportJobResponse> StartAsync(string fileName, params string[] lines)
    {
        var response = await _client.PostAsJsonAsync(
            Jobs,
            new StartImportRequest([new ImportFileRequest(fileName, string.Join('\n', lines))]));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportJobResponse>())!;
    }

    private async Task<ImportJobResponse> PostAsync(string path)
    {
        var response = await _client.PostAsync(path, null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ImportJobResponse>())!;
    }

    private async Task AuthenticateAsync(HttpClient client, string prefix)
    {
        var token = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, $"{prefix}-{Guid.NewGuid():N}@example.com");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<int> CountAsync(Func<ApplicationDbContext, Task<int>> query)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }
}
