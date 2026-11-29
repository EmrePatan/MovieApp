namespace MovieApp.Application.Services.LibraryImports;

public enum ImportSource
{
    ImdbRatings,
    ImdbWatchlist,
    LetterboxdDiary,
    LetterboxdRatings,
    LetterboxdWatched,
    LetterboxdWatchlist,
    Netflix,
    TvTime,
    Trakt,
}

public enum ImportItemKind
{
    /// <summary>The export does not say whether the title is a movie or a show.</summary>
    Unknown,
    Movie,
    Show,
    Episode,
}

/// <summary>One normalized row of a third-party export.</summary>
/// <param name="Title">Movie or show title. For episodes this is the show title.</param>
/// <param name="Rating">Already converted to the 1-10 scale.</param>
/// <param name="Watched">The row says the user watched the title.</param>
/// <param name="WatchedOn">Null means the export carries no trustworthy watch date.</param>
public sealed record ImportItem(
    ImportItemKind Kind,
    string Title,
    int? Year = null,
    string? ImdbId = null,
    int? TmdbId = null,
    int? TvdbId = null,
    int? SeasonNumber = null,
    int? EpisodeNumber = null,
    string? EpisodeTitle = null,
    int? Rating = null,
    bool Watched = false,
    DateOnly? WatchedOn = null,
    bool Watchlist = false);

/// <param name="IsBase64">True for binary exports such as a Trakt ZIP.</param>
public sealed record ImportFile(string Name, string Content, bool IsBase64 = false);

public sealed record ImportParseResult(
    IReadOnlyList<ImportSource> Sources,
    IReadOnlyList<ImportItem> Items,
    int SkippedUnsupported,
    int SkippedInvalid);

/// <summary>A catalog title resolved for an import row.</summary>
/// <param name="ExternalId">Provider id of the movie, or of the show for show and episode matches.</param>
public sealed record ImportMatch(
    ImportItemKind Kind,
    string ExternalId,
    string Title,
    int? Year = null,
    int? SeasonNumber = null,
    int? EpisodeNumber = null);

public sealed record ImportEntry(ImportItem Item, ImportMatch? Match = null);

public enum ImportItemStatus
{
    /// <summary>Dry run: the title was found.</summary>
    Matched,

    /// <summary>Something new was written to the library.</summary>
    Imported,

    /// <summary>Everything in the row was already in the library.</summary>
    AlreadyInLibrary,
    NotFound,

    /// <summary>A transient error; the same row can be sent again.</summary>
    Failed,
}

public sealed record ImportItemResult(
    ImportItemStatus Status,
    ImportMatch? Match = null,
    bool AddedWatched = false,
    bool AddedRating = false,
    bool AddedToWatchlist = false);
