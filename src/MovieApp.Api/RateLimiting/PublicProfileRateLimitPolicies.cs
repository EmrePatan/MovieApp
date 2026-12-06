namespace MovieApp.Api.RateLimiting;

/// <summary>
/// The app calls the resolve endpoint directly, so the client address is real. The /u/ pages come
/// through the website worker, which does not pass the visitor's address on; they are limited at the
/// edge instead, because a per-address limit here would put every visitor in one bucket.
/// </summary>
public static class PublicProfileRateLimitPolicies
{
    public const string Resolve = "public-profile-resolve";
}
