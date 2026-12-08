using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Contracts.DailyGuess;
using MovieApp.Domain.Enums;

namespace MovieApp.IntegrationTests.DailyGuess;

[CollectionDefinition("DailyGuessApi")]
public sealed class DailyGuessApiTestsFixture : ICollectionFixture<DailyGuessApiFixture>;

[Collection("DailyGuessApi")]
public sealed class DailyGuessApiTests(DailyGuessApiFixture fixture)
{
    private const string PlayerHeader = "X-Daily-Player";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NewKey() => "p" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task GetWithoutPlayerKeyIsRejected()
    {
        await fixture.ResetAsync();

        var response = await _client.GetAsync($"/api/public/daily-guess?date={Today}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DAILY_GUESS_INVALID_PLAYER_KEY", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task GetNewPlayerReceivesOneClueAndNeverTheAnswer()
    {
        await fixture.ResetAsync();

        var (response, state) = await GetStateAsync(NewKey());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("inProgress", state.Status);
        Assert.Equal(6, state.MaxGuesses);
        Assert.Empty(state.Guesses);
        var clue = Assert.Single(state.Clues);
        Assert.Equal("scene", clue.Kind);
        Assert.Null(state.Answer);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);

        // The answer must not appear anywhere in what the server sent, not only in the answer field.
        var puzzle = await LoadPuzzleMovieAsync();
        var raw = await RawStateAsync(NewKey());
        Assert.DoesNotContain(puzzle.Title, raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(puzzle.Id.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(puzzle.PosterPath!, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(puzzle.BackdropPath!, raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryPlayerGetsTheSameFilmForTheSameDate()
    {
        await fixture.ResetAsync();

        var first = await WinAsync(NewKey());
        var second = await WinAsync(NewKey());

        Assert.NotNull(first.Answer);
        Assert.Equal(first.Answer.MovieId, second.Answer!.MovieId);
        await using var context = DailyGuessApiFixture.CreateContext();
        Assert.Equal(1, await context.DailyPuzzles.CountAsync());
    }

    [Fact]
    public async Task ManyPlayersOpeningANewDayAtOnceAgreeOnOneFilm()
    {
        await fixture.ResetAsync();

        var keys = Enumerable.Range(0, 12).Select(_ => NewKey()).ToList();
        var states = await Task.WhenAll(keys.Select(key => GetStateAsync(key)));

        Assert.All(states, result => Assert.Equal(HttpStatusCode.OK, result.Response.StatusCode));
        await using var context = DailyGuessApiFixture.CreateContext();
        Assert.Equal(1, await context.DailyPuzzles.CountAsync());
    }

    [Fact]
    public async Task WrongGuessesUnlockCluesAndTheRightGuessWins()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = await WrongMovieIdsAsync(answer.Id, 2);

        var afterFirst = await GuessAsync(key, wrong[0]);
        Assert.Equal("inProgress", afterFirst.Status);
        Assert.Equal(["scene", "genres"], afterFirst.Clues.Select(clue => clue.Kind));
        Assert.Equal("wrong", Assert.Single(afterFirst.Guesses).Result);
        Assert.Null(afterFirst.Answer);

        var afterSkip = await SkipAsync(key);
        Assert.Equal("skipped", afterSkip.Guesses[1].Result);
        Assert.Equal(3, afterSkip.Clues.Count);

        var won = await GuessAsync(key, answer.Id);
        Assert.Equal("won", won.Status);
        Assert.Equal("correct", won.Guesses[2].Result);
        Assert.Equal(6, won.Clues.Count);
        Assert.Equal(["Director One"], Assert.Single(won.Clues, clue => clue.Kind == "facts").Values);
        Assert.Equal(["Actor One", "Actor Two"], Assert.Single(won.Clues, clue => clue.Kind == "cast").Values);
        Assert.Equal(answer.Id, won.Answer!.MovieId);
        Assert.Equal(answer.Title, won.Answer.Title);
    }

    [Fact]
    public async Task PlotClueNeverContainsTheTitle()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = await WrongMovieIdsAsync(answer.Id, 5);

        DailyGuessStateResponse state = null!;
        foreach (var id in wrong)
        {
            state = await GuessAsync(key, id);
        }

        var plot = Assert.Single(state.Clues, clue => clue.Kind == "plot");
        Assert.Contains("lighthouse keeper", plot.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Quillfeather", plot.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("inProgress", state.Status);
    }

    [Fact]
    public async Task SixMissesLoseAndRevealTheAnswer()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = await WrongMovieIdsAsync(answer.Id, 5);

        foreach (var id in wrong)
        {
            await GuessAsync(key, id);
        }

        var lost = await SkipAsync(key);

        Assert.Equal("lost", lost.Status);
        Assert.Equal(6, lost.Guesses.Count);
        Assert.Equal(answer.Id, lost.Answer!.MovieId);
    }

    [Fact]
    public async Task ReturningTheSameDayResumesAndCannotBeReplayed()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var finished = await WinAsync(key);

        var again = (await GetStateAsync(key)).State;
        var guessAfterWin = await GuessAsync(key, (await WrongMovieIdsAsync(finished.Answer!.MovieId, 1))[0]);

        Assert.Equal("won", again.Status);
        Assert.Equal(finished.Guesses.Count, again.Guesses.Count);
        Assert.NotNull(again.Answer);
        Assert.Equal("won", guessAfterWin.Status);
        Assert.Equal(finished.Guesses.Count, guessAfterWin.Guesses.Count);
        await using var context = DailyGuessApiFixture.CreateContext();
        Assert.Equal(1, await context.DailyPuzzleAttempts.CountAsync());
    }

    [Fact]
    public async Task TwoGuessesSentAtOnceOnlyOneTakesTheSlot()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = await WrongMovieIdsAsync(answer.Id, 2);

        var responses = await Task.WhenAll(
            PostGuessAsync(key, wrong[0]),
            PostGuessAsync(key, wrong[1]));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var stored = await StoredAttemptAsync(key);
        Assert.Single(stored.Guesses);
        Assert.Equal(DailyPuzzleStatus.InProgress, stored.Status);
    }

    [Fact]
    public async Task TheSameGuessSentManyTimesAtOnceIsRecordedOnce()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = (await WrongMovieIdsAsync(answer.Id, 1))[0];

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostGuessAsync(key, wrong)));

        Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest }));
        Assert.Single((await StoredAttemptAsync(key)).Guesses);
    }

    [Fact]
    public async Task GuessingTheSameFilmTwiceIsRejected()
    {
        await fixture.ResetAsync();
        var key = NewKey();
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        var wrong = (await WrongMovieIdsAsync(answer.Id, 1))[0];
        await GuessAsync(key, wrong);

        var response = await PostGuessAsync(key, wrong);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DAILY_GUESS_DUPLICATE_GUESS", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task GuessingAnUnknownFilmIsRejected()
    {
        await fixture.ResetAsync();

        var response = await PostGuessAsync(NewKey(), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DAILY_GUESS_UNKNOWN_MOVIE", await ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData("2020-01-01")]
    [InlineData("2999-01-01")]
    [InlineData("nonsense")]
    public async Task DatesOutsideTheWindowOrMalformedAreRejectedWithoutCreatingAPuzzle(string date)
    {
        await fixture.ResetAsync();

        var response = await GetRawAsync(NewKey(), date);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var context = DailyGuessApiFixture.CreateContext();
        Assert.Equal(0, await context.DailyPuzzles.CountAsync());
    }

    [Fact]
    public async Task EmptyCatalogReportsServiceUnavailable()
    {
        await fixture.ResetAsync(count: 0);

        var response = await GetRawAsync(NewKey(), Today);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("DAILY_GUESS_PUZZLE_UNAVAILABLE", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task OnceEveryFilmHasBeenUsedFilmsAreReused()
    {
        await fixture.ResetAsync(count: 1);

        // The only film has already been an earlier day's puzzle, so today has no unused film to pick.
        await using (var context = DailyGuessApiFixture.CreateContext())
        {
            var onlyMovie = await context.Movies.SingleAsync();
            context.DailyPuzzles.Add(new MovieApp.Domain.Entities.DailyPuzzle
            {
                PuzzleDate = new DateOnly(2026, 12, 1),
                MovieId = onlyMovie.Id,
                CreatedAtUtc = DateTime.UtcNow,
            });
            await context.SaveChangesAsync();
        }

        var response = await GetRawAsync(NewKey(), Today);
        var state = await response.Content.ReadFromJsonAsync<DailyGuessStateResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("inProgress", state!.Status);
        await using var verify = DailyGuessApiFixture.CreateContext();
        var todays = await verify.DailyPuzzles.SingleAsync(puzzle => puzzle.PuzzleDate == DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.Equal((await verify.Movies.SingleAsync()).Id, todays.MovieId);
    }

    [Fact]
    public async Task SearchFindsFilmsByTitleAndCapsTheList()
    {
        await fixture.ResetAsync();

        var response = await _client.GetAsync("/api/public/daily-guess/search?q=quillfeather");
        var body = await response.Content.ReadFromJsonAsync<DailyGuessSearchResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal(8, body.Items.Count);
        Assert.All(body.Items, item => Assert.StartsWith("Quillfeather", item.Title, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SearchShortOrUnmatchedQueriesReturnNothing()
    {
        await fixture.ResetAsync();

        foreach (var query in new[] { "q", "", "zzzzzzzz" })
        {
            var body = await _client.GetFromJsonAsync<DailyGuessSearchResponse>(
                $"/api/public/daily-guess/search?q={Uri.EscapeDataString(query)}");
            Assert.Empty(body!.Items);
        }
    }

    [Fact]
    public async Task SearchTreatsWildcardsAsPlainText()
    {
        await fixture.ResetAsync();

        var body = await _client.GetFromJsonAsync<DailyGuessSearchResponse>(
            "/api/public/daily-guess/search?q=%25%25");

        Assert.Empty(body!.Items);
    }

    [Fact]
    public async Task ReadsAreRateLimitedPerPlayer()
    {
        await fixture.ResetAsync();
        var key = NewKey();

        HttpResponseMessage? last = null;
        for (var index = 0; index <= DailyGuessWebApplicationFactory.ReadPermitLimit; index++)
        {
            last = await GetRawAsync(key, Today);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);

        // A different player on the same address is not throttled by that one.
        Assert.Equal(HttpStatusCode.OK, (await GetRawAsync(NewKey(), Today)).StatusCode);
    }

    [Fact]
    public async Task WebPageIsAShellWithoutPuzzleDataAndWithAStrictPolicy()
    {
        await fixture.ResetAsync();
        _ = await GetStateAsync(NewKey());
        var puzzle = await LoadPuzzleMovieAsync();

        var response = await _client.GetAsync("/daily");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        Assert.Contains("rel=\"canonical\" href=\"https://moviecaveapp.test/daily\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(puzzle.Title, html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(puzzle.Id.ToString(), html, StringComparison.OrdinalIgnoreCase);

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        var nonce = policy.Split("'nonce-")[1].Split('\'')[0];
        Assert.Contains($"<script nonce=\"{nonce}\">", html, StringComparison.Ordinal);
        Assert.Contains($"<style nonce=\"{nonce}\">", html, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", policy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebPageUsesTheBrowsersLanguageAndANewNonceEveryTime()
    {
        await fixture.ResetAsync();

        using var turkish = new HttpRequestMessage(HttpMethod.Get, "/daily");
        turkish.Headers.AcceptLanguage.ParseAdd("tr-TR,tr;q=0.9");
        var turkishResponse = await _client.SendAsync(turkish);
        var turkishHtml = await turkishResponse.Content.ReadAsStringAsync();

        var english = await _client.GetStringAsync("/daily");
        var again = await _client.GetAsync("/daily");

        Assert.Contains("<html lang=\"tr\">", turkishHtml, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\">", english, StringComparison.Ordinal);
        Assert.NotEqual(
            turkishResponse.Headers.GetValues("Content-Security-Policy").Single(),
            again.Headers.GetValues("Content-Security-Policy").Single());
    }

    // ---- helpers ----

    private async Task<HttpResponseMessage> GetRawAsync(string key, string date)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/public/daily-guess?date={date}");
        request.Headers.Add(PlayerHeader, key);
        return await _client.SendAsync(request);
    }

    private async Task<(HttpResponseMessage Response, DailyGuessStateResponse State)> GetStateAsync(string key)
    {
        var response = await GetRawAsync(key, Today);
        var state = response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<DailyGuessStateResponse>()
            : null;
        return (response, state!);
    }

    private async Task<string> RawStateAsync(string key) =>
        await (await GetRawAsync(key, Today)).Content.ReadAsStringAsync();

    private async Task<HttpResponseMessage> PostGuessAsync(string key, Guid movieId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/daily-guess/guess")
        {
            Content = JsonContent.Create(new DailyGuessGuessRequest(Today, movieId)),
        };
        request.Headers.Add(PlayerHeader, key);
        return await _client.SendAsync(request);
    }

    private async Task<DailyGuessStateResponse> GuessAsync(string key, Guid movieId)
    {
        var response = await PostGuessAsync(key, movieId);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DailyGuessStateResponse>())!;
    }

    private async Task<DailyGuessStateResponse> SkipAsync(string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/daily-guess/skip")
        {
            Content = JsonContent.Create(new DailyGuessSkipRequest(Today)),
        };
        request.Headers.Add(PlayerHeader, key);
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DailyGuessStateResponse>())!;
    }

    private async Task<DailyGuessStateResponse> WinAsync(string key)
    {
        var answer = await LoadPuzzleMovieAfterTouchAsync(key);
        return await GuessAsync(key, answer.Id);
    }

    /// <summary>Opens the day (which creates the puzzle) and returns the film the server chose.</summary>
    private async Task<MovieApp.Domain.Entities.Movie> LoadPuzzleMovieAfterTouchAsync(string key)
    {
        _ = await GetStateAsync(key);
        return await LoadPuzzleMovieAsync();
    }

    private static async Task<MovieApp.Domain.Entities.Movie> LoadPuzzleMovieAsync()
    {
        await using var context = DailyGuessApiFixture.CreateContext();
        var puzzle = await context.DailyPuzzles.Include(item => item.Movie).SingleAsync();
        return puzzle.Movie;
    }

    private static async Task<List<Guid>> WrongMovieIdsAsync(Guid answerId, int count)
    {
        await using var context = DailyGuessApiFixture.CreateContext();
        return await context.Movies
            .Where(movie => movie.Id != answerId)
            .OrderBy(movie => movie.Id)
            .Select(movie => movie.Id)
            .Take(count)
            .ToListAsync();
    }

    private static async Task<MovieApp.Domain.Entities.DailyPuzzleAttempt> StoredAttemptAsync(string key)
    {
        var hash = MovieApp.Application.Services.DailyGuess.DailyGuessRules.HashPlayerKey(key);
        await using var context = DailyGuessApiFixture.CreateContext();
        return await context.DailyPuzzleAttempts.SingleAsync(attempt => attempt.PlayerKeyHash == hash);
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
