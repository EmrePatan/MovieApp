namespace MovieApp.Infrastructure.Configuration;

public sealed class ShareIntakeRateLimitOptions
{
    public const string SectionName = "ShareIntake:RateLimit";

    /// <summary>
    /// Link resolves per account. Someone shares one title at a time, so this only stops a script from
    /// using the endpoint to drive TMDB lookups and catalog imports.
    /// </summary>
    public int ResolvePermitLimit { get; set; } = 20;

    public int ResolveWindowMinutes { get; set; } = 1;
}
