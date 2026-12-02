using System.Security.Cryptography;
using System.Text;

namespace MovieApp.Api.RateLimiting;

public static class WatchRoomRateLimitPolicies
{
    public const string Create = "watch-room-create";

    public const string Start = "watch-room-start";

    public const string Read = "watch-room-read";

    public const string Join = "watch-room-join";

    public const string Vote = "watch-room-vote";
}

internal static class WatchRoomPartitionKeyFactory
{
    /// <summary>
    /// Web guests arrive through the website's proxy and can share an address, so the room is part of
    /// the key. The token is hashed so it does not end up in the counter store.
    /// </summary>
    internal static string Create(HttpContext httpContext)
    {
        var token = httpContext.Request.RouteValues["token"] as string ?? string.Empty;
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)), 0, 12);
        return $"{ClientIpResolver.GetClientIpAddress(httpContext)}:{digest}";
    }
}
