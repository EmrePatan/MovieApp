using System.Text.RegularExpressions;

namespace MovieApp.Api.Observability;

/// <summary>
/// A watch room invite token, watchlist share token or Plex webhook token in the path is a credential, so logs must not carry it.
/// Add every new route with a secret path segment here.
/// </summary>
internal static partial class RequestPathRedaction
{
    // "/+" also covers doubled slashes: such a request matches no route but is still logged.
    [GeneratedRegex(
        @"(?<prefix>/(?:watch|watch-api|api/+public/+watch-rooms|watchlist|api/+public/+watchlists|api/+webhooks/+plex)/+)[^/?#]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretSegment();

    internal static string Redact(string path) => SecretSegment().Replace(path, "${prefix}***");
}
