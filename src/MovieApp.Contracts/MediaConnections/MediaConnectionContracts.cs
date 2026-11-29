namespace MovieApp.Contracts.MediaConnections;

public sealed record MediaConnectionSummaryResponse(
    string Provider,
    DateTime LinkedAtUtc,
    DateTime? LastEventAtUtc);

public sealed record MediaConnectionListResponse(IReadOnlyList<MediaConnectionSummaryResponse> Items);

public sealed record MediaConnectionCredentialsResponse(
    string Provider,
    string WebhookUrl,
    string WebhookToken,
    DateTime LinkedAtUtc);
