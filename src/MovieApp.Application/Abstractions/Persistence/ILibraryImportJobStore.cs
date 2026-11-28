using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Abstractions.Persistence;

/// <summary>
/// Reads are untracked and writes go straight to the database: a failed import row clears the
/// change tracker, which must never lose job progress.
/// </summary>
public interface ILibraryImportJobStore
{
    Task<LibraryImportJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<LibraryImportJob?> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>False when the user already has a job.</summary>
    Task<bool> TryAddAsync(LibraryImportJob job, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<LibraryImportRowStatus, int>> CountRowsAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<(int Watched, int Ratings, int Watchlist)> CountAddedAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LibraryImportRow>> GetRowsAsync(
        Guid jobId,
        LibraryImportRowStatus status,
        int take,
        CancellationToken cancellationToken = default);

    Task SaveRowResultsAsync(
        Guid jobId,
        IReadOnlyList<LibraryImportRow> rows,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>Moves the job only if it is still in the expected state.</summary>
    Task<bool> TryChangeStatusAsync(
        Guid jobId,
        LibraryImportJobStatus from,
        LibraryImportJobStatus to,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>Puts failed rows back in the queue of the given state.</summary>
    Task<int> ResetFailedRowsAsync(
        Guid jobId,
        LibraryImportRowStatus to,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetStalledJobIdsAsync(
        DateTime untouchedSinceUtc,
        CancellationToken cancellationToken = default);

    Task<int> DeleteOlderThanAsync(DateTime createdBeforeUtc, CancellationToken cancellationToken = default);
}
