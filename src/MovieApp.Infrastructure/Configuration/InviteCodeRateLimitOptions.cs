namespace MovieApp.Infrastructure.Configuration;

public sealed class InviteCodeRateLimitOptions
{
    public const string SectionName = "InviteCodes:RateLimit";

    public int CreatePermitLimit { get; set; } = 30;

    public int CreateWindowMinutes { get; set; } = 60;

    public int ClaimPermitLimit { get; set; } = 20;

    public int ClaimWindowMinutes { get; set; } = 10;

    public int ResolvePermitLimit { get; set; } = 30;

    public int ResolveWindowMinutes { get; set; } = 10;
}
