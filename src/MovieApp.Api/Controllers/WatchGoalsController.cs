using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Application.Abstractions.Goals;
using MovieApp.Application.Exceptions;

namespace MovieApp.Api.Controllers;

public sealed record UpsertWatchGoalRequest(int MovieTarget, int? ShowTarget = null);

[Authorize]
[ApiController]
[Route("api/watch-goals")]
public sealed class WatchGoalsController(IWatchGoalService goals) : ControllerBase
{
    [HttpGet("{year:int}")]
    [ProducesResponseType(typeof(WatchGoalResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<WatchGoalResult>> Get(
        int year,
        [FromQuery] string? timeZone,
        CancellationToken cancellationToken)
    {
        try { return Ok(await goals.GetAsync(year, timeZone, cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
        catch (ValidationException exception) { return BadRequest(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPut("{year:int}")]
    [ProducesResponseType(typeof(WatchGoalResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<WatchGoalResult>> Upsert(
        int year,
        [FromQuery] string? timeZone,
        [FromBody] UpsertWatchGoalRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await goals.UpsertAsync(
                year,
                timeZone,
                request.MovieTarget,
                request.ShowTarget,
                cancellationToken));
        }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
        catch (ValidationException exception) { return BadRequest(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpDelete("{year:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Delete(int year, CancellationToken cancellationToken)
    {
        try
        {
            // Deleting a goal that is already gone is not an error: the client may retry.
            await goals.DeleteAsync(year, cancellationToken);
            return NoContent();
        }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }
}
