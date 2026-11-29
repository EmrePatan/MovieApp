using System.Text.Json;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>Tells the user that the background work needs them or is done.</summary>
public interface ILibraryImportNotifier
{
    Task NotifyAsync(
        LibraryImportJob job,
        LibraryImportJobStatus reached,
        int count,
        CancellationToken cancellationToken = default);
}

public interface ILibraryImportJobRunner
{
    /// <summary>
    /// Works through one chunk. True means more work is left and the job should be queued again.
    /// All progress is stored, so a run that dies is simply repeated.
    /// </summary>
    Task<bool> RunChunkAsync(Guid jobId, CancellationToken cancellationToken = default);
}

public sealed class LibraryImportJobRunner(
    ILibraryImportJobStore store,
    ILibraryImportRowProcessor processor,
    ILibraryImportNotifier notifier) : ILibraryImportJobRunner
{
    /// <summary>Small enough that other background work, such as e-mail, is not held up.</summary>
    public const int ChunkSize = 50;

    private const int SaveEvery = 10;

    public async Task<bool> RunChunkAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await store.GetAsync(jobId, cancellationToken);
        if (job is null
            || job.Status is not (LibraryImportJobStatus.Matching or LibraryImportJobStatus.Importing))
        {
            return false;
        }

        var matching = job.Status == LibraryImportJobStatus.Matching;
        var source = matching ? LibraryImportRowStatus.Pending : LibraryImportRowStatus.Matched;
        var rows = await store.GetRowsAsync(jobId, source, ChunkSize, cancellationToken);

        foreach (var batch in rows.Chunk(SaveEvery))
        {
            // The user may have cancelled while the previous batch ran.
            if (await store.GetAsync(jobId, cancellationToken) is null)
            {
                return false;
            }

            var entries = batch
                .Select(row => new ImportEntry(
                    JsonSerializer.Deserialize<ImportItem>(row.ItemJson)!,
                    row.MatchJson is null ? null : JsonSerializer.Deserialize<ImportMatch>(row.MatchJson)))
                .ToList();
            var results = await processor.ProcessAsync(
                job.UserId, entries, job.Language, dryRun: matching, cancellationToken);

            for (var index = 0; index < batch.Length; index++)
            {
                Apply(batch[index], results[index]);
            }

            await store.SaveRowResultsAsync(jobId, batch, source, DateTime.UtcNow, cancellationToken);
        }

        var counts = await store.CountRowsAsync(jobId, cancellationToken);
        if (counts.GetValueOrDefault(source) > 0)
        {
            return true;
        }

        var next = matching ? LibraryImportJobStatus.AwaitingConfirmation : LibraryImportJobStatus.Completed;
        if (await store.TryChangeStatusAsync(jobId, job.Status, next, DateTime.UtcNow, cancellationToken))
        {
            var count = counts.GetValueOrDefault(
                matching ? LibraryImportRowStatus.Matched : LibraryImportRowStatus.Imported);
            await notifier.NotifyAsync(job, next, count, cancellationToken);
        }

        return false;
    }

    private static void Apply(LibraryImportRow row, ImportItemResult result)
    {
        row.Status = result.Status switch
        {
            ImportItemStatus.Matched => LibraryImportRowStatus.Matched,
            ImportItemStatus.Imported => LibraryImportRowStatus.Imported,
            ImportItemStatus.AlreadyInLibrary => LibraryImportRowStatus.AlreadyInLibrary,
            ImportItemStatus.NotFound => LibraryImportRowStatus.NotFound,
            _ => LibraryImportRowStatus.Failed,
        };

        if (result.Match is not null)
        {
            row.MatchJson = JsonSerializer.Serialize(result.Match);
        }

        row.AddedWatched |= result.AddedWatched;
        row.AddedRating |= result.AddedRating;
        row.AddedToWatchlist |= result.AddedToWatchlist;
    }
}
