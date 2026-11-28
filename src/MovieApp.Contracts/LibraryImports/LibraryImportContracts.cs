namespace MovieApp.Contracts.LibraryImports;

public sealed record ImportFileRequest(string Name, string Content);

/// <param name="Language">Language the exported titles are written in, for example "tr-TR".</param>
public sealed record StartImportRequest(
    IReadOnlyList<ImportFileRequest> Files,
    bool NetflixDayFirst = false,
    string Language = "en-US");

/// <summary>A row that could not be matched, shown so the user knows what is missing.</summary>
public sealed record ImportUnmatchedRowDto(
    string Title,
    int? Year,
    int? SeasonNumber,
    string? EpisodeTitle);

/// <param name="Status">matching, awaitingConfirmation, importing or completed.</param>
/// <param name="Total">Rows the current step works on; <paramref name="Processed"/> of them are done.</param>
/// <param name="Ready">Rows found and waiting to be imported.</param>
/// <param name="NotFound">All unmatched rows; <paramref name="NotFoundRows"/> lists only the first ones.</param>
public sealed record ImportJobResponse(
    Guid Id,
    string Status,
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
    IReadOnlyList<ImportUnmatchedRowDto> NotFoundRows);

public sealed record CurrentImportJobResponse(ImportJobResponse? Job);
