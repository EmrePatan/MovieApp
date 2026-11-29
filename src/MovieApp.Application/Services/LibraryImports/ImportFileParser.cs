using System.Globalization;
using System.Text.RegularExpressions;
using MovieApp.Application.Exceptions;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>Turns IMDb, Letterboxd, Netflix, TV Time and Trakt exports into normalized import rows.</summary>
public static partial class ImportFileParser
{
    public const int MaxFiles = 12;
    public const int MaxFileCharacters = 3_000_000;
    public const int MaxRows = 20_000;
    private const int MaxTitleLength = 500;
    private const int MinYear = 1900;

    public static ImportParseResult Parse(
        IReadOnlyList<ImportFile> files,
        bool netflixDayFirstHint,
        DateOnly today)
    {
        if (files.Count is 0 or > MaxFiles)
        {
            throw new ValidationException($"Select between 1 and {MaxFiles} files.");
        }

        var sources = new List<ImportSource>();
        var items = new Dictionary<string, ImportItem>(StringComparer.Ordinal);
        var unsupported = 0;
        var invalid = 0;
        var totalRows = 0;

        foreach (var file in files)
        {
            if (file.Content.Length > MaxFileCharacters)
            {
                throw new ValidationException("The file is too large.");
            }

            if (TvTimeExportParser.LooksLikeZip(file))
            {
                TvTimeExportParser.ParseZip(file, items, sources, today, ref invalid);
                continue;
            }

            if (TraktExportParser.LooksLikeZip(file))
            {
                TraktExportParser.ParseZip(file, items, sources, today, ref invalid);
                continue;
            }

            if (TraktExportParser.LooksLikeJson(file))
            {
                TraktExportParser.ParseJsonFile(file, items, sources, today, ref invalid);
                continue;
            }

            var rows = CsvReader.Read(file.Content, MaxRows + 1);
            if (rows.Count == 0)
            {
                throw new ValidationException("The file is empty.");
            }

            totalRows += rows.Count - 1;
            if (totalRows > MaxRows)
            {
                throw new ValidationException($"A single import is limited to {MaxRows} rows.");
            }

            var table = new Table(rows);
            if (TvTimeExportParser.IsTvTimeCsv(rows[0], file.Name))
            {
                TvTimeExportParser.ParseCsvFile(file, items, sources, today, ref invalid);
                continue;
            }

            if (TraktExportParser.IsTraktCsv(rows[0]))
            {
                sources.Add(ImportSource.Trakt);
                for (var index = 1; index < rows.Count; index++)
                {
                    var (traktItem, traktUnsupported) = TraktExportParser.ParseCsvRow(table.Columns, rows[index], today);
                    if (traktUnsupported)
                    {
                        unsupported++;
                    }
                    else if (traktItem is null
                        || traktItem.Title.Length > MaxTitleLength
                        || traktItem.EpisodeTitle?.Length > MaxTitleLength)
                    {
                        invalid++;
                    }
                    else
                    {
                        var traktKey = ItemKey(traktItem);
                        items[traktKey] = items.TryGetValue(traktKey, out var existing)
                            ? MergeItems(existing, traktItem)
                            : traktItem;
                    }
                }

                continue;
            }

            var source = DetectSource(table, file.Name);
            sources.Add(source);

            var dayFirst = source == ImportSource.Netflix && DetectDayFirst(table, netflixDayFirstHint);

            for (var index = 1; index < rows.Count; index++)
            {
                var row = rows[index];
                var (item, isUnsupported) = source switch
                {
                    ImportSource.ImdbRatings => ParseImdb(table, row, watchlist: false, today),
                    ImportSource.ImdbWatchlist => ParseImdb(table, row, watchlist: true, today),
                    ImportSource.Netflix => (ParseNetflix(table, row, dayFirst, today), false),
                    _ => (ParseLetterboxd(table, row, source, today), false),
                };

                if (isUnsupported)
                {
                    unsupported++;
                }
                else if (item is null || item.Title.Length > MaxTitleLength || item.EpisodeTitle?.Length > MaxTitleLength)
                {
                    invalid++;
                }
                else
                {
                    var key = ItemKey(item);
                    items[key] = items.TryGetValue(key, out var existing) ? MergeItems(existing, item) : item;
                }
            }
        }

        if (items.Count == 0 && unsupported == 0 && invalid == 0)
        {
            throw new ValidationException("The files contain nothing that can be imported.");
        }

        return new ImportParseResult(sources, items.Values.ToList(), unsupported, invalid);
    }

