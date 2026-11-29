using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using MovieApp.Application.Exceptions;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>
/// Reads a Trakt Settings → Data ZIP (or the JSON files inside it). No Trakt API:
/// the export already carries IMDb and TMDB ids.
/// </summary>
public static partial class TraktExportParser
{
    private const int MaxZipBytes = 8 * 1024 * 1024;
    private const int MaxEntryBytes = 4 * 1024 * 1024;
    private const int MinYear = 1900;

    public static bool LooksLikeZip(ImportFile file)
    {
        if (file.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!file.IsBase64)
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(file.Content);
            return bytes.Length >= 4
                && bytes[0] == (byte)'P'
                && bytes[1] == (byte)'K';
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static bool LooksLikeJson(ImportFile file) =>
        !file.IsBase64
        && file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        && file.Content.TrimStart().StartsWith('[');

    public static bool IsTraktCsv(IReadOnlyList<string> header) =>
        header.Any(column => column.Equals("trakt_id", StringComparison.OrdinalIgnoreCase))
        && header.Any(column => column.Equals("tmdb_id", StringComparison.OrdinalIgnoreCase))
        && header.Any(column => column.Equals("type", StringComparison.OrdinalIgnoreCase));

    public static void ParseZip(
        ImportFile file,
        Dictionary<string, ImportItem> items,
        List<ImportSource> sources,
        DateOnly today,
        ref int invalid)
    {
        var bytes = DecodeBytes(file);
        if (bytes.Length > MaxZipBytes)
        {
            throw new ValidationException("The file is too large.");
        }

        using var archive = OpenZip(bytes);
        var names = archive.Entries
            .Select(entry => entry.FullName.Replace('\\', '/'))
            .Where(name => !name.EndsWith('/'))
            .Select(name => name.Contains('/') ? name[(name.LastIndexOf('/') + 1)..] : name)
            .ToList();

        if (!names.Any(name => HistoryNamePattern().IsMatch(name)
                || PrefixedNamePattern("ratings-movies").IsMatch(name)
                || PrefixedNamePattern("watched-movies").IsMatch(name)
                || name.Equals("lists-watchlist.json", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ValidationException("Unrecognized Trakt export. Use Settings → Data → Export.");
        }

        sources.Add(ImportSource.Trakt);
        foreach (var entry in archive.Entries)
        {
            var shortName = ShortName(entry.FullName);
            if (shortName.Length == 0)
            {
                continue;
            }

            if (HistoryNamePattern().IsMatch(shortName)
                || PrefixedNamePattern("ratings-movies").IsMatch(shortName)
                || PrefixedNamePattern("ratings-shows").IsMatch(shortName)
                || PrefixedNamePattern("ratings-episodes").IsMatch(shortName)
                || PrefixedNamePattern("watched-movies").IsMatch(shortName)
                || PrefixedNamePattern("watched-shows").IsMatch(shortName)
                || shortName.Equals("lists-watchlist.json", StringComparison.OrdinalIgnoreCase))
            {
                ParseJsonDocument(ReadEntry(entry), shortName, items, today, ref invalid);
            }
        }
    }

    public static void ParseJsonFile(
        ImportFile file,
        Dictionary<string, ImportItem> items,
        List<ImportSource> sources,
        DateOnly today,
        ref int invalid)
    {
        sources.Add(ImportSource.Trakt);
        ParseJsonDocument(file.Content, file.Name, items, today, ref invalid);
    }

    public static (ImportItem? Item, bool Unsupported) ParseCsvRow(
        IReadOnlyDictionary<string, int> columns,
        IReadOnlyList<string> row,
        DateOnly today)
    {
        string Get(string name) =>
            columns.TryGetValue(name, out var index) && index < row.Count ? row[index].Trim() : string.Empty;

        var type = Get("type").ToLowerInvariant();
        var title = Get("title");
        if (title.Length == 0)
        {
            return (null, false);
        }

        var year = ParseYear(Get("year"));
        var imdb = NormalizeImdb(Get("imdb_id"));
        var tmdb = ParsePositiveInt(Get("tmdb_id"));
        var rating = ParseWholeRating(Get("rating"))
            ?? ParseWholeRating(Get("trakt_rating"));
        var ratedAt = ParseInstant(Get("rated_at"), today) ?? ParseInstant(Get("listed_at"), today);
        var season = ParsePositiveInt(Get("season_number"));
        var episode = ParsePositiveInt(Get("episode_number"));
        var episodeTitle = Get("episode_title");
        var watchlist = columns.ContainsKey("listed_at") && !columns.ContainsKey("rated_at");

        return type switch
        {
            "movie" => (new ImportItem(
                ImportItemKind.Movie,
                title,
                year,
                imdb,
                tmdb,
                Rating: rating,
                Watched: rating is not null || !watchlist,
                WatchedOn: rating is not null || !watchlist ? ratedAt : null,
                Watchlist: watchlist && rating is null), false),
            "show" => (new ImportItem(
                ImportItemKind.Show,
                title,
                year,
                imdb,
                tmdb,
                Rating: rating,
                Watched: false,
                Watchlist: watchlist), false),
            "episode" when season is not null && (episode is not null || episodeTitle.Length > 0) =>
                (new ImportItem(
                    ImportItemKind.Episode,
                    title,
                    year,
                    imdb,
                    tmdb,
                    SeasonNumber: season,
                    EpisodeNumber: episode,
                    EpisodeTitle: episodeTitle.Length > 0 ? episodeTitle : null,
                    Rating: rating,
                    Watched: true,
                    WatchedOn: ratedAt), false),
            "episode" or "season" or "person" => (null, true),
            _ => (null, false),
        };
    }

    private static void ParseJsonDocument(
        string json,
        string fileName,
        Dictionary<string, ImportItem> items,
        DateOnly today,
        ref int invalid)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new ValidationException("Unrecognized Trakt export. Use Settings → Data → Export.");
        }

        var name = Path.GetFileName(fileName).ToLowerInvariant();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            ImportItem? item = null;
            if (HistoryNamePattern().IsMatch(name) || name.StartsWith("watched-history", StringComparison.Ordinal))
            {
                item = ParseHistory(element, today);
            }
            else if (name.StartsWith("ratings-movies", StringComparison.Ordinal))
            {
                item = ParseRating(element, ImportItemKind.Movie, today);
            }
            else if (name.StartsWith("ratings-shows", StringComparison.Ordinal))
            {
                item = ParseRating(element, ImportItemKind.Show, today);
            }
            else if (name.StartsWith("ratings-episodes", StringComparison.Ordinal))
            {
                item = ParseEpisodeRating(element, today);
            }
            else if (name.StartsWith("watched-movies", StringComparison.Ordinal))
            {
                item = ParseWatchedMovie(element, today);
            }
            else if (name.StartsWith("watched-shows", StringComparison.Ordinal))
            {
                // Show-level watched progress: import each episode play when present.
                foreach (var episodeItem in ParseWatchedShow(element, today))
                {
                    Add(items, episodeItem, ref invalid);
                }

                continue;
            }
            else if (name.Equals("lists-watchlist.json", StringComparison.OrdinalIgnoreCase)
                || name.Contains("watchlist", StringComparison.Ordinal))
            {
                item = ParseWatchlist(element);
            }

            Add(items, item, ref invalid);
        }
    }

