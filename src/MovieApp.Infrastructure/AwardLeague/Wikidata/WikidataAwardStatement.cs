using System.Globalization;
using System.Text.Json;

namespace MovieApp.Infrastructure.AwardLeague.Wikidata;

/// <summary>
/// One "nominated for" (P1411) or "award received" (P166) statement tied to a ceremony by
/// "statement is subject of" (P805). The subject is a person, a film or a song; the optional work
/// is "for work" (P1686).
/// </summary>
public sealed record WikidataAwardStatement(
    string StatementId,
    string AwardId,
    string AwardLabel,
    WikidataItem Subject,
    WikidataItem? Work);

/// <param name="Year">Earliest publication year (P577), used to flag a wrongly linked film.</param>
public sealed record WikidataItem(
    string Id,
    string Label,
    bool IsHuman,
    int? TmdbMovieId,
    int? TmdbTvId,
    int? TmdbPersonId,
    string? ImdbId,
    int? Year)
{
    public bool IsFilmOrShow => TmdbMovieId is not null || TmdbTvId is not null || ImdbId?.StartsWith("tt", StringComparison.Ordinal) == true;
}

public static class WikidataAwardQueries
{
    public const string NominatedFor = "P1411";

    public const string AwardReceived = "P166";

    /// <summary>
    /// One row per statement. Labels fall back to "mul": many items keep their name only there.
    /// Labels are read with rdfs:label because the label service leaves them unbound under GROUP BY.
    /// Aggregates collapse items with two TMDB ids or two dates into one row.
    /// </summary>
    public static string Build(string property, string ceremonyId)
    {
        if (property is not (NominatedFor or AwardReceived))
        {
            throw new ArgumentOutOfRangeException(nameof(property));
        }

        if (!WikidataIds.IsItemId(ceremonyId))
        {
            throw new ArgumentException("Not a Wikidata item id.", nameof(ceremonyId));
        }

        return $$"""
            SELECT ?st
              (SAMPLE(?award) AS ?awardId) (SAMPLE(COALESCE(?aEn, ?aMul)) AS ?awardName)
              (SAMPLE(?subject) AS ?subjectId) (SAMPLE(COALESCE(?sEn, ?sMul)) AS ?subjectName) (SAMPLE(?human) AS ?subjectHuman)
              (SAMPLE(?sMovie) AS ?subjectTmdbMovie) (SAMPLE(?sTv) AS ?subjectTmdbTv) (SAMPLE(?sPerson) AS ?subjectTmdbPerson)
              (SAMPLE(?sImdb) AS ?subjectImdb) (MIN(YEAR(?sDate)) AS ?subjectYear)
              (SAMPLE(?work) AS ?workId) (SAMPLE(COALESCE(?wEn, ?wMul)) AS ?workName) (SAMPLE(?wHuman) AS ?workHuman)
              (SAMPLE(?wMovie) AS ?workTmdbMovie) (SAMPLE(?wTv) AS ?workTmdbTv) (SAMPLE(?wImdb) AS ?workImdb)
              (MIN(YEAR(?wDate)) AS ?workYear)
            WHERE {
              ?subject p:{{property}} ?st .
              ?st ps:{{property}} ?award ; pq:P805 wd:{{ceremonyId}} .
              OPTIONAL { ?award rdfs:label ?aEn FILTER(LANG(?aEn) = "en") }
              OPTIONAL { ?award rdfs:label ?aMul FILTER(LANG(?aMul) = "mul") }
              BIND(EXISTS { ?subject wdt:P31 wd:Q5 } AS ?human)
              OPTIONAL { ?subject rdfs:label ?sEn FILTER(LANG(?sEn) = "en") }
              OPTIONAL { ?subject rdfs:label ?sMul FILTER(LANG(?sMul) = "mul") }
              OPTIONAL { ?subject wdt:P4947 ?sMovie }
              OPTIONAL { ?subject wdt:P4983 ?sTv }
              OPTIONAL { ?subject wdt:P4985 ?sPerson }
              OPTIONAL { ?subject wdt:P345 ?sImdb }
              OPTIONAL { ?subject wdt:P577 ?sDate }
              OPTIONAL {
                ?st pq:P1686 ?work .
                BIND(EXISTS { ?work wdt:P31 wd:Q5 } AS ?wHuman)
                OPTIONAL { ?work rdfs:label ?wEn FILTER(LANG(?wEn) = "en") }
                OPTIONAL { ?work rdfs:label ?wMul FILTER(LANG(?wMul) = "mul") }
                OPTIONAL { ?work wdt:P4947 ?wMovie }
                OPTIONAL { ?work wdt:P4983 ?wTv }
                OPTIONAL { ?work wdt:P345 ?wImdb }
                OPTIONAL { ?work wdt:P577 ?wDate }
              }
            }
            GROUP BY ?st
            """;
    }
}

public static class WikidataIds
{
    public static bool IsItemId(string? value) =>
        value is { Length: > 1 and <= 15 } && value[0] == 'Q' && value[1..].All(char.IsAsciiDigit);

    /// <summary>"http://www.wikidata.org/entity/Q42" to "Q42".</summary>
    public static string FromUri(string value)
    {
        var slash = value.LastIndexOf('/');
        return slash >= 0 ? value[(slash + 1)..] : value;
    }
}

/// <summary>Reads the SPARQL JSON result of <see cref="WikidataAwardQueries.Build"/>.</summary>
public static class WikidataSparqlResultParser
{
    public static IReadOnlyList<WikidataAwardStatement> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var rows = new List<WikidataAwardStatement>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in document.RootElement.GetProperty("results").GetProperty("bindings").EnumerateArray())
        {
            var statement = Text(binding, "st");
            var awardId = Text(binding, "awardId");
            var subjectId = Text(binding, "subjectId");
            if (statement is null || awardId is null || subjectId is null || !seen.Add(statement))
            {
                continue;
            }

            var subject = new WikidataItem(
                WikidataIds.FromUri(subjectId),
                Label(binding, "subjectName", subjectId),
                Bool(binding, "subjectHuman"),
                Int(binding, "subjectTmdbMovie"),
                Int(binding, "subjectTmdbTv"),
                Int(binding, "subjectTmdbPerson"),
                Text(binding, "subjectImdb"),
                Int(binding, "subjectYear"));

            var workId = Text(binding, "workId");
            var work = workId is null
                ? null
                : new WikidataItem(
                    WikidataIds.FromUri(workId),
                    Label(binding, "workName", workId),
                    Bool(binding, "workHuman"),
                    Int(binding, "workTmdbMovie"),
                    Int(binding, "workTmdbTv"),
                    null,
                    Text(binding, "workImdb"),
                    Int(binding, "workYear"));

            rows.Add(new WikidataAwardStatement(
                WikidataIds.FromUri(statement),
                WikidataIds.FromUri(awardId),
                Label(binding, "awardName", awardId),
                subject,
                work));
        }

        return rows;
    }

    private static string? Text(JsonElement binding, string name) =>
        binding.TryGetProperty(name, out var cell) && cell.TryGetProperty("value", out var value)
            ? value.GetString()
            : null;

    /// <summary>The label service answers with the bare id when no label exists in any asked language.</summary>
    private static string Label(JsonElement binding, string name, string idUri)
    {
        var label = Text(binding, name);
        var id = WikidataIds.FromUri(idUri);
        return string.IsNullOrWhiteSpace(label) ? id : label.Trim();
    }

    private static bool Bool(JsonElement binding, string name) => Text(binding, name) is "true" or "1";

    private static int? Int(JsonElement binding, string name) =>
        int.TryParse(Text(binding, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
}
