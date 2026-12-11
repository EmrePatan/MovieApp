namespace MovieApp.Application.Services.AwardLeague;

public sealed record AwardApplyReport(
    string Slug,
    bool Created,
    int CategoriesAdded,
    int CategoriesUpdated,
    int CategoriesRemoved,
    int NomineesAdded,
    int NomineesUpdated,
    int NomineesRemoved,
    IReadOnlyList<string> Warnings);

public sealed record AwardWinnersReport(string Slug, int CategoriesSet, int WinnersSet, IReadOnlyList<string> CategoriesWithoutWinner);

public sealed record AwardEventStatusReport(
    string Slug,
    string Name,
    string Status,
    DateTime CeremonyAtUtc,
    DateTime PredictionsLockAtUtc,
    int CategoryCount,
    int NomineeCount,
    int CategoriesWithWinner,
    int Players,
    int Predictions,
    DateTime? ScoredAtUtc);

/// <summary>
/// Ops-only operations behind the AwardOps tool. Not exposed over HTTP: there is no admin role.
/// Every call is safe to repeat.
/// </summary>
public interface IAwardEventAdminService
{
    /// <summary>
    /// Creates or updates the event from the file. A new event starts as Draft. Removing a nominee somebody
    /// picked is refused unless <paramref name="allowRemovingPicked"/>; winners are never changed here.
    /// </summary>
    Task<AwardApplyReport> ApplyAsync(
        AwardEventDefinition definition,
        bool allowRemovingPicked,
        CancellationToken cancellationToken = default);

    Task<AwardWinnersReport> SetWinnersAsync(AwardWinnersDefinition winners, CancellationToken cancellationToken = default);

    /// <summary>Draft to Open. Needs a future lock time and at least two nominees in every category.</summary>
    Task OpenAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>Open to Locked now, pulling the lock time back to now when it was later.</summary>
    Task LockAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the event Scored and computes results now. Needs a winner in every category unless
    /// <paramref name="allowPartial"/>. Returns the number of players scored.
    /// </summary>
    Task<int> ScoreAsync(string slug, bool allowPartial, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AwardEventStatusReport>> GetStatusAsync(string? slug, CancellationToken cancellationToken = default);

    /// <summary>Current nominees of an event in definition form, with keys, for matching winners.</summary>
    Task<AwardEventDefinition?> ExportAsync(string slug, CancellationToken cancellationToken = default);
}

public interface IAwardScoringService
{
    /// <summary>
    /// Recomputes every result of the event and replaces the old ones in one transaction. Safe to re-run.
    /// Returns the number of players scored.
    /// </summary>
    Task<int> ScoreEventAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>Moves open events past their lock time to Locked and scores events with a pending request.</summary>
    Task<AwardScoringSweep> RunDueAsync(CancellationToken cancellationToken = default);
}

public sealed record AwardScoringSweep(int EventsLocked, int EventsScored);

/// <summary>Finds or imports catalog rows for TMDB ids. Null when the provider does not know the id.</summary>
public interface IAwardCatalogResolver
{
    Task<Guid?> ResolveMovieAsync(int tmdbId, CancellationToken cancellationToken = default);

    Task<Guid?> ResolveTvShowAsync(int tmdbId, CancellationToken cancellationToken = default);

    Task<Guid?> ResolvePersonAsync(int tmdbId, CancellationToken cancellationToken = default);
}
