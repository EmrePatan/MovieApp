using System.Text.RegularExpressions;
using MovieApp.Application.Common;

namespace MovieApp.Application.Services.MediaConnections;

public enum PlexExternalIdKind
{
    Tmdb,
    Imdb,
}

public readonly record struct PlexExternalId(PlexExternalIdKind Kind, string Value);

public static partial class PlexGuidParser
{
    public static IReadOnlyList<PlexExternalId> Parse(IEnumerable<string?> guids)
    {
        var results = new List<PlexExternalId>();
        foreach (var raw in guids)
        {
            if (TryParseOne(raw, out var id))
            {
                results.Add(id);
            }
        }

        return results;
    }

    public static bool TryParseOne(string? raw, out PlexExternalId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var value = raw.Trim();
        var queryIndex = value.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex >= 0)
        {
            value = value[..queryIndex];
        }

        var tmdbMatch = TmdbGuidRegex().Match(value);
        if (tmdbMatch.Success)
        {
            id = new PlexExternalId(PlexExternalIdKind.Tmdb, tmdbMatch.Groups[1].Value);
            return true;
        }

        var imdbMatch = ImdbGuidRegex().Match(value);
        if (imdbMatch.Success)
        {
            var normalized = ImdbIdNormalizer.Normalize(imdbMatch.Groups[1].Value);
            if (normalized is null)
            {
                return false;
            }

            id = new PlexExternalId(PlexExternalIdKind.Imdb, normalized);
            return true;
        }

        return false;
    }

    [GeneratedRegex(
        @"^(?:com\.plexapp\.agents\.themoviedb://|tmdb://)(\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TmdbGuidRegex();

    [GeneratedRegex(
        @"^(?:com\.plexapp\.agents\.imdb://|imdb://)(tt\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImdbGuidRegex();
}