    private static void Add(Dictionary<string, ImportItem> items, ImportItem? item, ref int invalid)
    {
        if (item is null || item.Title.Length == 0 || item.Title.Length > 500)
        {
            if (item is not null)
            {
                invalid++;
            }

            return;
        }

        var key = ImportFileParser.ItemKey(item);
        items[key] = items.TryGetValue(key, out var existing) ? ImportFileParser.MergeItems(existing, item) : item;
    }

    private static ImportItem? ParseHistory(JsonElement element, DateOnly today)
    {
        var type = element.TryGetProperty("type", out var typeNode) ? typeNode.GetString() : null;
        var watchedOn = ParseInstant(
            element.TryGetProperty("watched_at", out var at) ? at.GetString() : null,
            today);

        if (string.Equals(type, "movie", StringComparison.OrdinalIgnoreCase)
            && element.TryGetProperty("movie", out var movie))
        {
            var ids = ReadIds(movie);
            return new ImportItem(
                ImportItemKind.Movie,
                Title(movie),
                Year(movie),
                ids.Imdb,
                ids.Tmdb,
                Watched: true,
                WatchedOn: watchedOn);
        }

        if (string.Equals(type, "episode", StringComparison.OrdinalIgnoreCase)
            && element.TryGetProperty("show", out var show)
            && element.TryGetProperty("episode", out var episode))
        {
            var showIds = ReadIds(show);
            var season = episode.TryGetProperty("season", out var seasonNode) ? seasonNode.GetInt32() : (int?)null;
            var number = episode.TryGetProperty("number", out var numberNode) ? numberNode.GetInt32() : (int?)null;
            if (season is null || number is null)
            {
                return null;
            }

            return new ImportItem(
                ImportItemKind.Episode,
                Title(show),
                Year(show),
                showIds.Imdb,
                showIds.Tmdb,
                SeasonNumber: season,
                EpisodeNumber: number,
                EpisodeTitle: episode.TryGetProperty("title", out var episodeTitle) ? episodeTitle.GetString() : null,
                Watched: true,
                WatchedOn: watchedOn);
        }

        return null;
    }

