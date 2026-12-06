using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;

namespace MovieApp.Api.Controllers;

/// <summary>Opt-in settings for the member's public web profile (moviecaveapp.com/u/handle).</summary>
[ApiController]
public sealed class PublicProfileController(
    IPublicProfileSettingsService settingsService,
    IPublicProfileReader reader,
    ICurrentUser currentUser) : ControllerBase
{
    [Authorize]
    [HttpGet("api/social/privacy/public-profile")]
    public async Task<ActionResult<PublicProfileSettingsResult>> Get(CancellationToken cancellationToken)
    {
        try { return Ok(await settingsService.GetAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Detail = exception.Message }); }
    }

    [Authorize]
    [HttpPut("api/social/privacy/public-profile")]
    public async Task<ActionResult<PublicProfileSettingsResult>> Update(
        [FromBody] UpdatePublicProfileSettingsRequest request,
        CancellationToken cancellationToken)
    {
        try { return Ok(await settingsService.UpdateAsync(request, cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Detail = exception.Message }); }
        catch (ValidationException exception) { return BadRequest(Problem(exception.Message, exception.ErrorCode)); }
        catch (ConflictException exception) { return Conflict(Problem(exception.Message, exception.ErrorCode)); }
    }

    /// <summary>
    /// Resolves a public handle to the member id so the app can open the in-app profile from a
    /// universal link. 404 unless the member opted in, exactly like the web page.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(PublicProfileRateLimitPolicies.Resolve)]
    [HttpGet("api/social/public-profiles/{handle}")]
    public async Task<ActionResult<PublicProfileResolveResponse>> Resolve(string handle, CancellationToken cancellationToken)
    {
        var viewerId = currentUser.IsAuthenticated ? currentUser.UserId : null;
        var userId = await reader.ResolveUserIdAsync(handle, viewerId, cancellationToken);
        return userId is Guid id
            ? Ok(new PublicProfileResolveResponse(id))
            : NotFound(new ProblemDetails { Detail = "Profile not found." });
    }

    private static ProblemDetails Problem(string detail, string? errorCode)
    {
        var problem = new ProblemDetails { Detail = detail };
        if (errorCode is not null)
        {
            // "code" is the key the error enricher and the app read; it is kept, not overwritten.
            problem.Extensions["code"] = errorCode;
        }

        return problem;
    }
}

public sealed record PublicProfileResolveResponse(Guid UserId);
