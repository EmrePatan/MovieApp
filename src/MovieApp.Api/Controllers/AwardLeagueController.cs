using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;

namespace MovieApp.Api.Controllers;

public sealed record AwardPredictionRequest(Guid? NomineeId);

/// <summary>Award-season prediction league: pick a winner per category before the lock, then compare.</summary>
[Authorize]
[ApiController]
[Route("api/awards/events")]
public sealed class AwardLeagueController(IAwardLeagueService league, IAwardPickPostService pickPosts) : ControllerBase
{
    private const int MaxBodyBytes = 512;

    [HttpGet]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<AwardEventSummary>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AwardEventSummary>>> List(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await league.ListEventsAsync(cancellationToken));
    }

    /// <summary>My picks; the community split after the lock; winners once scored.</summary>
    [HttpGet("{slug}")]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Read)]
    [ProducesResponseType(typeof(AwardEventDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AwardEventDetail>> Get(string slug, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await league.GetEventAsync(slug, cancellationToken));
    }

    /// <summary>Saves or changes my pick. 409 once picks are locked.</summary>
    [HttpPut("{slug}/predictions/{categoryKey}")]
    [RequestSizeLimit(MaxBodyBytes)]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Predict)]
    [ProducesResponseType(typeof(AwardPredictionSaved), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AwardPredictionSaved>> Predict(
        string slug,
        string categoryKey,
        [FromBody] AwardPredictionRequest request,
        CancellationToken cancellationToken)
    {
        if (request.NomineeId is not Guid nomineeId || nomineeId == Guid.Empty)
        {
            throw new ValidationException("nomineeId is required.");
        }

        return Ok(await league.PredictAsync(slug, categoryKey, nomineeId, cancellationToken));
    }

    /// <summary>Posts my current picks to the feed, or refreshes that post. 409 without a pick.</summary>
    [HttpPost("{slug}/feed-post")]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Predict)]
    [ProducesResponseType(typeof(AwardPickPostShared), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AwardPickPostShared>> ShareToFeed(string slug, CancellationToken cancellationToken) =>
        Ok(await pickPosts.ShareAsync(slug, cancellationToken));

    [HttpDelete("feed-posts/{activityId:guid}")]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Predict)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteFeedPost(Guid activityId, CancellationToken cancellationToken)
    {
        await pickPosts.DeleteAsync(activityId, cancellationToken);
        return NoContent();
    }

    [HttpGet("{slug}/leaderboard")]
    [EnableRateLimiting(AwardLeagueRateLimitPolicies.Read)]
    [ProducesResponseType(typeof(AwardLeaderboard), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AwardLeaderboard>> Leaderboard(
        string slug,
        [FromQuery] string? scope,
        CancellationToken cancellationToken)
    {
        if (!AwardLeaderboardScopes.TryParse(scope, out var normalized))
        {
            throw new ValidationException("scope must be 'global' or 'following'.");
        }

        Response.Headers.CacheControl = "no-store";
        return Ok(await league.GetLeaderboardAsync(slug, normalized, cancellationToken));
    }
}
