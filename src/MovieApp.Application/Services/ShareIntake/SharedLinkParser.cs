using System.Globalization;
using System.Text.RegularExpressions;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.Application.Services.ShareIntake;

public enum SharedLinkSource
{
    /// <summary>Plain text such as "Heat (1995)".</summary>
    Text,

    /// <summary>One of our own catalog links.</summary>
    Catalog,
    Imdb,
    Tmdb,
    Letterboxd,
    JustWatch,
}

/// <summary>What a shared text points at. Only one of the id fields, or the title, is set.</summary>
/// <param name="Kind">Movie, Show, or Unknown when the source does not say.</param>
/// <param name="FallbackTitle">
/// A second title to try when <paramref name="Title"/> and <paramref name="Year"/> find nothing. Slugs end in
/// a year only to tell remakes apart, but "blade-runner-2049" is a title that ends in digits.
/// </param>
public sealed record SharedLinkReference(
    SharedLinkSource Source,
    ImportItemKind Kind,
    Guid? CatalogId = null,
    string? ImdbId = null,
    int? TmdbId = null,
    string? Title = null,
    int? Year = null,
    string? FallbackTitle = null);

/// <summary>
/// Reads a film or show reference out of text shared from another app. It only parses: the shared URL is
/// never fetched, so a link cannot make the server call an address of the sender's choosing.
/// </summary>
public static partial class SharedLinkParser
{
    public const int MaxTextLength = 1000;
    public const int MaxTitleLength = 200;
    private const int MaxUrlsInspected = 5;
    private const int MinYear = 1870;
    private const int MaxYear = 2100;
    private const string AppScheme = "movieapp";

