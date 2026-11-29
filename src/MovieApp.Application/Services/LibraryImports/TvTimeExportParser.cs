using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using MovieApp.Application.Exceptions;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>
/// Reads a TV Time GDPR export (ZIP or the CSV files inside it).
/// Shows/episodes use TheTVDB ids (<c>s_id</c>); movies are title + year only.
/// Column names come from real <c>tracking-prod-records-v2.csv</c> / <c>tracking-prod-records.csv</c> exports.
/// </summary>
public static partial class TvTimeExportParser
{
    private const int MaxZipBytes = 8 * 1024 * 1024;
    private const int MaxEntryBytes = 4 * 1024 * 1024;
    private const int MaxTitleLength = 500;
    private const int MinYear = 1900;

    public static bool LooksLikeZip(ImportFile file)
    {
        if (!TraktExportParser.LooksLikeZip(file))
        {
            return false;
        }

        try
        {
            using var archive = OpenZip(DecodeBytes(file));
            return archive.Entries.Any(entry => IsTrackedCsvName(ShortName(entry.FullName)));
        }
        catch (ValidationException)
        {
            return false;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public static bool IsTvTimeCsv(IReadOnlyList<string> header, string fileName)
    {
        var name = Path.GetFileName(fileName).ToLowerInvariant();
        var columns = new HashSet<string>(
            header.Select(column => column.Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (name.Contains("tracking-prod-records-v2", StringComparison.Ordinal)
            || (columns.Contains("key")
                && columns.Contains("s_id")
                && (columns.Contains("ep_id")
                    || columns.Contains("episode_id")
                    || columns.Contains("ep_no")
                    || columns.Contains("episode_number")
                    || columns.Contains("s_no")
                    || columns.Contains("season_number")
                    || columns.Contains("is_followed"))))
        {
            return true;
        }

        if (name.Contains("tracking-prod-records", StringComparison.Ordinal)
            && !name.Contains("tracking-prod-records-v2", StringComparison.Ordinal))
        {
            return columns.Contains("movie_name")
                || columns.Contains("entity_type")
                || (columns.Contains("key") && columns.Contains("type"));
        }

        return false;
    }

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
        var parsedAny = false;
        foreach (var entry in archive.Entries)
        {
            var shortName = ShortName(entry.FullName);
            if (!IsTrackedCsvName(shortName))
            {
                continue;
            }

            ParseCsvDocument(ReadEntry(entry), shortName, items, today, ref invalid);
            parsedAny = true;
        }

        if (!parsedAny)
        {
            throw new ValidationException(
                "Unrecognized TV Time export. Upload tracking-prod-records-v2.csv and tracking-prod-records.csv.");
        }

        sources.Add(ImportSource.TvTime);
    }

    public static void ParseCsvFile(
        ImportFile file,
        Dictionary<string, ImportItem> items,
        List<ImportSource> sources,
        DateOnly today,
        ref int invalid)
    {
        sources.Add(ImportSource.TvTime);
        ParseCsvDocument(file.Content, file.Name, items, today, ref invalid);
    }

    private static void ParseCsvDocument(
        string content,
        string fileName,
        Dictionary<string, ImportItem> items,
        DateOnly today,
        ref int invalid)
    {
        var rows = CsvReader.Read(content, ImportFileParser.MaxRows + 1);
        if (rows.Count <= 1)
        {
            return;
        }

        var columns = BuildColumns(rows[0]);
        var name = Path.GetFileName(fileName).ToLowerInvariant();
        var isMoviesFile = name.Contains("tracking-prod-records", StringComparison.Ordinal)
            && !name.Contains("tracking-prod-records-v2", StringComparison.Ordinal);

        for (var index = 1; index < rows.Count; index++)
        {
            var item = isMoviesFile
                ? ParseMovieRow(columns, rows[index], today)
                : ParseTrackingV2Row(columns, rows[index], today);
            Add(items, item, ref invalid);
        }
    }

    private static ImportItem? ParseTrackingV2Row(
        IReadOnlyDictionary<string, int> columns,
        IReadOnlyList<string> row,
        DateOnly today)
    {
        var key = Get(columns, row, "key");
        var showId = ParsePositiveInt(Get(columns, row, "s_id"));
        var title = FirstNonEmpty(
            Get(columns, row, "series_name"),
            Get(columns, row, "show_name"),
            Get(columns, row, "name"),
            showId is { } id ? $"TVDB {id}" : string.Empty);

        if (key.StartsWith("watch-episode-", StringComparison.OrdinalIgnoreCase)
            || key.StartsWith("rewatch-episode-", StringComparison.OrdinalIgnoreCase))
        {
            var season = ParsePositiveInt(
                FirstNonEmpty(
                    Get(columns, row, "s_no"),
                    Get(columns, row, "season_number"),
                    Get(columns, row, "season")));
            var episode = ParsePositiveInt(
                FirstNonEmpty(
                    Get(columns, row, "ep_no"),
                    Get(columns, row, "episode_number"),
                    Get(columns, row, "episode")));
            if (showId is null || season is null || episode is null)
            {
                return null;
            }

            return new ImportItem(
                ImportItemKind.Episode,
                title,
                SeasonNumber: season,
                EpisodeNumber: episode,
                TvdbId: showId,
                Watched: true,
                WatchedOn: ParseInstant(
                    FirstNonEmpty(Get(columns, row, "created_at"), Get(columns, row, "watched_at")),
                    today));
        }

        if (key.StartsWith("user-series-", StringComparison.OrdinalIgnoreCase))
        {
            var followed = Get(columns, row, "is_followed");
            if (!IsTrueLike(followed) || showId is null)
            {
                return null;
            }

            return new ImportItem(
                ImportItemKind.Show,
                title,
                TvdbId: showId,
                Watchlist: true);
        }

        return null;
    }

    private static ImportItem? ParseMovieRow(
        IReadOnlyDictionary<string, int> columns,
        IReadOnlyList<string> row,
        DateOnly today)
    {
        var entityType = Get(columns, row, "entity_type").ToLowerInvariant();
        if (entityType.Length > 0 && entityType != "movie")
        {
            return null;
        }

        var title = FirstNonEmpty(
            Get(columns, row, "movie_name"),
            Get(columns, row, "title"),
            Get(columns, row, "name"));
        if (title.Length == 0)
        {
            return null;
        }

        var type = Get(columns, row, "type").ToLowerInvariant();
        var key = Get(columns, row, "key").ToLowerInvariant();
        var rewatchCount = ParsePositiveInt(Get(columns, row, "rewatch_count")) ?? 0;
        var watched = type is "watch" or "rewatch"
            || key.StartsWith("watch-", StringComparison.Ordinal)
            || key.StartsWith("rewatch-", StringComparison.Ordinal)
            || rewatchCount > 0;
        var year = ParseYear(Get(columns, row, "release_date"))
            ?? ParseYear(Get(columns, row, "year"));

        return new ImportItem(
            ImportItemKind.Movie,
            title,
            year,
            Watched: watched,
            WatchedOn: watched
                ? ParseInstant(
                    FirstNonEmpty(Get(columns, row, "created_at"), Get(columns, row, "watched_at")),
                    today)
                : null,
            Watchlist: !watched);
    }

    private static void Add(Dictionary<string, ImportItem> items, ImportItem? item, ref int invalid)
    {
        if (item is null)
        {
            return;
        }

        if (item.Title.Length == 0 || item.Title.Length > MaxTitleLength)
        {
            invalid++;
            return;
        }

        var key = ImportFileParser.ItemKey(item);
        items[key] = items.TryGetValue(key, out var existing)
            ? ImportFileParser.MergeItems(existing, item)
            : item;
    }

    private static bool IsTrackedCsvName(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower is "tracking-prod-records-v2.csv" or "tracking-prod-records.csv"
            || TrackingFilePattern().IsMatch(lower);
    }

    private static Dictionary<string, int> BuildColumns(IReadOnlyList<string> header)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < header.Count; index++)
        {
            columns.TryAdd(header[index].Trim(), index);
        }

        return columns;
    }

    private static string Get(
        IReadOnlyDictionary<string, int> columns,
        IReadOnlyList<string> row,
        string name) =>
        columns.TryGetValue(name, out var index) && index < row.Count ? row[index].Trim() : string.Empty;

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (var value in values)
        {
            if (value.Length > 0)
            {
                return value;
            }
        }

        return string.Empty;
    }

    private static int? ParsePositiveInt(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;

    private static int? ParseYear(string value)
    {
        if (value.Length >= 4
            && int.TryParse(value.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            && year is > 1870 and < 2200)
        {
            return year;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var direct)
            && direct is > 1870 and < 2200
                ? direct
                : null;
    }

    private static DateOnly? ParseInstant(string value, DateOnly today)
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

    private static bool IsTrueLike(string value) =>
        value.Equals("true", StringComparison.OrdinalIgnoreCase)
        || value.Equals("1", StringComparison.OrdinalIgnoreCase)
        || value.Equals("yes", StringComparison.OrdinalIgnoreCase);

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
            throw new ValidationException("The TV Time export could not be read.");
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
            throw new ValidationException("The TV Time export could not be read.");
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

    [GeneratedRegex(@"^tracking-prod-records(?:-v2)?(?:-\d+)?\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrackingFilePattern();
}
