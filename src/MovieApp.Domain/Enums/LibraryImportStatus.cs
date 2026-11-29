namespace MovieApp.Domain.Enums;

public enum LibraryImportJobStatus
{
    /// <summary>Searching for the titles. Nothing is written to the library yet.</summary>
    Matching,

    /// <summary>The preview is ready and waits for the user.</summary>
    AwaitingConfirmation,

    Importing,

    Completed,
}

public enum LibraryImportRowStatus
{
    Pending,
    Matched,
    NotFound,
    Failed,
    Imported,
    AlreadyInLibrary,

    /// <summary>The user left this matched row out of the confirmed import.</summary>
    Rejected,
}