    internal static bool IsImdbId(string value) => ImdbIdPattern().IsMatch(value);

    internal static string ItemKey(ImportItem item) => Key(item);

    internal static ImportItem MergeItems(ImportItem current, ImportItem next) => Merge(current, next);

    private static ImportSource DetectSource(Table table, string fileName)
    {
        var name = fileName.Trim().ToLowerInvariant();

        if (table.Has("Const") && table.Has("Title Type"))
        {
            // The watchlist and list exports lead with a Position column; the ratings export does not.
            return table.Has("Position") ? ImportSource.ImdbWatchlist : ImportSource.ImdbRatings;
        }

        if (table.Has("Letterboxd URI") && table.Has("Name"))
        {
            if (table.Has("Watched Date"))
            {
                // reviews.csv has the same watch-date columns as diary.csv.
                return ImportSource.LetterboxdDiary;
            }

            if (table.Has("Rating"))
            {
                return ImportSource.LetterboxdRatings;
            }

            // watched.csv and watchlist.csv have identical columns, so only the file name separates them.
            return name.Contains("watchlist", StringComparison.Ordinal)
                ? ImportSource.LetterboxdWatchlist
                : ImportSource.LetterboxdWatched;
        }

        if (table.ColumnCount == 2 && table.Has("Title") && table.Has("Date"))
        {
            return ImportSource.Netflix;
        }

        throw new ValidationException(
            "Unrecognized file. Upload an IMDb, Letterboxd, Netflix, TV Time or Trakt export.");
    }

    private static (ImportItem? Item, bool Unsupported) ParseImdb(
        Table table,
        IReadOnlyList<string> row,
        bool watchlist,
        DateOnly today)
    {
        var imdbId = table.Get(row, "Const");
        var title = table.Get(row, "Title");
        if (!ImdbIdPattern().IsMatch(imdbId) || title.Length == 0)
        {
            return (null, false);
        }

        // Older exports write "tvEpisode", newer ones "TV Episode".
        var type = table.Get(row, "Title Type").Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        ImportItemKind? kind = type switch
        {
            "movie" or "tvmovie" or "short" or "tvshort" or "tvspecial" or "video" => ImportItemKind.Movie,
            "tvseries" or "tvminiseries" => ImportItemKind.Show,
            "tvepisode" => ImportItemKind.Episode,
            _ => null,
        };
        if (kind is null)
        {
            return (null, true);
        }

        var year = ParseYear(table.Get(row, "Year"));
        if (watchlist)
        {
            // A single episode cannot be put on a watchlist.
            return kind == ImportItemKind.Episode
                ? (null, true)
                : (new ImportItem(kind.Value, title, year, imdbId, Watchlist: true), false);
        }

        var rating = ParseWholeRating(table.Get(row, "Your Rating"));
        if (rating is null)
        {
            return (null, false);
        }

        // Rating a whole series does not say which episodes were watched.
        var watched = kind != ImportItemKind.Show;
        return (new ImportItem(
            kind.Value,
            title,
            year,
            imdbId,
            Rating: rating,
            Watched: watched,
            WatchedOn: watched ? ParseIsoDate(table.Get(row, "Date Rated"), today) : null), false);
    }

