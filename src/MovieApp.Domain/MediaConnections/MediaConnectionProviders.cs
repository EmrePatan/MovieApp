namespace MovieApp.Domain.MediaConnections;

public static class MediaConnectionProviders
{
    public const string Plex = "plex";

    public const string Jellyfin = "jellyfin";

    public static bool IsSupported(string? provider) =>
        string.Equals(provider, Plex, StringComparison.Ordinal) ||
        string.Equals(provider, Jellyfin, StringComparison.Ordinal);

    public static bool SupportsWebhookScrobble(string? provider) =>
        string.Equals(provider, Plex, StringComparison.Ordinal) ||
        string.Equals(provider, Jellyfin, StringComparison.Ordinal);

    public static string Normalize(string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        var normalized = provider.Trim().ToLowerInvariant();
        if (!IsSupported(normalized))
        {
            throw new ArgumentException($"Unsupported media connection provider '{provider}'.", nameof(provider));
        }

        return normalized;
    }
}
