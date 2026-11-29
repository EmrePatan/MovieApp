namespace MovieApp.Application.Models.MediaConnections;

public sealed record MediaConnectionSummaryResult(
    string Provider,
    DateTime LinkedAtUtc,
    DateTime? LastEventAtUtc);

public sealed record MediaConnectionCredentialsResult(
    string Provider,
    string WebhookPath,
    string WebhookToken,
    DateTime LinkedAtUtc);

public enum PlexWebhookHandleStatus
{
    Ignored,
    MarkedMovieWatched,
    MarkedEpisodeWatched,
    Unresolved,
}

public sealed record PlexWebhookHandleResult(PlexWebhookHandleStatus Status);
