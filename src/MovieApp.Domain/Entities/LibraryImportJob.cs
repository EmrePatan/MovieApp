using MovieApp.Domain.Enums;

namespace MovieApp.Domain.Entities;

/// <summary>A library import the server works through in the background. One per user.</summary>
public sealed class LibraryImportJob
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public LibraryImportJobStatus Status { get; set; }

    /// <summary>Language the exported titles are written in, also used for notifications.</summary>
    public string Language { get; set; } = "en-US";

    /// <summary>Rows the files contained but that cannot be imported.</summary>
    public int SkippedCount { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Last progress. A running job that stops moving is picked up again.</summary>
    public DateTime UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;

    public ICollection<LibraryImportRow> Rows { get; set; } = [];
}

public sealed class LibraryImportRow
{
    public Guid Id { get; set; }

    public Guid JobId { get; set; }

    public int Position { get; set; }

    public LibraryImportRowStatus Status { get; set; }

    public string ItemJson { get; set; } = string.Empty;

    public string? MatchJson { get; set; }

    public bool AddedWatched { get; set; }

    public bool AddedRating { get; set; }

    public bool AddedToWatchlist { get; set; }

    public LibraryImportJob Job { get; set; } = null!;
}
