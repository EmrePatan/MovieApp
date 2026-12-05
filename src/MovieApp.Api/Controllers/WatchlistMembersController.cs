using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Api.Errors;
using MovieApp.Api.Mapping;
using MovieApp.Application.Abstractions.Watchlists;
using MovieApp.Contracts.Watchlists;

namespace MovieApp.Api.Controllers;

/// <summary>
/// Shared watchlists: members and invitations. Expected errors are mapped by <see cref="MapExpectedApiExceptionsFilter"/>
/// (404 not found or no access, 403 member doing an owner-only action, 409 list full / not a follower).
/// </summary>
[Authorize]
[ApiController]
[Route("api/watchlists")]
public sealed class WatchlistMembersController(IWatchlistCollaborationService collaborationService) : ControllerBase
{
    [HttpGet("{watchlistId:guid}/members")]
    [ProducesResponseType(typeof(WatchlistMembersResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WatchlistMembersResponse>> GetMembers(
        Guid watchlistId,
        CancellationToken cancellationToken)
    {
        var result = await collaborationService.GetMembersAsync(watchlistId, cancellationToken);
        return Ok(WatchlistContractMapper.ToMembersResponse(result));
    }

    [HttpPost("{watchlistId:guid}/members")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Invite(
        Guid watchlistId,
        [FromBody] InviteWatchlistMemberRequest request,
        CancellationToken cancellationToken)
    {
        await collaborationService.InviteAsync(watchlistId, request.UserId, cancellationToken);
        return NoContent();
    }

    /// <summary>The owner removes a member or cancels an invite; a member passing their own id leaves.</summary>
    [HttpDelete("{watchlistId:guid}/members/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveMember(
        Guid watchlistId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await collaborationService.RemoveMemberAsync(watchlistId, userId, cancellationToken);
        return NoContent();
    }

    [HttpGet("invitations")]
    [ProducesResponseType(typeof(IReadOnlyList<WatchlistInvitationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<WatchlistInvitationResponse>>> GetInvitations(
        CancellationToken cancellationToken)
    {
        var results = await collaborationService.GetInvitationsAsync(cancellationToken);
        return Ok(results.Select(WatchlistContractMapper.ToInvitationResponse).ToList());
    }

    [HttpPost("invitations/{watchlistId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AcceptInvitation(Guid watchlistId, CancellationToken cancellationToken)
    {
        await collaborationService.AcceptInvitationAsync(watchlistId, cancellationToken);
        return NoContent();
    }

    [HttpPost("invitations/{watchlistId:guid}/decline")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeclineInvitation(Guid watchlistId, CancellationToken cancellationToken)
    {
        await collaborationService.DeclineInvitationAsync(watchlistId, cancellationToken);
        return NoContent();
    }
}
