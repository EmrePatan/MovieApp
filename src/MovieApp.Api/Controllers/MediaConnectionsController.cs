using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.MediaConnections;
using MovieApp.Contracts.MediaConnections;
using MovieApp.Infrastructure.Configuration;

namespace MovieApp.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/connections")]
public sealed class MediaConnectionsController(
    IMediaConnectionService mediaConnectionService,
    IOptions<AppOptions> appOptions) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(MediaConnectionListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<MediaConnectionListResponse>> List(CancellationToken cancellationToken)
    {
        try
        {
            var items = await mediaConnectionService.ListAsync(cancellationToken);
            return Ok(new MediaConnectionListResponse(
                items.Select(item => new MediaConnectionSummaryResponse(
                    item.Provider,
                    item.LinkedAtUtc,
                    item.LastEventAtUtc)).ToList()));
        }
        catch (AuthenticationException exception)
        {
            return Unauthorized(Problem(StatusCodes.Status401Unauthorized, exception.Message));
        }
    }

    [HttpPost("{provider}")]
    [ProducesResponseType(typeof(MediaConnectionCredentialsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MediaConnectionCredentialsResponse>> Connect(
        string provider,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await mediaConnectionService.ConnectAsync(provider, cancellationToken);
            return Ok(ToCredentialsResponse(result));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(StatusCodes.Status400BadRequest, exception.Message));
        }
        catch (ValidationException exception)
        {
            return BadRequest(Problem(StatusCodes.Status400BadRequest, exception.Message));
        }
        catch (AuthenticationException exception)
        {
            return Unauthorized(Problem(StatusCodes.Status401Unauthorized, exception.Message));
        }
    }

    [HttpPost("{provider}/rotate")]
    [ProducesResponseType(typeof(MediaConnectionCredentialsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MediaConnectionCredentialsResponse>> Rotate(
        string provider,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await mediaConnectionService.RotateAsync(provider, cancellationToken);
            return Ok(ToCredentialsResponse(result));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(StatusCodes.Status400BadRequest, exception.Message));
        }
        catch (NotFoundException exception)
        {
            return NotFound(Problem(StatusCodes.Status404NotFound, exception.Message));
        }
        catch (AuthenticationException exception)
        {
            return Unauthorized(Problem(StatusCodes.Status401Unauthorized, exception.Message));
        }
    }

    [HttpDelete("{provider}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Disconnect(string provider, CancellationToken cancellationToken)
    {
        try
        {
            await mediaConnectionService.DisconnectAsync(provider, cancellationToken);
            return NoContent();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(StatusCodes.Status400BadRequest, exception.Message));
        }
        catch (AuthenticationException exception)
        {
            return Unauthorized(Problem(StatusCodes.Status401Unauthorized, exception.Message));
        }
    }

    private MediaConnectionCredentialsResponse ToCredentialsResponse(
        Application.Models.MediaConnections.MediaConnectionCredentialsResult result) =>
        new(
            result.Provider,
            MediaConnectionWebhookPaths.BuildAbsoluteUrl(
                appOptions.Value.PublicBaseUrl,
                result.Provider,
                result.WebhookToken),
            result.WebhookToken,
            result.LinkedAtUtc);

    private static ProblemDetails Problem(int statusCode, string detail) =>
        new()
        {
            Status = statusCode,
            Title = statusCode switch
            {
                StatusCodes.Status400BadRequest => "Bad Request",
                StatusCodes.Status401Unauthorized => "Unauthorized",
                StatusCodes.Status404NotFound => "Not Found",
                _ => "Error",
            },
            Detail = detail,
        };
}
