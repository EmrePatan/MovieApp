namespace MovieApp.Api.RateLimiting;

public static class AwardLeagueRateLimitPolicies
{
    public const string Read = "award-league-read";

    /// <summary>Per account. A full ballot is a few dozen taps; changing minds is allowed, a script is not.</summary>
    public const string Predict = "award-league-predict";
}
