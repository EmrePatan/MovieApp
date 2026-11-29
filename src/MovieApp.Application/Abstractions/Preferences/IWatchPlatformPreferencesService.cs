namespace MovieApp.Application.Abstractions.Preferences;

public sealed record WatchPlatformPreferencesResult(IReadOnlyList<int> ProviderIds, string? Region = null);

public interface IWatchPlatformPreferencesService
{
    Task<WatchPlatformPreferencesResult> GetAsync(CancellationToken cancellationToken = default);

    Task<WatchPlatformPreferencesResult> UpdateAsync(
        IReadOnlyList<int> providerIds,
        string? region = null,
        CancellationToken cancellationToken = default);
}
