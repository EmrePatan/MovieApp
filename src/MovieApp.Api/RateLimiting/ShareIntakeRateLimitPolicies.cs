namespace MovieApp.Api.RateLimiting;

/// <summary>
/// Each resolve can call TMDB several times and import up to three titles, so it is limited per account.
/// </summary>
public static class ShareIntakeRateLimitPolicies
{
    public const string Resolve = "share-intake-resolve";
}
