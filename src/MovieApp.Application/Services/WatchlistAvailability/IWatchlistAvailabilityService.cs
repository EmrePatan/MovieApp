namespace MovieApp.Application.Services.WatchlistAvailability;

public sealed record WatchlistAvailabilityRunResult(int Checked, int NotificationsCreated, int Failed);

/// <summary>Tells users when a watchlisted title arrives on a platform they subscribe to.</summary>
public interface IWatchlistAvailabilityService
{
    /// <summary>Checks the titles that have waited longest, up to <paramref name="maxTitles"/>.</summary>
    Task<WatchlistAvailabilityRunResult> RunAsync(int maxTitles, CancellationToken cancellationToken = default);
}
