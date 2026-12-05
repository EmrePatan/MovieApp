using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Services.DailyGuess;
using MovieApp.Contracts.DailyGuess;
using MovieApp.Domain.Enums;

namespace MovieApp.Api.Controllers;

/// <summary>
/// The daily "guess the film" puzzle. It needs no account: a player is a random key the client keeps.
/// Nothing here ever returns the answer before the game is over.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/public/daily-guess")]
public sealed class DailyGuessController(IDailyGuessService dailyGuess) : ControllerBase
{
    private const int MaxBodyBytes = 1024;

    [HttpGet]
    [EnableRateLimiting(DailyGuessRateLimitPolicies.Read)]
    [ProducesResponseType(typeof(DailyGuessStateResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyGuessStateResponse>> Get(
        [FromQuery] string? date,
        [FromHeader(Name = DailyGuessPartitionKeyFactory.PlayerHeader)] string? playerKey,
        CancellationToken cancellationToken)
    {
        PreventCaching();
        var state = await dailyGuess.GetStateAsync(date, playerKey, cancellationToken);
        return Ok(ToResponse(state));
    }

    [HttpPost("guess")]
    [RequestSizeLimit(MaxBodyBytes)]
    [EnableRateLimiting(DailyGuessRateLimitPolicies.Guess)]
    [ProducesResponseType(typeof(DailyGuessStateResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyGuessStateResponse>> Guess(
        [FromBody] DailyGuessGuessRequest request,
        [FromHeader(Name = DailyGuessPartitionKeyFactory.PlayerHeader)] string? playerKey,
        CancellationToken cancellationToken)
    {
        PreventCaching();
        var state = await dailyGuess.GuessAsync(request.Date, playerKey, request.MovieId, cancellationToken);
        return Ok(ToResponse(state));
    }

    [HttpPost("skip")]
    [RequestSizeLimit(MaxBodyBytes)]
    [EnableRateLimiting(DailyGuessRateLimitPolicies.Guess)]
    [ProducesResponseType(typeof(DailyGuessStateResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyGuessStateResponse>> Skip(
        [FromBody] DailyGuessSkipRequest request,
        [FromHeader(Name = DailyGuessPartitionKeyFactory.PlayerHeader)] string? playerKey,
        CancellationToken cancellationToken)
    {
        PreventCaching();
        var state = await dailyGuess.SkipAsync(request.Date, playerKey, cancellationToken);
        return Ok(ToResponse(state));
    }

    [HttpGet("search")]
    [EnableRateLimiting(DailyGuessRateLimitPolicies.Search)]
    [ProducesResponseType(typeof(DailyGuessSearchResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyGuessSearchResponse>> Search(
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        PreventCaching();
        var items = await dailyGuess.SearchAsync(q, cancellationToken);
        return Ok(new DailyGuessSearchResponse(
            items.Select(item => new DailyGuessSearchItemResponse(item.MovieId, item.Title, item.Year)).ToList()));
    }

    private void PreventCaching() => Response.Headers.CacheControl = "no-store";

    private static DailyGuessStateResponse ToResponse(DailyGuessState state) =>
        new(
            state.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            state.Number,
            state.MaxGuesses,
            state.Status switch
            {
                DailyPuzzleStatus.Won => "won",
                DailyPuzzleStatus.Lost => "lost",
                _ => "inProgress",
            },
            state.Guesses.Select(entry => new DailyGuessEntryResponse(
                entry.Result switch
                {
                    DailyGuessEntryResult.Correct => "correct",
                    DailyGuessEntryResult.Skipped => "skipped",
                    _ => "wrong",
                },
                entry.MovieId,
                entry.Title,
                entry.Year)).ToList(),
            state.Clues.Select(clue => new DailyGuessClueResponse(
                clue.Stage,
                clue.Kind switch
                {
                    DailyGuessClueKind.Scene => "scene",
                    DailyGuessClueKind.Genres => "genres",
                    DailyGuessClueKind.Facts => "facts",
                    DailyGuessClueKind.Cast => "cast",
                    _ => "plot",
                },
                clue.ImageDataUri,
                clue.Values,
                clue.Number,
                clue.CountryCode,
                clue.LanguageCode,
                clue.Text)).ToList(),
            state.Answer is null
                ? null
                : new DailyGuessAnswerResponse(
                    state.Answer.MovieId,
                    state.Answer.Title,
                    state.Answer.Year,
                    state.Answer.PosterPath));
}
