namespace MovieApp.Application.Abstractions.Preferences;

/// <summary>How many watchlisted titles one of the user's platforms carries.</summary>
/// <param name="TitleCount">Checked titles this platform offers by subscription.</param>
/// <param name="ExclusiveTitleCount">Of those, titles none of the user's other platforms offer.</param>
public sealed record PlatformCoverageProviderResult(int ProviderId, int TitleCount, int ExclusiveTitleCount);

/// <summary>
/// The user's watchlist measured against their platforms, from stored availability snapshots.
/// Counts cover checked titles only; unchecked ones are reported apart and never guessed.
/// </summary>
/// <param name="Region">Region from the user's platform preference. Null when none is stored.</param>
/// <param name="TotalTitles">Distinct titles in the user's own watchlists, watched movies left out.</param>
/// <param name="CheckedTitles">Titles with a snapshot for <paramref name="Region"/>.</param>
/// <param name="OnYourPlatformsTitles">Checked titles on at least one of the user's platforms.</param>
/// <param name="OnOtherPlatformsOnlyTitles">Checked titles streaming only on platforms the user lacks.</param>
/// <param name="NotStreamingTitles">Checked titles on no subscription platform in the region.</param>
/// <param name="OldestCheckedAtUtc">Oldest snapshot time used. Null when nothing was checked.</param>
/// <param name="IsStale">True when some snapshot used is older than the freshness limit.</param>
public sealed record PlatformCoverageResult(
    string? Region,
    int TotalTitles,
    int CheckedTitles,
    int OnYourPlatformsTitles,
    int OnOtherPlatformsOnlyTitles,
    int NotStreamingTitles,
    DateTime? OldestCheckedAtUtc,
    DateTime? NewestCheckedAtUtc,
    bool IsStale,
    IReadOnlyList<PlatformCoverageProviderResult> Providers);

public interface IPlatformCoverageService
{
    Task<PlatformCoverageResult> GetAsync(CancellationToken cancellationToken = default);
}