    private static ImportItem? ParseLetterboxd(
        Table table,
        IReadOnlyList<string> row,
        ImportSource source,
        DateOnly today)
    {
        var title = table.Get(row, "Name");
        if (title.Length == 0)
        {
            return null;
        }

        var year = ParseYear(table.Get(row, "Year"));
        int? rating = null;
        if (decimal.TryParse(table.Get(row, "Rating"), NumberStyles.Number, CultureInfo.InvariantCulture, out var stars))
        {
            // Letterboxd uses 0.5-5 stars in half steps.
            var score = (int)Math.Round(stars * 2, MidpointRounding.AwayFromZero);
            rating = score is >= 1 and <= 10 ? score : null;
        }

        return source switch
        {
            ImportSource.LetterboxdWatchlist =>
                new ImportItem(ImportItemKind.Unknown, title, year, Watchlist: true),
            ImportSource.LetterboxdDiary => new ImportItem(
                ImportItemKind.Unknown, title, year, Rating: rating, Watched: true,
                WatchedOn: ParseIsoDate(table.Get(row, "Watched Date"), today)),
            ImportSource.LetterboxdRatings => new ImportItem(
                ImportItemKind.Unknown, title, year, Rating: rating, Watched: true,
                WatchedOn: ParseIsoDate(table.Get(row, "Date"), today)),
            // The date in watched.csv is when the film was ticked off, not when it was seen.
            _ => new ImportItem(ImportItemKind.Unknown, title, year, Watched: true),
        };
    }

    private static ImportItem? ParseNetflix(Table table, IReadOnlyList<string> row, bool dayFirst, DateOnly today)
    {
        var raw = table.Get(row, "Title");
        if (raw.Length == 0)
        {
            return null;
        }

        var watchedOn = ParseNetflixDate(table.Get(row, "Date"), dayFirst, today);
        var parts = raw.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        // "Show: Season 1: Episode". Titles with colons of their own keep the season marker in the middle.
        for (var index = 1; index < parts.Length - 1; index++)
        {
            var season = ParseSeasonLabel(parts[index]);
            if (season is not null)
            {
                return new ImportItem(
                    ImportItemKind.Episode,
                    string.Join(": ", parts[..index]),
                    SeasonNumber: season,
                    EpisodeTitle: string.Join(": ", parts[(index + 1)..]),
                    Watched: true,
                    WatchedOn: watchedOn);
            }
        }

        return new ImportItem(ImportItemKind.Movie, raw, Watched: true, WatchedOn: watchedOn);
    }

    internal static int? ParseSeasonLabel(string label)
    {
        if (LimitedSeriesPattern().IsMatch(label))
        {
            return 1;
        }

        var match = SeasonLabelPattern().Match(label);
        if (!match.Success)
        {
            return null;
        }

        var digits = match.Groups["before"].Success ? match.Groups["before"].Value : match.Groups["after"].Value;
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number is > 0 and < 100
                ? number
                : null;
    }

    /// <summary>Netflix writes dates in the account locale, so the order is inferred from the whole file.</summary>
    private static bool DetectDayFirst(Table table, bool hint)
    {
        for (var index = 1; index < table.Rows.Count; index++)
        {
            var value = table.Get(table.Rows[index], "Date");
            if (value.Contains('.', StringComparison.Ordinal))
            {
                return true;
            }

            var parts = value.Split('/', '-');
            if (parts.Length != 3 || parts[0].Length == 4)
            {
                continue;
            }

            if (int.TryParse(parts[0], out var first) && first > 12)
            {
                return true;
            }

            if (int.TryParse(parts[1], out var second) && second > 12)
            {
                return false;
            }
        }

        return hint;
    }

