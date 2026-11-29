using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MovieApp.Application.Abstractions.Providers;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>
/// Matches an import row to a provider title. A wrong match silently corrupts the library,
/// so title searches only accept an exact (normalized) title.
/// </summary>
public sealed partial class ImportTitleMatcher(IImportCatalogLookup lookup)
{
    private const string FallbackLanguage = "en-US";

    private readonly Dictionary<string, Task<ImportTitleCandidate?>> _titles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<IReadOnlyList<ImportEpisodeCandidate>>> _seasons = new(StringComparer.Ordinal);

    public async Task<ImportMatch?> MatchAsync(
        ImportItem item,
        string language,
        CancellationToken cancellationToken = default)
    {
        // Trakt (and similar) exports already carry the catalog id — skip fuzzy search.
        if (item.TmdbId is { } tmdbId)
        {
            var externalId = lookup.ToExternalId(tmdbId);
            return item.Kind switch
            {
                ImportItemKind.Episode when item.SeasonNumber is { } season && item.EpisodeNumber is { } episode =>
                    new ImportMatch(
                        ImportItemKind.Episode, externalId, item.Title, item.Year, season, episode),
                ImportItemKind.Show => new ImportMatch(ImportItemKind.Show, externalId, item.Title, item.Year),
                ImportItemKind.Movie => new ImportMatch(ImportItemKind.Movie, externalId, item.Title, item.Year),
                ImportItemKind.Unknown => new ImportMatch(ImportItemKind.Movie, externalId, item.Title, item.Year),
                _ => null,
            };
        }

        if (item.ImdbId is not null)
        {
            return await lookup.FindByImdbIdAsync(item.ImdbId, cancellationToken);
        }

        if (item.TvdbId is { } tvdbId)
        {
            var found = await lookup.FindByTvdbIdAsync(tvdbId, cancellationToken);
            if (found is null)
            {
                return null;
            }

            return item.Kind switch
            {
                ImportItemKind.Episode when item.SeasonNumber is { } season && item.EpisodeNumber is { } episode =>
                    new ImportMatch(
                        ImportItemKind.Episode,
                        found.ExternalId,
                        string.IsNullOrWhiteSpace(item.Title) || item.Title.StartsWith("TVDB ", StringComparison.Ordinal)
                            ? found.Title
                            : item.Title,
                        found.Year,
                        season,
                        episode),
                ImportItemKind.Show => new ImportMatch(
                    ImportItemKind.Show,
                    found.ExternalId,
                    string.IsNullOrWhiteSpace(item.Title) || item.Title.StartsWith("TVDB ", StringComparison.Ordinal)
                        ? found.Title
                        : item.Title,
                    found.Year),
                _ => found,
            };
        }

        return item.Kind switch
        {
            ImportItemKind.Episode => await MatchEpisodeAsync(item, language, cancellationToken),
            ImportItemKind.Show => await MatchTitleAsync(ImportItemKind.Show, item, language, cancellationToken),
            ImportItemKind.Movie => await MatchTitleAsync(ImportItemKind.Movie, item, language, cancellationToken),
            // Letterboxd lists a few miniseries among films.
            _ => await MatchTitleAsync(ImportItemKind.Movie, item, language, cancellationToken)
                ?? await MatchTitleAsync(ImportItemKind.Show, item, language, cancellationToken),
        };
    }

    private async Task<ImportMatch?> MatchTitleAsync(
        ImportItemKind kind,
        ImportItem item,
        string language,
        CancellationToken cancellationToken)
    {
        var candidate = await FindTitleAsync(kind, item.Title, item.Year, language, cancellationToken);
        return candidate is null
            ? null
            : new ImportMatch(kind, candidate.ExternalId, candidate.Title, candidate.Year);
    }

