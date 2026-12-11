using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.Localization;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Services.ShareIntake;
using MovieApp.Contracts.Catalog;

namespace MovieApp.Api.Controllers;

/// <summary>
/// Resolves a film or show shared from another app (IMDb, TMDB, Letterboxd, JustWatch, our own links or
/// a plain title). The shared URL is only parsed, never fetched. Validation errors are mapped by the
/// global exception handler.
/// </summary>
[Authorize]
[ApiController]
[Route("api/catalog")]
public sealed class CatalogLinkController(ISharedLinkResolver resolver) : ControllerBase
{
    /// <summary>Share text is short; anything bigger is not a link someone shared.</summary>
    internal const int MaxRequestBytes = 2 * 1024;

    [HttpPost("resolve-link")]
    [RequestSizeLimit(MaxRequestBytes)]
    [EnableRateLimiting(ShareIntakeRateLimitPolicies.Resolve)]
    [ProducesResponseType(typeof(ResolveLinkResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ResolveLinkResponse>> ResolveLink(
        [FromBody] ResolveLinkRequest request,
        CancellationToken cancellationToken)
    {
        var resolution = await resolver.ResolveAsync(
            request.Text ?? string.Empty,
            Request.ResolveContentLocale(),
            cancellationToken);

        return Ok(new ResolveLinkResponse(
            ToCamel(resolution.Status.ToString()),
            resolution.Source is { } source ? source.ToString().ToLowerInvariant() : null,
            resolution.Query,
            resolution.Candidates
                .Select(candidate => new ResolvedLinkCandidateResponse(
                    candidate.Kind == SharedLinkCandidateKind.Tv ? "tv" : "movie",
                    candidate.Id,
                    candidate.Title,
                    candidate.Year,
                    candidate.PosterPath,
                    candidate.Confidence.ToString().ToLowerInvariant()))
                .ToList()));
    }

    private static string ToCamel(string value) =>
        value.Length == 0 ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
