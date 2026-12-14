using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Exceptions;

namespace MovieApp.Api.Controllers;

public sealed record UpdateWatchPlatformPreferencesRequest(IReadOnlyList<int>? ProviderIds, string? Region = null);

[Authorize]
[ApiController]
[Route("api/watch-platforms")]
public sealed class WatchPlatformPreferencesController(
    IWatchPlatformPreferencesService preferences,
    IPlatformCoverageService coverage,
    ISubscriptionAuditService audit) : ControllerBase
{
    /// <summary>
    /// How useful each saved platform is: recent watching, watchlist, leaving titles. No prices.
    /// </summary>
    /// <param name="timeZone">IANA id for the recent-watching window. Omitted means UTC.</param>
    [HttpGet("audit")]
    public async Task<ActionResult<SubscriptionAuditResult>> GetAudit(
        [FromQuery] string? timeZone, CancellationToken cancellationToken)
    {
        try { return Ok(await audit.GetAsync(timeZone, cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
        catch (ValidationException exception) { return BadRequest(new ProblemDetails { Title = exception.Message }); }
    }

    /// <summary>Watchlist titles per saved platform, from stored availability snapshots.</summary>
    [HttpGet("coverage")]
    public async Task<ActionResult<PlatformCoverageResult>> GetCoverage(CancellationToken cancellationToken)
    {
        try { return Ok(await coverage.GetAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpGet]
    public async Task<ActionResult<WatchPlatformPreferencesResult>> Get(CancellationToken cancellationToken)
    {
        try { return Ok(await preferences.GetAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPut]
    public async Task<ActionResult<WatchPlatformPreferencesResult>> Update(
        [FromBody] UpdateWatchPlatformPreferencesRequest request, CancellationToken cancellationToken)
    {
        if (request.ProviderIds is null)
        {
            return BadRequest(new ProblemDetails { Title = "providerIds is required." });
        }

        try { return Ok(await preferences.UpdateAsync(request.ProviderIds, request.Region, cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
        catch (ValidationException exception) { return BadRequest(new ProblemDetails { Title = exception.Message }); }
    }
}
