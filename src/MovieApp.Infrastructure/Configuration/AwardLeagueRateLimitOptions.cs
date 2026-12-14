namespace MovieApp.Infrastructure.Configuration;

public sealed class AwardLeagueRateLimitOptions
{
    public const string SectionName = "AwardLeague:RateLimit";

    public int ReadPermitLimit { get; set; } = 120;

    public int ReadWindowMinutes { get; set; } = 10;

    public int PredictPermitLimit { get; set; } = 120;

    public int PredictWindowMinutes { get; set; } = 10;
}
