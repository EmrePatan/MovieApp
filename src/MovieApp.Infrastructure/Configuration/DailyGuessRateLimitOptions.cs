namespace MovieApp.Infrastructure.Configuration;

public sealed class DailyGuessRateLimitOptions
{
    public const string SectionName = "DailyGuess:RateLimit";

    public int ReadPermitLimit { get; set; } = 60;

    public int ReadWindowMinutes { get; set; } = 1;

    public int GuessPermitLimit { get; set; } = 30;

    public int GuessWindowMinutes { get; set; } = 1;

    public int SearchPermitLimit { get; set; } = 90;

    public int SearchWindowMinutes { get; set; } = 1;
}
