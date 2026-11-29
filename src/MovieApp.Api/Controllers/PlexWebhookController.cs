using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.MediaConnections;

namespace MovieApp.Api.Controllers;

/// <summary>
/// Anonymous Plex webhook receiver. Configure in Plex → Settings → Webhooks (Plex Pass).
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/webhooks/plex")]
public sealed class PlexWebhookController(IPlexWebhookService plexWebhookService) : ControllerBase
{
    [HttpPost("{token}")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded", "application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Receive(
        string token,
        CancellationToken cancellationToken)
    {
        string? payloadJson = null;

        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            payloadJson = form["payload"].ToString();
            if (string.IsNullOrWhiteSpace(payloadJson))
            {
                payloadJson = form["Payload"].ToString();
            }
        }
        else if (Request.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true)
        {
            using var reader = new StreamReader(Request.Body);
            payloadJson = await reader.ReadToEndAsync(cancellationToken);
        }

        try
        {
            var result = await plexWebhookService.HandleAsync(token, payloadJson, cancellationToken);
            // Always 204 for known connection: wrong/ignored events must not cause Plex retries.
            _ = result.Status;
            return NoContent();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
    }
}
