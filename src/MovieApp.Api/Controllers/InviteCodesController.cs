using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.InviteCodes;

namespace MovieApp.Api.Controllers;

public sealed record CreateInviteCodeRequest(string? Kind, string? Target);

/// <summary>Shared watchlists and rooms are named by id or token; "profile" needs no target.</summary>
[Authorize]
[ApiController]
[Route("api/invite-codes")]
public sealed class InviteCodesController(IInviteCodeService inviteCodes) : ControllerBase
{
    private const int MaxBodyBytes = 1024;

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    [EnableRateLimiting(InviteCodeRateLimitPolicies.Create)]
    [ProducesResponseType(typeof(InviteCodeCreated), StatusCodes.Status200OK)]
    public async Task<ActionResult<InviteCodeCreated>> Create(
        [FromBody] CreateInviteCodeRequest request,
        CancellationToken cancellationToken)
    {
        if (!InviteCodeKinds.TryParse(request.Kind, out var kind))
        {
            throw new ValidationException("Unknown invite kind.");
        }

        return Ok(await inviteCodes.CreateAsync(kind, request.Target, cancellationToken));
    }

    /// <summary>Uses the code: joins the list, or hands back the room token or the inviter to open.</summary>
    [HttpPost("{code}/claim")]
    [EnableRateLimiting(InviteCodeRateLimitPolicies.Claim)]
    [ProducesResponseType(typeof(InviteCodeClaimed), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InviteCodeClaimed>> Claim(string code, CancellationToken cancellationToken) =>
        Ok(await inviteCodes.ClaimAsync(code, cancellationToken));
}

/// <summary>What a person with no account may learn from a code: who invited them and to what.</summary>
[AllowAnonymous]
[ApiController]
[Route("api/public/invite-codes/{code}")]
public sealed class PublicInviteCodesController(IInviteCodeService inviteCodes) : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting(InviteCodeRateLimitPolicies.Resolve)]
    [ProducesResponseType(typeof(InviteCodePreview), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InviteCodePreview>> Get(string code, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var preview = await inviteCodes.PreviewAsync(code, cancellationToken);
        return preview is null ? throw new NotFoundException("Invite code not found.") : Ok(preview);
    }
}