    private static readonly HashSet<string> JustWatchMovieWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "movie", "film", "filme", "pelicula", "filmi", "elokuva", "filmas", "filmek", "phim",
    };

    private static readonly HashSet<string> JustWatchShowWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "tv-show", "tv-series", "serie", "series", "serie-tv", "dizi", "serial", "tv-serie", "serien", "sarja",
    };

    /// <param name="ownHosts">Hosts of our own share links, for example moviecaveapp.com.</param>
    /// <returns>Null when the text holds nothing that could name a title.</returns>
    public static SharedLinkReference? Parse(string? text, IReadOnlyCollection<string> ownHosts)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var input = text.Length > MaxTextLength ? text[..MaxTextLength] : text;
        var urls = UrlPattern().Matches(input);
        foreach (var match in urls.Take(MaxUrlsInspected))
        {
            var reference = ParseUrl(TrimUrl(match.Value), ownHosts);
            if (reference is not null)
            {
                return reference;
            }
        }

        // A link we cannot read (a boxd.it short link, an unknown site) often comes with the title.
        var remaining = UrlPattern().Replace(input, " ");
        return ParseTitleText(remaining);
    }

    private static string TrimUrl(string url) => url.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '>', '\'', '"', '’', '”');

    private static SharedLinkReference? ParseUrl(string candidate, IReadOnlyCollection<string> ownHosts)
    {
        var value = candidate.Contains("://", StringComparison.Ordinal) ? candidate : $"https://{candidate}";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (string.Equals(uri.Scheme, AppScheme, StringComparison.OrdinalIgnoreCase))
        {
            // movieapp://movie/<segment>: the host is the catalog kind.
            return ParseCatalogPath($"/{uri.Host}{uri.AbsolutePath}");
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return null;
        }

        // IdnHost is the punycode form: a look-alike Unicode host never equals an ASCII host below.
        var host = uri.IdnHost.ToLowerInvariant();
        var path = uri.AbsolutePath;

        if (ownHosts.Any(own => string.Equals(own, host, StringComparison.OrdinalIgnoreCase)
            || string.Equals($"www.{own}", host, StringComparison.OrdinalIgnoreCase)))
        {
            return ParseCatalogPath(path);
        }

        if (IsHost(host, "imdb.com"))
        {
            var imdb = ImdbPathPattern().Match(path);
            return imdb.Success
                ? new SharedLinkReference(SharedLinkSource.Imdb, ImportItemKind.Unknown, ImdbId: imdb.Groups["id"].Value.ToLowerInvariant())
                : null;
        }

        if (IsHost(host, "themoviedb.org"))
        {
            var tmdb = TmdbPathPattern().Match(path);
            if (!tmdb.Success || !int.TryParse(tmdb.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId) || tmdbId <= 0)
            {
                return null;
            }

            var kind = string.Equals(tmdb.Groups["kind"].Value, "tv", StringComparison.OrdinalIgnoreCase)
                ? ImportItemKind.Show
                : ImportItemKind.Movie;
            return new SharedLinkReference(SharedLinkSource.Tmdb, kind, TmdbId: tmdbId);
        }

        if (IsHost(host, "letterboxd.com"))
        {
            var film = LetterboxdPathPattern().Match(path);
            return film.Success
                ? FromSlug(SharedLinkSource.Letterboxd, ImportItemKind.Unknown, film.Groups["slug"].Value)
                : null;
        }

        if (IsHost(host, "justwatch.com"))
        {
            var title = JustWatchPathPattern().Match(path);
            if (!title.Success)
            {
                return null;
            }

            var word = title.Groups["type"].Value;
            var kind = JustWatchMovieWords.Contains(word)
                ? ImportItemKind.Movie
                : JustWatchShowWords.Contains(word) ? ImportItemKind.Show : (ImportItemKind?)null;
            return kind is null
                ? null
                : FromSlug(SharedLinkSource.JustWatch, kind.Value, title.Groups["slug"].Value);
        }

        // boxd.it short links redirect to the film page. Following them would mean fetching the URL.
        return null;
    }

    private static bool IsHost(string host, string domain) =>
        host == domain || host.EndsWith($".{domain}", StringComparison.Ordinal);

    private static SharedLinkReference? ParseCatalogPath(string path)
    {
        var match = CatalogPathPattern().Match(path);
        if (!match.Success)
        {
            return null;
        }

        var segment = Uri.UnescapeDataString(match.Groups["segment"].Value);
        if (!CatalogPathSegment.TryParseId(segment, out var id))
        {
            return null;
        }

        var kind = string.Equals(match.Groups["kind"].Value, "tv", StringComparison.OrdinalIgnoreCase)
            ? ImportItemKind.Show
            : ImportItemKind.Movie;
        return new SharedLinkReference(SharedLinkSource.Catalog, kind, CatalogId: id);
    }

    private static SharedLinkReference? FromSlug(SharedLinkSource source, ImportItemKind kind, string slug)
    {
        var words = Uri.UnescapeDataString(slug).Trim('-').Replace('-', ' ').Trim();
        if (words.Length == 0 || words.Length > MaxTitleLength || !words.Any(char.IsLetterOrDigit))
        {
            return null;
        }

        var withYear = TrailingYearPattern().Match(words);
        if (withYear.Success && TryYear(withYear.Groups["year"].Value, out var year))
        {
            var title = withYear.Groups["title"].Value.Trim();
            return new SharedLinkReference(source, kind, Title: title, Year: year, FallbackTitle: words);
        }

        return new SharedLinkReference(source, kind, Title: words);
    }

    private static SharedLinkReference? ParseTitleText(string text)
    {
        var line = text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Clean)
            .FirstOrDefault(value => value.Any(char.IsLetterOrDigit));
        if (line is null || line.Length > MaxTitleLength)
        {
            return null;
        }

        var withYear = ParenthesizedYearPattern().Match(line);
        if (withYear.Success && TryYear(withYear.Groups["year"].Value, out var year))
        {
            var title = Clean(withYear.Groups["title"].Value);
            if (title.Any(char.IsLetterOrDigit))
            {
                return new SharedLinkReference(SharedLinkSource.Text, ImportItemKind.Unknown, Title: title, Year: year);
            }
        }

        return new SharedLinkReference(SharedLinkSource.Text, ImportItemKind.Unknown, Title: line);
    }

    /// <summary>Drops control characters, wrapping quotes and the "- IMDb" style suffix apps add.</summary>
    private static string Clean(string value)
    {
        var withoutControls = new string(value.Where(character => !char.IsControl(character)).ToArray());
        var collapsed = WhitespacePattern().Replace(withoutControls, " ").Trim();
        var withoutSuffix = SiteSuffixPattern().Replace(collapsed, string.Empty);
        return withoutSuffix.Trim().Trim('"', '\'', '“', '”', '‘', '’', '«', '»', '-', '–', '—', '|', ':').Trim();
    }

    private static bool TryYear(string digits, out int year) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out year)
        && year is >= MinYear and <= MaxYear;

    [GeneratedRegex(
        @"(?:(?:https?|movieapp)://|(?<![\w.@/:])(?:www\.|m\.)?(?:imdb\.com|themoviedb\.org|letterboxd\.com|justwatch\.com|boxd\.it)/)[^\s<>""“”‘’]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"^/(?<kind>movie|tv)/(?<segment>[^/?#]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CatalogPathPattern();

    [GeneratedRegex(@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?title/(?<id>tt\d{7,10})(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImdbPathPattern();

    [GeneratedRegex(@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?(?<kind>movie|tv)/(?<id>\d{1,9})(?:-[^/]*)?(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TmdbPathPattern();

    /// <summary>/film/&lt;slug&gt;/ and a member's review page /&lt;user&gt;/film/&lt;slug&gt;/.</summary>
    [GeneratedRegex(@"^/(?:[^/]+/)?film/(?<slug>[^/?#]+)/?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LetterboxdPathPattern();

    [GeneratedRegex(@"^/[a-z]{2}/(?<type>[a-z-]+)/(?<slug>[^/?#]+)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JustWatchPathPattern();

    [GeneratedRegex(@"^(?<title>.+?)\s+(?<year>\d{4})$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingYearPattern();

    [GeneratedRegex(@"^(?<title>.+?)\s*\((?<year>\d{4})\)", RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesizedYearPattern();

    [GeneratedRegex(
        @"(?:\s*[-–—|:]\s*|\s+on\s+|\s+auf\s+|\s+sur\s+|\s+en\s+)(?:IMDb|Letterboxd|JustWatch|TMDB|The Movie Database(?:\s*\(TMDB\))?|Movie Cave)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SiteSuffixPattern();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespacePattern();
}