    private static ImportItem? ParseRating(JsonElement element, ImportItemKind kind, DateOnly today)
    {
        var nodeName = kind == ImportItemKind.Movie ? "movie" : "show";
        if (!element.TryGetProperty(nodeName, out var node))
        {
            return null;
        }

        var ids = ReadIds(node);
        var rating = element.TryGetProperty("rating", out var ratingNode) ? ratingNode.GetInt32() : (int?)null;
        if (rating is < 1 or > 10)
        {
            rating = null;
        }

        var ratedAt = ParseInstant(
            element.TryGetProperty("rated_at", out var at) ? at.GetString() : null,
            today);

        return new ImportItem(
            kind,
            Title(node),
            Year(node),
            ids.Imdb,
            ids.Tmdb,
            Rating: rating,
            // A show rating does not say which episodes were watched.
            Watched: kind == ImportItemKind.Movie && rating is not null,
            WatchedOn: kind == ImportItemKind.Movie ? ratedAt : null);
    }

    private static ImportItem? ParseEpisodeRating(JsonElement element, DateOnly today)
    {
        if (!element.TryGetProperty("show", out var show) || !element.TryGetProperty("episode", out var episode))
        {
            return null;
        }

        var showIds = ReadIds(show);
        var season = episode.TryGetProperty("season", out var seasonNode) ? seasonNode.GetInt32() : (int?)null;
        var number = episode.TryGetProperty("number", out var numberNode) ? numberNode.GetInt32() : (int?)null;
        var rating = element.TryGetProperty("rating", out var ratingNode) ? ratingNode.GetInt32() : (int?)null;
        if (season is null || number is null || rating is < 1 or > 10)
        {
            return null;
        }

        return new ImportItem(
            ImportItemKind.Episode,
            Title(show),
            Year(show),
            showIds.Imdb,
            showIds.Tmdb,
            SeasonNumber: season,
            EpisodeNumber: number,
            EpisodeTitle: episode.TryGetProperty("title", out var episodeTitle) ? episodeTitle.GetString() : null,
            Rating: rating,
            Watched: true,
            WatchedOn: ParseInstant(
                element.TryGetProperty("rated_at", out var at) ? at.GetString() : null,
                today));
    }

    private static ImportItem? ParseWatchedMovie(JsonElement element, DateOnly today)
    {
        if (!element.TryGetProperty("movie", out var movie))
        {
            return null;
        }

        var ids = ReadIds(movie);
        DateOnly? watchedOn = null;
        if (element.TryGetProperty("last_watched_at", out var last))
        {
            watchedOn = ParseInstant(last.GetString(), today);
        }

        return new ImportItem(
            ImportItemKind.Movie,
            Title(movie),
            Year(movie),
            ids.Imdb,
            ids.Tmdb,
            Watched: true,
            WatchedOn: watchedOn);
    }

    private static IEnumerable<ImportItem> ParseWatchedShow(JsonElement element, DateOnly today)
    {
        if (!element.TryGetProperty("show", out var show) || !element.TryGetProperty("seasons", out var seasons))
        {
            yield break;
        }

        var showIds = ReadIds(show);
        var showTitle = Title(show);
        var showYear = Year(show);
        foreach (var season in seasons.EnumerateArray())
        {
            var seasonNumber = season.TryGetProperty("number", out var seasonNode) ? seasonNode.GetInt32() : (int?)null;
            if (seasonNumber is null || !season.TryGetProperty("episodes", out var episodes))
            {
                continue;
            }

            foreach (var episode in episodes.EnumerateArray())
            {
                var number = episode.TryGetProperty("number", out var numberNode) ? numberNode.GetInt32() : (int?)null;
                if (number is null)
                {
                    continue;
                }

                yield return new ImportItem(
                    ImportItemKind.Episode,
                    showTitle,
                    showYear,
                    showIds.Imdb,
                    showIds.Tmdb,
                    SeasonNumber: seasonNumber,
                    EpisodeNumber: number,
                    Watched: true,
                    WatchedOn: ParseInstant(
                        episode.TryGetProperty("last_watched_at", out var at) ? at.GetString() : null,
                        today));
            }
        }
    }

