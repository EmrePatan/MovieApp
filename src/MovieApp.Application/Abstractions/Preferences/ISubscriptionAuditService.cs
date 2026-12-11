namespace MovieApp.Application.Abstractions.Preferences;

/// <summary>How far back the audit looks at the watch history.</summary>
public static class SubscriptionAuditWindow
{
    /// <summary>Calendar days in the user's time zone, today included.</summary>
    public const int Days = 90;

    /// <summary>
    /// The availability job tracks titles watched since this many days before now, in UTC. One
    /// extra day covers every time zone, so the audit never asks about a title nobody checked.
    /// </summary>
    public const int TrackedDays = Days + 1;
}

/// <summary>A watchlist title leaving one of the user's platforms.</summary>
public sealed record SubscriptionAuditLeavingTitle(
    string MediaType,
    Guid Id,
    string Title,
    string? PosterPath,
    DateTime LeavesAtUtc);

/// <summary>How useful one of the user's platforms is to them. No prices: only titles.</summary>
/// <param name="RecentWatchedCount">
/// Titles watched in the window that this platform offers by subscription now. Watch history has
/// no platform, so this does not say the user watched them there.
/// </param>
/// <param name="WatchlistTitleCount">Checked watchlist titles this platform offers, as in coverage.</param>
/// <param name="ExclusiveTitleCount">Of those, titles none of the user's other platforms offer.</param>
/// <param name="LeavingSoonCount">Watchlist titles leaving this platform. Zero when the region has no leaving data.</param>
/// <param name="LeavingSoon">The next titles to leave, soonest first, at most three.</param>
public sealed record SubscriptionAuditProviderResult(
    int ProviderId,
    int RecentWatchedCount,
    int WatchlistTitleCount,
    int ExclusiveTitleCount,
    int LeavingSoonCount,
    IReadOnlyList<SubscriptionAuditLeavingTitle> LeavingSoon);

/// <summary>
/// The user's platforms measured by recent watching, the watchlist and leaving titles. Counts use
/// stored availability snapshots only; titles without one are reported apart and never guessed.
/// </summary>
/// <param name="Region">Region from the user's platform preference. Null when none is stored.</param>
/// <param name="TimeZone">Time zone the window was computed in.</param>
/// <param name="WindowDays">Length of the recent-watching window in days.</param>
/// <param name="RecentWatchedTitles">Distinct titles watched in the window with a known day.</param>
/// <param name="RecentCheckedTitles">Of those, titles with a snapshot for <paramref name="Region"/>.</param>
/// <param name="WatchlistTitles">Distinct watchlist titles, watched movies left out, as in coverage.</param>
/// <param name="WatchlistCheckedTitles">Of those, titles with a snapshot for <paramref name="Region"/>.</param>
/// <param name="OldestCheckedAtUtc">Oldest snapshot used. Null when nothing was checked.</param>
/// <param name="IsStale">True when some snapshot used is older than the coverage freshness limit.</param>
/// <param name="HasLeavingData">True when leaving-soon data was fetched for the region.</param>
/// <param name="LeavingCheckedAtUtc">Last successful fetch of the leaving list for the region.</param>
public sealed record SubscriptionAuditResult(
    string? Region,
    string TimeZone,
    int WindowDays,
    int RecentWatchedTitles,
    int RecentCheckedTitles,
    int WatchlistTitles,
    int WatchlistCheckedTitles,
    DateTime? OldestCheckedAtUtc,
    DateTime? NewestCheckedAtUtc,
    bool IsStale,
    bool HasLeavingData,
    DateTime? LeavingCheckedAtUtc,
    IReadOnlyList<SubscriptionAuditProviderResult> Providers);

public interface ISubscriptionAuditService
{
    /// <exception cref="MovieApp.Application.Exceptions.ValidationException">The time zone is unknown.</exception>
    Task<SubscriptionAuditResult> GetAsync(string? timeZoneId, CancellationToken cancellationToken = default);
}
