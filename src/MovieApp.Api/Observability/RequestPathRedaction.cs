using System.Text.RegularExpressions;

namespace MovieApp.Api.Observability;

/// <summary>A watch room invite token in the path is a credential, so logs must not carry it.</summary>
internal static partial class RequestPathRedaction
{
    [GeneratedRegex(
        @"(?<prefix>/(?:watch|watch-api|api/public/watch-rooms)/)[^/?#]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WatchRoomTokenSegment();

    internal static string Redact(string path) => WatchRoomTokenSegment().Replace(path, "${prefix}***");
}
