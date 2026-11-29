using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Api.RateLimiting;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Contracts.LibraryImports;

namespace MovieApp.Api.Controllers;

/// <summary>
/// Library imports run in the background: upload, wait for the preview, confirm, wait for the result.
/// Validation, missing and conflict errors are mapped by the global exception handler.
/// </summary>
[Authorize]
[ApiController]
[Route("api/library-import/jobs")]
public sealed partial class LibraryImportController(ILibraryImportJobService jobs) : ControllerBase
{
    private const int MaxUploadBytes = 8 * 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxUploadBytes)]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    [ProducesResponseType(typeof(ImportJobResponse), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<ImportJobResponse>> Start(
        [FromBody] StartImportRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Files is null || request.Files.Any(file => file?.Name is null || file.Content is null))
        {
            throw new ValidationException("Select a file to import.");
        }

        // The value is forwarded to the metadata provider, so only a plain language tag is accepted.
        var language = request.Language is { } tag && LanguageTagPattern().IsMatch(tag) ? tag : "en-US";
        var job = await jobs.StartAsync(
            request.Files
                .Select(file => new ImportFile(
                    file.Name,
                    file.Content,
                    string.Equals(file.Encoding, "base64", StringComparison.OrdinalIgnoreCase)))
                .ToList(),
            request.NetflixDayFirst,
            language,
            cancellationToken);
        return Accepted(ToResponse(job));
    }

    [HttpGet("current")]
    [ProducesResponseType(typeof(CurrentImportJobResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentImportJobResponse>> GetCurrent(CancellationToken cancellationToken)
    {
        var job = await jobs.GetCurrentAsync(cancellationToken);
        return Ok(new CurrentImportJobResponse(job is null ? null : ToResponse(job)));
    }

    [HttpPost("{jobId:guid}/confirm")]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    public async Task<ActionResult<ImportJobResponse>> Confirm(
        Guid jobId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ConfirmImportRequest? request,
        CancellationToken cancellationToken) =>
        Ok(ToResponse(await jobs.ConfirmAsync(jobId, request?.ExcludeRowIds, cancellationToken)));

    [HttpPost("{jobId:guid}/retry")]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    public async Task<ActionResult<ImportJobResponse>> Retry(Guid jobId, CancellationToken cancellationToken) =>
        Ok(ToResponse(await jobs.RetryFailedAsync(jobId, cancellationToken)));

    [HttpPost("{jobId:guid}/rows/{rowId:guid}/match")]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    public async Task<ActionResult<ImportJobResponse>> SetRowMatch(
        Guid jobId,
        Guid rowId,
        [FromBody] UpdateImportRowMatchRequest request,
        CancellationToken cancellationToken)
    {
        var kind = ParseKind(request.Kind);
        var match = new ImportMatch(
            kind,
            request.ExternalId,
            request.Title,
            request.Year,
            request.SeasonNumber,
            request.EpisodeNumber);
        return Ok(ToResponse(await jobs.SetRowMatchAsync(jobId, rowId, match, cancellationToken)));
    }

    [HttpPost("{jobId:guid}/rows/{rowId:guid}/search")]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    public async Task<ActionResult<SearchImportMatchResponse>> SearchRowMatch(
        Guid jobId,
        Guid rowId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SearchImportMatchRequest? request,
        CancellationToken cancellationToken)
    {
        var candidates = await jobs.SearchRowMatchesAsync(jobId, rowId, request?.Query, cancellationToken);
        return Ok(new SearchImportMatchResponse(
            candidates
                .Select(candidate => new ImportMatchCandidateDto(
                    ToKind(candidate.Kind),
                    candidate.ExternalId,
                    candidate.Title,
                    candidate.Year))
                .ToList()));
    }

    [HttpDelete("{jobId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid jobId, CancellationToken cancellationToken)
    {
        await jobs.DeleteAsync(jobId, cancellationToken);
        return NoContent();
    }

    private static ImportJobResponse ToResponse(LibraryImportJobView job)
    {
        var status = job.Status.ToString();
        return new ImportJobResponse(
            job.Id,
            char.ToLowerInvariant(status[0]) + status[1..],
            job.Total,
            job.Processed,
            job.Pending,
            job.Ready,
            job.Imported,
            job.AlreadyInLibrary,
            job.Failed,
            job.Skipped,
            job.Rejected,
            job.AddedWatched,
            job.AddedRatings,
            job.AddedToWatchlist,
            job.NotFound,
            job.NotFoundItems
                .Select(item => new ImportUnmatchedRowDto(
                    item.Id,
                    item.Item.Title,
                    item.Item.Year,
                    item.Item.SeasonNumber,
                    item.Item.EpisodeTitle))
                .ToList(),
            job.ReadyRows
                .Select(row => new ImportReadyRowDto(
                    row.Id,
                    row.Item.Title,
                    row.Item.Year,
                    row.Item.SeasonNumber,
                    row.Item.EpisodeTitle,
                    ToKind(row.Match.Kind),
                    row.Match.Title,
                    row.Match.Year,
                    row.Match.ExternalId,
                    row.Match.SeasonNumber,
                    row.Match.EpisodeNumber,
                    row.YearMismatch))
                .ToList());
    }

    private static ImportItemKind ParseKind(string kind) =>
        kind.Trim().ToLowerInvariant() switch
        {
            "movie" => ImportItemKind.Movie,
            "show" => ImportItemKind.Show,
            "episode" => ImportItemKind.Episode,
            _ => throw new ValidationException("The match kind must be movie, show or episode."),
        };

    private static string ToKind(ImportItemKind kind) =>
        kind switch
        {
            ImportItemKind.Movie => "movie",
            ImportItemKind.Show => "show",
            ImportItemKind.Episode => "episode",
            _ => "movie",
        };

    [GeneratedRegex("^[a-z]{2}(-[A-Z]{2})?$")]
    private static partial Regex LanguageTagPattern();
}
