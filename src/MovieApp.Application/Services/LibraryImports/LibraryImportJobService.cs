using System.Text.Json;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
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

public sealed record LibraryImportReadyRowView(
    Guid Id,
    ImportItem Item,
    ImportMatch Match,
    bool YearMismatch);

public sealed record LibraryImportMatchCandidateView(
    ImportItemKind Kind,
    string ExternalId,
    string Title,
    int? Year);

public sealed record LibraryImportNotFoundRowView(Guid Id, ImportItem Item);

public sealed record LibraryImportJobView(
    Guid Id,
    LibraryImportJobStatus Status,
    int Total,
    int Processed,
    int Pending,
    int Ready,
    int Imported,
    int AlreadyInLibrary,
    int Failed,
    int Skipped,
    int Rejected,
    int AddedWatched,
    int AddedRatings,
    int AddedToWatchlist,
    int NotFound,
    IReadOnlyList<LibraryImportNotFoundRowView> NotFoundItems,
    IReadOnlyList<LibraryImportReadyRowView> ReadyRows);

public interface ILibraryImportJobService
{
    Task<LibraryImportJobView> StartAsync(
        IReadOnlyList<ImportFile> files,
        bool netflixDayFirstHint,
        string language,
        CancellationToken cancellationToken = default);

    Task<LibraryImportJobView?> GetCurrentAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts writing the previewed rows. Optional exclusions drop matched rows first.</summary>
    Task<LibraryImportJobView> ConfirmAsync(
        Guid jobId,
        IReadOnlyList<Guid>? excludeRowIds = null,
        CancellationToken cancellationToken = default);

