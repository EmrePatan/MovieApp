using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Services.DailyGuess;
using MovieApp.Contracts.DailyGuess;

namespace MovieApp.Api.Controllers;

/// <summary>
/// The signed-in side of the daily puzzle: lets a player count their results toward their account.
/// Playing itself stays anonymous (see <see cref="DailyGuessController"/>).
/// </summary>
[Authorize]
[ApiController]
[Route("api/daily-guess")]
public sealed class DailyGuessAccountController(IDailyGuessAccountService account) : ControllerBase
{
    [HttpPost("link")]
    [EnableRateLimiting(DailyGuessRateLimitPolicies.Guess)]
    [ProducesResponseType(typeof(DailyGuessLinkResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyGuessLinkResponse>> Link(
        [FromHeader(Name = DailyGuessPartitionKeyFactory.PlayerHeader)] string? playerKey,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var linked = await account.LinkAsync(playerKey, cancellationToken);
        return Ok(new DailyGuessLinkResponse(linked));
    }
}
