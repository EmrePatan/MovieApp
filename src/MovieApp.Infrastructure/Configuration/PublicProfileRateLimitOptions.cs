namespace MovieApp.Infrastructure.Configuration;

public sealed class PublicProfileRateLimitOptions
{
    public const string SectionName = "PublicProfiles:RateLimit";

    /// <summary>
    /// Handle lookups per client address. The app resolves one handle per opened link, so this only
    /// stops someone walking the handle space.
    /// </summary>
    public int ResolvePermitLimit { get; set; } = 30;

    public int ResolveWindowMinutes { get; set; } = 1;
}