    Task<LibraryImportJobView> RetryFailedAsync(Guid jobId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a running job or dismisses a finished one. What was imported stays.</summary>
    Task DeleteAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<LibraryImportJobView> SetRowMatchAsync(
        Guid jobId,
        Guid rowId,
        ImportMatch match,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LibraryImportMatchCandidateView>> SearchRowMatchesAsync(
        Guid jobId,
        Guid rowId,
        string? query,
        CancellationToken cancellationToken = default);
}

public sealed class LibraryImportJobService(
    ICurrentUser currentUser,
    ILibraryImportJobStore store,
    ILibraryImportJobEnqueuer enqueuer,
    IImportCatalogLookup lookup) : ILibraryImportJobService
{
    private const int ListedRowLimit = 100;
    private const int SearchCandidateLimit = 12;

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

    public async Task<LibraryImportJobView> ConfirmAsync(
        Guid jobId,
        IReadOnlyList<Guid>? excludeRowIds = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        await RequireOwnedAsync(userId, jobId, cancellationToken);
        var utcNow = DateTime.UtcNow;

        if (excludeRowIds is { Count: > 0 })
        {
            await store.RejectMatchedRowsAsync(jobId, excludeRowIds, utcNow, cancellationToken);
        }

        // Only the first confirmation moves the job, so a double tap cannot start two runs.
        if (await store.TryChangeStatusAsync(
                jobId,
                LibraryImportJobStatus.AwaitingConfirmation,
                LibraryImportJobStatus.Importing,
                utcNow,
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

    public async Task<LibraryImportJobView> SetRowMatchAsync(
        Guid jobId,
        Guid rowId,
        ImportMatch match,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var job = await RequireOwnedAsync(userId, jobId, cancellationToken);
        if (job.Status != LibraryImportJobStatus.AwaitingConfirmation)
        {
            throw new ConflictException("Matches can only be changed while the preview is open.");
        }

        ValidateMatch(match);
        if (!await store.TrySetRowMatchAsync(
                jobId,
                rowId,
                JsonSerializer.Serialize(match),
                DateTime.UtcNow,
                cancellationToken))
        {
            throw new NotFoundException("The import row was not found.");
        }

        return await GetViewAsync(userId, cancellationToken);
    }

    public async Task<IReadOnlyList<LibraryImportMatchCandidateView>> SearchRowMatchesAsync(
        Guid jobId,
        Guid rowId,
        string? query,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var job = await RequireOwnedAsync(userId, jobId, cancellationToken);
        if (job.Status != LibraryImportJobStatus.AwaitingConfirmation)
        {
            throw new ConflictException("Matches can only be searched while the preview is open.");
        }

        var row = await store.GetRowAsync(jobId, rowId, cancellationToken)
            ?? throw new NotFoundException("The import row was not found.");
        var item = JsonSerializer.Deserialize<ImportItem>(row.ItemJson)
            ?? throw new NotFoundException("The import row was not found.");

        var search = string.IsNullOrWhiteSpace(query) ? item.Title : query.Trim();
        if (search.Length == 0)
        {
            return [];
        }

        var kinds = item.Kind switch
        {
            ImportItemKind.Movie => new[] { ImportItemKind.Movie },
            ImportItemKind.Show or ImportItemKind.Episode => new[] { ImportItemKind.Show },
            _ => new[] { ImportItemKind.Movie, ImportItemKind.Show },
        };

        var results = new List<LibraryImportMatchCandidateView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kind in kinds)
        {
            foreach (var language in Languages(job.Language))
            {
                var hits = await lookup.SearchAsync(kind, search, language, cancellationToken);
                foreach (var hit in hits)
                {
                    if (!seen.Add($"{kind}|{hit.ExternalId}"))
                    {
                        continue;
                    }

                    results.Add(new LibraryImportMatchCandidateView(
                        kind, hit.ExternalId, hit.Title, hit.Year));
                    if (results.Count >= SearchCandidateLimit)
                    {
                        return results;
                    }
                }
            }
        }

        return results;
    }

    private static void ValidateMatch(ImportMatch match)
    {
        if (string.IsNullOrWhiteSpace(match.ExternalId) || string.IsNullOrWhiteSpace(match.Title))
        {
            throw new ValidationException("Choose a catalog title to match.");
        }

        if (match.Kind is not (ImportItemKind.Movie or ImportItemKind.Show or ImportItemKind.Episode))
        {
            throw new ValidationException("The match kind must be movie, show or episode.");
        }

        if (match.Kind == ImportItemKind.Episode
            && (match.SeasonNumber is null || match.EpisodeNumber is null))
        {
            throw new ValidationException("Episode matches need a season and episode number.");
        }
    }

    private static IEnumerable<string> Languages(string language) =>
        language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? [language]
            : [language, "en-US"];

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
            job.Id, LibraryImportRowStatus.NotFound, ListedRowLimit, cancellationToken);
        var matched = await store.GetRowsAsync(
            job.Id, LibraryImportRowStatus.Matched, ListedRowLimit, cancellationToken);

        // While importing, progress is measured against the rows that were ready to import.
        var progressTotal = job.Status == LibraryImportJobStatus.Importing
            ? total
                - Count(LibraryImportRowStatus.NotFound)
                - Count(LibraryImportRowStatus.Rejected)
            : total;

        return new LibraryImportJobView(
            job.Id,
            job.Status,
            progressTotal,
            progressTotal - waiting,
            Count(LibraryImportRowStatus.Pending),
            Count(LibraryImportRowStatus.Matched),
            Count(LibraryImportRowStatus.Imported),
            Count(LibraryImportRowStatus.AlreadyInLibrary),
            Count(LibraryImportRowStatus.Failed),
            job.SkippedCount,
            Count(LibraryImportRowStatus.Rejected),
            watched,
            ratings,
            watchlist,
            Count(LibraryImportRowStatus.NotFound),
            notFound
                .Select(row => new LibraryImportNotFoundRowView(
                    row.Id, JsonSerializer.Deserialize<ImportItem>(row.ItemJson)!))
                .ToList(),
            matched.Select(ToReadyRow).Where(row => row is not null).Cast<LibraryImportReadyRowView>().ToList());
    }

    private static LibraryImportReadyRowView? ToReadyRow(LibraryImportRow row)
    {
        if (row.MatchJson is null)
        {
            return null;
        }

        var item = JsonSerializer.Deserialize<ImportItem>(row.ItemJson)!;
        var match = JsonSerializer.Deserialize<ImportMatch>(row.MatchJson)!;
        var yearMismatch = item.Year is { } itemYear
            && match.Year is { } matchYear
            && Math.Abs(itemYear - matchYear) > 1;
        return new LibraryImportReadyRowView(row.Id, item, match, yearMismatch);
    }
}
