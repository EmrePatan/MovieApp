using System.Security.Cryptography;
using System.Text;

namespace MovieApp.Api.RateLimiting;

public static class DailyGuessRateLimitPolicies
{
    public const string Read = "daily-guess-read";

    public const string Guess = "daily-guess-guess";

    public const string Search = "daily-guess-search";
}

internal static class DailyGuessPartitionKeyFactory
{
    internal const string PlayerHeader = "X-Daily-Player";

    /// <summary>
    /// Web players arrive through the website's proxy and can share one address, so the player key is part of
    /// the bucket. It is hashed so the raw key does not sit in the counter store.
    /// </summary>
    internal static string Create(HttpContext httpContext)
    {
        var playerKey = httpContext.Request.Headers[PlayerHeader].ToString();
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(playerKey)), 0, 12);
        return $"{ClientIpResolver.GetClientIpAddress(httpContext)}:{digest}";
    }
}
