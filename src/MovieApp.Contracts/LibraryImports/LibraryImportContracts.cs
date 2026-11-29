namespace MovieApp.Contracts.LibraryImports;

/// <param name="Encoding">Omit or "text" for CSV/JSON; "base64" for a Trakt ZIP.</param>
public sealed record ImportFileRequest(string Name, string Content, string? Encoding = null);

/// <param name="Language">Language the exported titles are written in, for example "tr-TR".</param>
public sealed record StartImportRequest(
    IReadOnlyList<ImportFileRequest> Files,
    bool NetflixDayFirst = false,
    string Language = "en-US");

/// <summary>A row that could not be matched, shown so the user knows what is missing.</summary>
public sealed record ImportUnmatchedRowDto(
    Guid Id,
    string Title,
    int? Year,
    int? SeasonNumber,
    string? EpisodeTitle);

/// <summary>A matched row the user can keep, drop or rematch before confirming.</summary>
public sealed record ImportReadyRowDto(
    Guid Id,
    string Title,
    int? Year,
    int? SeasonNumber,
    string? EpisodeTitle,
    string MatchKind,
    string MatchTitle,
    int? MatchYear,
    string MatchExternalId,
    int? MatchSeasonNumber,
    int? MatchEpisodeNumber,
    bool YearMismatch);

/// <summary>A catalog hit the user can pick when fixing a match.</summary>
public sealed record ImportMatchCandidateDto(
    string Kind,
    string ExternalId,
    string Title,
    int? Year);

/// <param name="ExcludeRowIds">Matched rows to leave out of this import. Null or empty keeps every match.</param>
public sealed record ConfirmImportRequest(IReadOnlyList<Guid>? ExcludeRowIds = null);

/// <param name="Kind">movie, show or episode.</param>
public sealed record UpdateImportRowMatchRequest(
    string Kind,
    string ExternalId,
    string Title,
    int? Year = null,
    int? SeasonNumber = null,
    int? EpisodeNumber = null);

/// <param name="Query">Optional; defaults to the export title on the row.</param>
public sealed record SearchImportMatchRequest(string? Query = null);

public sealed record SearchImportMatchResponse(IReadOnlyList<ImportMatchCandidateDto> Candidates);

/// <param name="Status">matching, awaitingConfirmation, importing or completed.</param>
/// <param name="Total">Rows the current step works on; <paramref name="Processed"/> of them are done.</param>
/// <param name="Pending">Rows still waiting to be matched.</param>
/// <param name="Ready">Rows found and waiting to be imported.</param>
/// <param name="Rejected">Matched rows the user excluded before confirm.</param>
/// <param name="NotFound">All unmatched rows; <paramref name="NotFoundRows"/> lists only the first ones.</param>
/// <param name="ReadyRows">First matched rows for preview; full count is <paramref name="Ready"/>.</param>
public sealed record ImportJobResponse(
    Guid Id,
    string Status,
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
    IReadOnlyList<ImportUnmatchedRowDto> NotFoundRows,
    IReadOnlyList<ImportReadyRowDto> ReadyRows);

public sealed record CurrentImportJobResponse(ImportJobResponse? Job);