    private async Task<ImportMatch?> MatchEpisodeAsync(
        ImportItem item,
        string language,
        CancellationToken cancellationToken)
    {
        if (item.SeasonNumber is not { } seasonNumber)
        {
            return null;
        }

        if (item.EpisodeNumber is { } knownNumber && string.IsNullOrWhiteSpace(item.EpisodeTitle))
        {
            var knownShow = await FindTitleAsync(ImportItemKind.Show, item.Title, year: null, language, cancellationToken);
            return knownShow is null ? null : Episode(knownShow, seasonNumber, knownNumber);
        }

        if (string.IsNullOrWhiteSpace(item.EpisodeTitle))
        {
            return null;
        }

        var show = await FindTitleAsync(ImportItemKind.Show, item.Title, year: null, language, cancellationToken);
        if (show is null)
        {
            return null;
        }

        var wanted = Normalize(item.EpisodeTitle);
        foreach (var searchLanguage in Languages(language))
        {
            var episodes = await GetSeasonAsync(show.ExternalId, seasonNumber, searchLanguage, cancellationToken);
            var byName = episodes
                .Where(episode => episode.Name is not null && Normalize(episode.Name) == wanted)
                .ToList();
            if (byName.Count == 1)
            {
                return Episode(show, seasonNumber, byName[0].EpisodeNumber);
            }
        }

        // "Episode 4" / "4. Bölüm" placeholders carry the number itself.
        var numbered = NumberedEpisodePattern().Match(item.EpisodeTitle.Trim());
        if (numbered.Success)
        {
            var digits = numbered.Groups["before"].Success
                ? numbered.Groups["before"].Value
                : numbered.Groups["after"].Value;
            var number = int.Parse(digits, CultureInfo.InvariantCulture);
            var episodes = await GetSeasonAsync(show.ExternalId, seasonNumber, language, cancellationToken);
            if (episodes.Any(episode => episode.EpisodeNumber == number))
            {
                return Episode(show, seasonNumber, number);
            }
        }

        return null;
    }

    private static ImportMatch Episode(ImportTitleCandidate show, int seasonNumber, int episodeNumber) =>
        new(ImportItemKind.Episode, show.ExternalId, show.Title, show.Year, seasonNumber, episodeNumber);

    private Task<ImportTitleCandidate?> FindTitleAsync(
        ImportItemKind kind,
        string title,
        int? year,
        string language,
        CancellationToken cancellationToken)
    {
        var key = $"{kind}|{language}|{year}|{title}";
        if (!_titles.TryGetValue(key, out var task) || task.IsFaulted || task.IsCanceled)
        {
            task = SearchTitleAsync(kind, title, year, language, cancellationToken);
            _titles[key] = task;
        }

        return task;
    }

    private async Task<ImportTitleCandidate?> SearchTitleAsync(
        ImportItemKind kind,
        string title,
        int? year,
        string language,
        CancellationToken cancellationToken)
    {
        var wanted = Normalize(title);
        if (wanted.Length == 0)
        {
            return null;
        }

        foreach (var searchLanguage in Languages(language))
        {
            var exact = (await lookup.SearchAsync(kind, title, searchLanguage, cancellationToken))
                .Where(candidate => Normalize(candidate.Title) == wanted
                    || (candidate.OriginalTitle is not null && Normalize(candidate.OriginalTitle) == wanted))
                .ToList();

            if (year is null)
            {
                // Candidates arrive in provider relevance order.
                if (exact.Count > 0)
                {
                    return exact[0];
                }

                continue;
            }

            // Release years differ by one between sources (festival versus theatrical release).
            var match = exact.FirstOrDefault(candidate => candidate.Year == year)
                ?? exact.FirstOrDefault(candidate => candidate.Year is { } other && Math.Abs(other - year.Value) == 1);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonAsync(
        string showExternalId,
        int seasonNumber,
        string language,
        CancellationToken cancellationToken)
    {
        var key = $"{showExternalId}|{seasonNumber}|{language}";
        if (!_seasons.TryGetValue(key, out var task) || task.IsFaulted || task.IsCanceled)
        {
            task = lookup.GetSeasonEpisodesAsync(showExternalId, seasonNumber, language, cancellationToken);
            _seasons[key] = task;
        }

        return task;
    }

    private static IEnumerable<string> Languages(string language) =>
        language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? [language]
            : [language, FallbackLanguage];

    /// <summary>Case, accent and punctuation insensitive form, including Turkish dotted and dotless i.</summary>
    internal static string Normalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Replace("&", "and", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark
                || !char.IsLetterOrDigit(character))
            {
                continue;
            }

            builder.Append(character is 'ı' ? 'i' : char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    [GeneratedRegex(
        @"^(?:(?:episode|bölüm|folge|épisode|episodio|episódio|chapter)\s+(?<after>\d{1,3})|(?<before>\d{1,3})\s*\.\s*(?:bölüm|episode))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedEpisodePattern();
}