    private static ImportItem? ParseWatchlist(JsonElement element)
    {
        var type = element.TryGetProperty("type", out var typeNode) ? typeNode.GetString() : null;
        if (string.Equals(type, "movie", StringComparison.OrdinalIgnoreCase) && element.TryGetProperty("movie", out var movie))
        {
            var ids = ReadIds(movie);
            return new ImportItem(ImportItemKind.Movie, Title(movie), Year(movie), ids.Imdb, ids.Tmdb, Watchlist: true);
        }

        if (string.Equals(type, "show", StringComparison.OrdinalIgnoreCase) && element.TryGetProperty("show", out var show))
        {
            var ids = ReadIds(show);
            return new ImportItem(ImportItemKind.Show, Title(show), Year(show), ids.Imdb, ids.Tmdb, Watchlist: true);
        }

        return null;
    }

    private static (string? Imdb, int? Tmdb) ReadIds(JsonElement node)
    {
        if (!node.TryGetProperty("ids", out var ids))
        {
            return (null, null);
        }

        string? imdb = null;
        if (ids.TryGetProperty("imdb", out var imdbNode))
        {
            imdb = NormalizeImdb(imdbNode.GetString());
        }

        int? tmdb = null;
        if (ids.TryGetProperty("tmdb", out var tmdbNode) && tmdbNode.ValueKind == JsonValueKind.Number)
        {
            var value = tmdbNode.GetInt32();
            if (value > 0)
            {
                tmdb = value;
            }
        }

        return (imdb, tmdb);
    }

    private static string Title(JsonElement node) =>
        node.TryGetProperty("title", out var title) ? title.GetString()?.Trim() ?? string.Empty : string.Empty;

    private static int? Year(JsonElement node) =>
        node.TryGetProperty("year", out var year) && year.ValueKind == JsonValueKind.Number
            ? year.GetInt32() is > 1870 and < 2200 ? year.GetInt32() : null
            : null;

    private static string? NormalizeImdb(string? value) =>
        value is not null && ImportFileParser.IsImdbId(value) ? value : null;

    private static DateOnly? ParseInstant(string? value, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant))
        {
            var date = DateOnly.FromDateTime(instant.UtcDateTime);
            return date.Year >= MinYear && date <= today.AddDays(1) ? date : null;
        }

        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && day.Year >= MinYear
            && day <= today.AddDays(1)
                ? day
                : null;
    }

    private static int? ParseYear(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is > 1870 and < 2200
            ? year
            : null;

    private static int? ParsePositiveInt(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;

    private static int? ParseWholeRating(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rating) && rating is >= 1 and <= 10
            ? rating
            : null;

    private static byte[] DecodeBytes(ImportFile file)
    {
        try
        {
            return file.IsBase64
                ? Convert.FromBase64String(file.Content)
                : System.Text.Encoding.UTF8.GetBytes(file.Content);
        }
        catch (FormatException)
        {
            throw new ValidationException("The Trakt export could not be read.");
        }
    }

    private static ZipArchive OpenZip(byte[] bytes)
    {
        try
        {
            return new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            throw new ValidationException("The Trakt export could not be read.");
        }
    }

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntryBytes)
        {
            throw new ValidationException("The file is too large.");
        }

        using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string ShortName(string fullName)
    {
        var name = fullName.Replace('\\', '/');
        var slash = name.LastIndexOf('/');
        return slash >= 0 ? name[(slash + 1)..] : name;
    }

    [GeneratedRegex(@"^watched-history(?:-\d+)?\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HistoryNamePattern();

    private static Regex PrefixedNamePattern(string prefix) =>
        new($"^{Regex.Escape(prefix)}(?:-\\d+)?\\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
}
