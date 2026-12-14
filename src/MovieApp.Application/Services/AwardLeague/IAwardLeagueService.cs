namespace MovieApp.Application.Services.AwardLeague;

public static class AwardEventStatusWire
{
    public const string Open = "open";
    public const string Locked = "locked";
    public const string Scored = "scored";
}

public static class AwardLeaderboardScopes
{
    public const string Global = "global";
    public const string Following = "following";

    public static bool TryParse(string? raw, out string scope)
    {
        scope = raw?.Trim().ToLowerInvariant() switch
        {
            null or "" or Global => Global,
            Following => Following,
            _ => string.Empty,
        };
        return scope.Length > 0;
    }
}

/// <summary>
/// One event as a member sees it in the list. <paramref name="Status"/> is the effective state: an open
/// event whose lock time has passed reads "locked" even before the job moves it.
/// </summary>
public sealed record AwardEventSummary(
    string Slug,
    string Name,
    string Status,
    DateTime CeremonyAtUtc,
    DateTime PredictionsLockAtUtc,
    int CategoryCount,
    int MyPickCount,
    AwardMyResult? MyResult);

public sealed record AwardMyResult(int Score, int CorrectCount, int PickCount, int Rank, int Percentile, int PlayerCount);

/// <param name="PickCount">Members who picked this nominee. Null until picks are locked.</param>
/// <param name="IsWinner">Null until the event is scored.</param>
public sealed record AwardNomineeView(
    Guid Id,
    string DisplayName,
    string? Subtitle,
    Guid? MovieId,
    Guid? TvShowId,
    Guid? PersonId,
    Guid? ForWorkMovieId,
    Guid? ForWorkTvShowId,
    string? PosterPath,
    string? ProfilePath,
    bool? IsWinner,
    int? PickCount);

public sealed record AwardCategoryView(
    string Key,
    string Name,
    int Points,
    Guid? MyNomineeId,
    int? TotalPicks,
    IReadOnlyList<AwardNomineeView> Nominees);

public sealed record AwardEventDetail(
    string Slug,
    string Name,
    string Status,
    DateTime CeremonyAtUtc,
    DateTime PredictionsLockAtUtc,
    DateTime ServerTimeUtc,
    IReadOnlyList<AwardCategoryView> Categories,
    AwardMyResult? MyResult);

public sealed record AwardPredictionSaved(string CategoryKey, Guid NomineeId);

/// <param name="User">Null for a private profile the viewer does not follow: shown as an anonymous player.</param>
public sealed record AwardLeaderboardEntry(
    int Rank,
    int Score,
    int CorrectCount,
    bool IsMe,
    AwardLeaderboardUser? User);

public sealed record AwardLeaderboardUser(Guid Id, string UserName, string DisplayName, string? AvatarUrl);

/// <param name="PlayerCount">Everyone scored in the event, private profiles included; blocked people are not subtracted.</param>
public sealed record AwardLeaderboard(
    string Scope,
    string Status,
    int PlayerCount,
    IReadOnlyList<AwardLeaderboardEntry> Entries,
    AwardMyResult? Me);

public interface IAwardLeagueService
{
    Task<IReadOnlyList<AwardEventSummary>> ListEventsAsync(CancellationToken cancellationToken = default);

    Task<AwardEventDetail> GetEventAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>Saves or changes the pick. Conflict once picks are locked; not found for an unknown event, category or nominee.</summary>
    Task<AwardPredictionSaved> PredictAsync(
        string slug,
        string categoryKey,
        Guid nomineeId,
        CancellationToken cancellationToken = default);

    Task<AwardLeaderboard> GetLeaderboardAsync(
        string slug,
        string scope,
        CancellationToken cancellationToken = default);
}
