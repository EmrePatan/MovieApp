using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Application.Abstractions.Notifications;
using MovieApp.Application.Exceptions;

namespace MovieApp.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/notification-preferences")]
public sealed class NotificationPreferencesController(INotificationPreferencesService preferences) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationPreferencesResult>> Get(CancellationToken cancellationToken)
    {
        try { return Ok(await preferences.GetAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPut("release-region")]
    public async Task<IActionResult> SetReleaseRegion(
        [FromBody] ReleaseRegionUpdate request, CancellationToken cancellationToken)
    {
        try
        {
            await preferences.SetReleaseRegionAsync(request.Region, cancellationToken);
            return NoContent();
        }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPut]
    public async Task<ActionResult<NotificationPreferencesResult>> Update(
        [FromBody] NotificationPreferencesUpdate request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await preferences.UpdateAsync(request, cancellationToken));
        }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }
}