    private static DateOnly? ParseNetflixDate(string value, bool dayFirst, DateOnly today)
    {
        var parts = value.Split('/', '.', '-');
        if (parts.Length != 3
            || !int.TryParse(parts[0], out var first)
            || !int.TryParse(parts[1], out var second)
            || !int.TryParse(parts[2], out var third))
        {
            return null;
        }

        var (year, month, day) = parts[0].Length == 4
            ? (first, second, third)
            : (third < 100 ? 2000 + third : third, dayFirst ? second : first, dayFirst ? first : second);

        if (year < MinYear || year > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        return NotInFuture(new DateOnly(year, month, day), today);
    }

    private static DateOnly? ParseIsoDate(string value, DateOnly today) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        && date.Year >= MinYear
            ? NotInFuture(date, today)
            : null;

    private static DateOnly? NotInFuture(DateOnly date, DateOnly today) =>
        date > today.AddDays(1) ? null : date;

    private static int? ParseYear(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is > 1870 and < 2200
            ? year
            : null;

    private static int? ParseWholeRating(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rating) && rating is >= 1 and <= 10
            ? rating
            : null;

    private static string Key(ImportItem item) =>
        // Prefer stable catalog ids so history + ratings for the same title collapse.
        item.TmdbId is { } tmdb
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"tmdb:{tmdb}:{item.Kind}:{item.SeasonNumber}:{item.EpisodeNumber?.ToString(CultureInfo.InvariantCulture) ?? item.EpisodeTitle}")
            : item.TvdbId is { } tvdb
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"tvdb:{tvdb}:{item.Kind}:{item.SeasonNumber}:{item.EpisodeNumber?.ToString(CultureInfo.InvariantCulture) ?? item.EpisodeTitle}")
                : item.ImdbId
                    ?? string.Join(
                        '\u001f',
                        item.Kind,
                        item.Title.ToLowerInvariant(),
                        item.Year?.ToString(CultureInfo.InvariantCulture),
                        item.SeasonNumber?.ToString(CultureInfo.InvariantCulture),
                        item.EpisodeNumber?.ToString(CultureInfo.InvariantCulture),
                        item.EpisodeTitle?.ToLowerInvariant());

    /// <summary>Rewatches and the same film in several files collapse into one row with the first watch date.</summary>
    private static ImportItem Merge(ImportItem current, ImportItem next)
    {
        var watched = current.Watched || next.Watched;
        DateOnly? watchedOn = (current.WatchedOn, next.WatchedOn) switch
        {
            (null, var other) => other,
            (var value, null) => value,
            var (left, right) => left < right ? left : right,
        };

        return current with
        {
            ImdbId = current.ImdbId ?? next.ImdbId,
            TmdbId = current.TmdbId ?? next.TmdbId,
            TvdbId = current.TvdbId ?? next.TvdbId,
            EpisodeNumber = current.EpisodeNumber ?? next.EpisodeNumber,
            EpisodeTitle = current.EpisodeTitle ?? next.EpisodeTitle,
            Rating = current.Rating ?? next.Rating,
            Watched = watched,
            WatchedOn = watchedOn,
            // A title that was already watched no longer belongs on the watchlist.
            Watchlist = !watched && (current.Watchlist || next.Watchlist),
        };
    }

    private sealed class Table
    {
        private readonly Dictionary<string, int> _columns = new(StringComparer.OrdinalIgnoreCase);

        public Table(IReadOnlyList<IReadOnlyList<string>> rows)
        {
            Rows = rows;
            for (var index = 0; index < rows[0].Count; index++)
            {
                _columns.TryAdd(rows[0][index].Trim(), index);
            }
        }

        public IReadOnlyList<IReadOnlyList<string>> Rows { get; }

        public IReadOnlyDictionary<string, int> Columns => _columns;

        public int ColumnCount => _columns.Count;

        public bool Has(string column) => _columns.ContainsKey(column);

        public string Get(IReadOnlyList<string> row, string column) =>
            _columns.TryGetValue(column, out var index) && index < row.Count ? row[index].Trim() : string.Empty;
    }

    [GeneratedRegex("^tt[0-9]{5,12}$")]
    private static partial Regex ImdbIdPattern();

    [GeneratedRegex(
        @"^(?:(?:season|sezon|staffel|saison|temporada|stagione|part|bölüm|series|volume|chapter|kısım)\s+(?<after>\d{1,2})|(?<before>\d{1,2})\s*\.?\s*(?:sezon|season|kısım|bölüm))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonLabelPattern();

    [GeneratedRegex(@"^(?:limited series|mini dizi|sınırlı dizi|miniseries)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LimitedSeriesPattern();
}
