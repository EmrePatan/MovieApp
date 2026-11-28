using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class LibraryImportJobStore(ApplicationDbContext dbContext) : ILibraryImportJobStore
{
    public Task<LibraryImportJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        dbContext.LibraryImportJobs.AsNoTracking()
            .FirstOrDefaultAsync(job => job.Id == jobId, cancellationToken);

    public Task<LibraryImportJob?> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        dbContext.LibraryImportJobs.AsNoTracking()
            .FirstOrDefaultAsync(job => job.UserId == userId, cancellationToken);

    public async Task<bool> TryAddAsync(LibraryImportJob job, CancellationToken cancellationToken = default)
    {
        dbContext.LibraryImportJobs.Add(job);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            return false;
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    public Task DeleteAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        dbContext.LibraryImportJobs.Where(job => job.Id == jobId).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<LibraryImportRowStatus, int>> CountRowsAsync(
        Guid jobId,
        CancellationToken cancellationToken = default) =>
        await dbContext.LibraryImportRows
            .Where(row => row.JobId == jobId)
            .GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);

    public async Task<(int Watched, int Ratings, int Watchlist)> CountAddedAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var rows = dbContext.LibraryImportRows.Where(row => row.JobId == jobId);
        return (
            await rows.CountAsync(row => row.AddedWatched, cancellationToken),
            await rows.CountAsync(row => row.AddedRating, cancellationToken),
            await rows.CountAsync(row => row.AddedToWatchlist, cancellationToken));
    }

    public async Task<IReadOnlyList<LibraryImportRow>> GetRowsAsync(
        Guid jobId,
        LibraryImportRowStatus status,
        int take,
        CancellationToken cancellationToken = default) =>
        await dbContext.LibraryImportRows.AsNoTracking()
            .Where(row => row.JobId == jobId && row.Status == status)
            .OrderBy(row => row.Position)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task SaveRowResultsAsync(
        Guid jobId,
        IReadOnlyList<LibraryImportRow> rows,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        foreach (var row in rows)
        {
            await dbContext.LibraryImportRows
                .Where(stored => stored.Id == row.Id)
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(stored => stored.Status, row.Status)
                        .SetProperty(stored => stored.MatchJson, row.MatchJson)
                        .SetProperty(stored => stored.AddedWatched, row.AddedWatched)
                        .SetProperty(stored => stored.AddedRating, row.AddedRating)
                        .SetProperty(stored => stored.AddedToWatchlist, row.AddedToWatchlist),
                    cancellationToken);
        }

        await dbContext.LibraryImportJobs
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(job => job.UpdatedAtUtc, utcNow),
                cancellationToken);
    }

    public async Task<bool> TryChangeStatusAsync(
        Guid jobId,
        LibraryImportJobStatus from,
        LibraryImportJobStatus to,
        DateTime utcNow,
        CancellationToken cancellationToken = default) =>
        await dbContext.LibraryImportJobs
            .Where(job => job.Id == jobId && job.Status == from)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(job => job.Status, to)
                    .SetProperty(job => job.UpdatedAtUtc, utcNow),
                cancellationToken) == 1;

    public Task<int> ResetFailedRowsAsync(
        Guid jobId,
        LibraryImportRowStatus to,
        CancellationToken cancellationToken = default) =>
        dbContext.LibraryImportRows
            .Where(row => row.JobId == jobId && row.Status == LibraryImportRowStatus.Failed)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Status, to), cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetStalledJobIdsAsync(
        DateTime untouchedSinceUtc,
        CancellationToken cancellationToken = default) =>
        await dbContext.LibraryImportJobs
            .Where(job => (job.Status == LibraryImportJobStatus.Matching
                    || job.Status == LibraryImportJobStatus.Importing)
                && job.UpdatedAtUtc < untouchedSinceUtc)
            .Select(job => job.Id)
            .ToListAsync(cancellationToken);

    public Task<int> DeleteOlderThanAsync(DateTime createdBeforeUtc, CancellationToken cancellationToken = default) =>
        dbContext.LibraryImportJobs
            .Where(job => job.CreatedAtUtc < createdBeforeUtc)
            .ExecuteDeleteAsync(cancellationToken);
}
