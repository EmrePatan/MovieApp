using System.Text.Json;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>Hands job work to whatever runs it in the background.</summary>
public interface ILibraryImportJobEnqueuer
{
    Task EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default);
}

public sealed record LibraryImportJobView(
    Guid Id,
    LibraryImportJobStatus Status,
    int Total,
    int Processed,
    int Ready,
    int Imported,
    int AlreadyInLibrary,
    int Failed,
    int Skipped,
    int AddedWatched,
    int AddedRatings,
    int AddedToWatchlist,
    int NotFound,
    IReadOnlyList<ImportItem> NotFoundItems);

public interface ILibraryImportJobService
{
    Task<LibraryImportJobView> StartAsync(
        IReadOnlyList<ImportFile> files,
        bool netflixDayFirstHint,
        string language,
        CancellationToken cancellationToken = default);

    Task<LibraryImportJobView?> GetCurrentAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts writing the previewed rows.</summary>
    Task<LibraryImportJobView> ConfirmAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<LibraryImportJobView> RetryFailedAsync(Guid jobId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a running job or dismisses a finished one. What was imported stays.</summary>
    Task DeleteAsync(Guid jobId, CancellationToken cancellationToken = default);
}

public sealed class LibraryImportJobService(
    ICurrentUser currentUser,
    ILibraryImportJobStore store,
    ILibraryImportJobEnqueuer enqueuer) : ILibraryImportJobService
{
    private const int ListedNotFoundLimit = 100;

    public async Task<LibraryImportJobView> StartAsync(
        IReadOnlyList<ImportFile> files,
        bool netflixDayFirstHint,
        string language,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var utcNow = DateTime.UtcNow;
        var parsed = ImportFileParser.Parse(files, netflixDayFirstHint, DateOnly.FromDateTime(utcNow));
        if (parsed.Items.Count == 0)
        {
            throw new ValidationException("The files contain nothing that can be imported.");
        }

        if (await store.GetForUserAsync(userId, cancellationToken) is { } previous)
        {
            if (IsRunning(previous.Status))
            {
                throw new ConflictException("An import is already running.");
            }

            await store.DeleteAsync(previous.Id, cancellationToken);
        }

        var job = new LibraryImportJob
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Status = LibraryImportJobStatus.Matching,
            Language = language,
            SkippedCount = parsed.SkippedInvalid + parsed.SkippedUnsupported,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };
        job.Rows = parsed.Items
            .Select((item, index) => new LibraryImportRow
            {
                Id = Guid.NewGuid(),
                JobId = job.Id,
                Position = index,
                Status = LibraryImportRowStatus.Pending,
                ItemJson = JsonSerializer.Serialize(item),
            })
            .ToList();

        if (!await store.TryAddAsync(job, cancellationToken))
        {
            throw new ConflictException("An import is already running.");
        }

        await enqueuer.EnqueueAsync(job.Id, cancellationToken);
        return await GetViewAsync(userId, cancellationToken);
    }

    public async Task<LibraryImportJobView?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        return await store.GetForUserAsync(userId, cancellationToken) is { } job
            ? await ToViewAsync(job, cancellationToken)
            : null;
    }

    public async Task<LibraryImportJobView> ConfirmAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        await RequireOwnedAsync(userId, jobId, cancellationToken);

        // Only the first confirmation moves the job, so a double tap cannot start two runs.
        if (await store.TryChangeStatusAsync(
                jobId,
                LibraryImportJobStatus.AwaitingConfirmation,
                LibraryImportJobStatus.Importing,
                DateTime.UtcNow,
                cancellationToken))
        {
            await enqueuer.EnqueueAsync(jobId, cancellationToken);
        }

        return await GetViewAsync(userId, cancellationToken);
    }

    public async Task<LibraryImportJobView> RetryFailedAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var job = await RequireOwnedAsync(userId, jobId, cancellationToken);
        if (job.Status != LibraryImportJobStatus.Completed
            || !(await store.CountRowsAsync(jobId, cancellationToken)).ContainsKey(LibraryImportRowStatus.Failed)
            || !await store.TryChangeStatusAsync(
                jobId,
                LibraryImportJobStatus.Completed,
                LibraryImportJobStatus.Importing,
                DateTime.UtcNow,
                cancellationToken))
        {
            return await GetViewAsync(userId, cancellationToken);
        }

        // Failed rows without a match are searched again by the same run.
        await store.ResetFailedRowsAsync(jobId, LibraryImportRowStatus.Matched, cancellationToken);
        await enqueuer.EnqueueAsync(jobId, cancellationToken);
        return await GetViewAsync(userId, cancellationToken);
    }

    public async Task DeleteAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        await RequireOwnedAsync(userId, jobId, cancellationToken);
        await store.DeleteAsync(jobId, cancellationToken);
    }

    private static bool IsRunning(LibraryImportJobStatus status) =>
        status is LibraryImportJobStatus.Matching or LibraryImportJobStatus.Importing;

    private async Task<LibraryImportJob> RequireOwnedAsync(
        Guid userId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await store.GetAsync(jobId, cancellationToken);
        return job is not null && job.UserId == userId
            ? job
            : throw new NotFoundException("The import was not found.");
    }

    private async Task<LibraryImportJobView> GetViewAsync(Guid userId, CancellationToken cancellationToken) =>
        await store.GetForUserAsync(userId, cancellationToken) is { } job
            ? await ToViewAsync(job, cancellationToken)
            : throw new NotFoundException("The import was not found.");

    private async Task<LibraryImportJobView> ToViewAsync(LibraryImportJob job, CancellationToken cancellationToken)
    {
        var counts = await store.CountRowsAsync(job.Id, cancellationToken);
        int Count(LibraryImportRowStatus status) => counts.GetValueOrDefault(status);

        var total = counts.Values.Sum();
        var waiting = job.Status switch
        {
            LibraryImportJobStatus.Matching => Count(LibraryImportRowStatus.Pending),
            LibraryImportJobStatus.Importing => Count(LibraryImportRowStatus.Matched),
            _ => 0,
        };
        var (watched, ratings, watchlist) = await store.CountAddedAsync(job.Id, cancellationToken);
        var notFound = await store.GetRowsAsync(
            job.Id, LibraryImportRowStatus.NotFound, ListedNotFoundLimit, cancellationToken);

        // While importing, progress is measured against the rows that were ready to import.
        var progressTotal = job.Status == LibraryImportJobStatus.Importing
            ? total - Count(LibraryImportRowStatus.NotFound)
            : total;

        return new LibraryImportJobView(
            job.Id,
            job.Status,
            progressTotal,
            progressTotal - waiting,
            Count(LibraryImportRowStatus.Matched),
            Count(LibraryImportRowStatus.Imported),
            Count(LibraryImportRowStatus.AlreadyInLibrary),
            Count(LibraryImportRowStatus.Failed),
            job.SkippedCount,
            watched,
            ratings,
            watchlist,
            Count(LibraryImportRowStatus.NotFound),
            notFound.Select(row => JsonSerializer.Deserialize<ImportItem>(row.ItemJson)!).ToList());
    }
}
