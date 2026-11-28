using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
            request.Files.Select(file => new ImportFile(file.Name, file.Content)).ToList(),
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
    public async Task<ActionResult<ImportJobResponse>> Confirm(Guid jobId, CancellationToken cancellationToken) =>
        Ok(ToResponse(await jobs.ConfirmAsync(jobId, cancellationToken)));

    [HttpPost("{jobId:guid}/retry")]
    [EnableRateLimiting(LibraryImportRateLimitPolicies.Start)]
    public async Task<ActionResult<ImportJobResponse>> Retry(Guid jobId, CancellationToken cancellationToken) =>
        Ok(ToResponse(await jobs.RetryFailedAsync(jobId, cancellationToken)));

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
            job.Ready,
            job.Imported,
            job.AlreadyInLibrary,
            job.Failed,
            job.Skipped,
            job.AddedWatched,
            job.AddedRatings,
            job.AddedToWatchlist,
            job.NotFound,
            job.NotFoundItems
                .Select(item => new ImportUnmatchedRowDto(
                    item.Title, item.Year, item.SeasonNumber, item.EpisodeTitle))
                .ToList());
    }

    [GeneratedRegex("^[a-z]{2}(-[A-Z]{2})?$")]
    private static partial Regex LanguageTagPattern();
}
