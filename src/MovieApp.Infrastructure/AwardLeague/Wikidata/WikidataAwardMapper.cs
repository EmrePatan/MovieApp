using System.Text.RegularExpressions;
using MovieApp.Application.Services.AwardLeague;

namespace MovieApp.Infrastructure.AwardLeague.Wikidata;

/// <summary>
/// Turns Wikidata statements into a draft a person reviews. Wikidata records nominations per person,
/// often several per nominee, and sometimes on the wrong item, so the mapper groups, drops what is
/// clearly redundant and writes a warning for everything it is not sure of. It never guesses silently.
/// </summary>
public static partial class WikidataAwardMapper
{
    private static readonly string[] AwardPrefixes =
    [
        "Academy Award for ",
        "Golden Globe Award for ",
        "BAFTA Award for ",
        "British Academy Film Award for ",
        "Primetime Emmy Award for ",
        "Screen Actors Guild Award for ",
        "Critics' Choice Movie Award for ",
    ];

    /// <summary>Wikidata names on the left, the keys the app translates on the right.</summary>
    private static readonly Dictionary<string, string> KeyAliases = new(StringComparer.Ordinal)
    {
        ["best-writing-adapted-screenplay"] = "best-adapted-screenplay",
        ["best-writing-original-screenplay"] = "best-original-screenplay",
        ["best-actor-in-a-leading-role"] = "best-actor",
        ["best-actress-in-a-leading-role"] = "best-actress",
        ["best-actor-in-a-supporting-role"] = "best-supporting-actor",
        ["best-actress-in-a-supporting-role"] = "best-supporting-actress",
        ["achievement-in-casting"] = "best-casting",
        ["best-casting"] = "best-casting",
        ["best-directing"] = "best-director",
        ["best-documentary-feature-film"] = "best-documentary-feature",
        ["best-documentary-short-subject"] = "best-documentary-short",
        ["best-documentary-short-film"] = "best-documentary-short",
        ["best-live-action-short-film"] = "best-live-action-short",
        ["best-animated-short-film"] = "best-animated-short",
        ["best-animated-feature-film"] = "best-animated-feature",
        ["best-international-feature-film"] = "best-international-feature",
        ["best-foreign-language-film"] = "best-international-feature",
        ["best-makeup-and-hairstyling"] = "best-makeup-hairstyling",
        ["best-make-up-hair"] = "best-makeup-hairstyling",
        ["best-leading-actress"] = "best-actress",
        ["best-leading-actor"] = "best-actor",
        ["best-editing"] = "best-film-editing",
        ["best-special-visual-effects"] = "best-visual-effects",
        ["best-director-motion-picture"] = "best-director",
        ["best-screenplay-motion-picture"] = "best-screenplay",
        ["best-original-score-motion-picture"] = "best-original-score",
        ["best-original-song-motion-picture"] = "best-original-song",
    };

    /// <summary>Usual telecast order, so the ballot starts with the categories people care about.</summary>
    private static readonly string[] CanonicalOrder =
    [
        "best-picture", "best-director", "best-actor", "best-actress", "best-supporting-actor",
        "best-supporting-actress", "best-original-screenplay", "best-adapted-screenplay",
        "best-international-feature", "best-animated-feature", "best-documentary-feature", "best-casting",
        "best-cinematography", "best-film-editing", "best-production-design", "best-costume-design",
        "best-makeup-hairstyling", "best-original-score", "best-original-song", "best-sound",
        "best-visual-effects", "best-animated-short", "best-live-action-short", "best-documentary-short",
    ];

    public const int MaxCreditsInSubtitle = 3;

    public static string CategoryKey(string awardLabel)
    {
        var name = CategoryName(awardLabel);
        var slug = AwardDefinitionJson.Slugify(name);
        return KeyAliases.TryGetValue(slug, out var alias) ? alias : slug;
    }

    public static string CategoryName(string awardLabel)
    {
        foreach (var prefix in AwardPrefixes)
        {
            if (awardLabel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return awardLabel[prefix.Length..].Trim();
            }
        }

        return awardLabel.Trim();
    }

    /// <summary>Acting and directing categories name a person; casting names the film.</summary>
    public static string CategoryKind(string key) =>
        PersonCategory().IsMatch(key) ? AwardCategoryKinds.Person : AwardCategoryKinds.Work;

    public static AwardEventDefinition MapNominations(
        string slug,
        string name,
        string ceremonyId,
        DateTime ceremonyAtUtc,
        DateTime predictionsLockAtUtc,
        IReadOnlyList<WikidataAwardStatement> nominations)
    {
        var definition = new AwardEventDefinition
        {
            Slug = slug,
            Name = name,
            WikidataId = ceremonyId,
            CeremonyAtUtc = ceremonyAtUtc,
            PredictionsLockAtUtc = predictionsLockAtUtc,
        };

        foreach (var award in nominations.GroupBy(statement => statement.AwardId))
        {
            var label = award.First().AwardLabel;
            var key = CategoryKey(label);
            if (definition.Categories.Any(category => category.Key == key))
            {
                definition.Warnings.Add($"{key}: two Wikidata awards map to this key ({award.Key}); only the first was kept.");
                continue;
            }

            var kind = CategoryKind(key);
            var category = new AwardCategoryDefinition
            {
                Key = key,
                Name = CategoryName(label),
                Kind = kind,
                WikidataAwardId = award.Key,
            };
            category.Nominees = kind == AwardCategoryKinds.Person
                ? MapPersonCategory(key, award.ToList(), definition.Warnings)
                : MapWorkCategory(key, award.ToList(), definition.Warnings);

            FlagOldWorks(key, category.Nominees, award.ToList(), ceremonyAtUtc.Year, definition.Warnings);
            if (category.Nominees.Count < 2)
            {
                definition.Warnings.Add($"{key}: only {category.Nominees.Count} nominee(s) found; complete it by hand before opening.");
            }

            definition.Categories.Add(category);
        }

        definition.Categories = definition.Categories
            .OrderBy(category => Array.IndexOf(CanonicalOrder, category.Key) is var index and >= 0 ? index : int.MaxValue)
            .ThenBy(category => category.Key, StringComparer.Ordinal)
            .ToList();

        // Most ceremonies use one nominee count; a category off that count usually lost or gained a row on
        // Wikidata. Best Picture may have up to ten.
        var usual = definition.Categories
            .GroupBy(category => category.Nominees.Count)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Key)
            .Select(group => group.Key)
            .FirstOrDefault();
        foreach (var category in definition.Categories.Where(category => category.Nominees.Count >= 2
            && category.Nominees.Count != usual
            && !(category.Key == "best-picture" && category.Nominees.Count <= 10)))
        {
            definition.Warnings.Add($"{category.Key}: {category.Nominees.Count} nominees where most categories have {usual}; check for a missing or extra one.");
        }

        foreach (var category in definition.Categories)
        {
            foreach (var nominee in category.Nominees.Where(nominee =>
                nominee.TmdbMovieId is null && nominee.TmdbTvId is null && nominee.TmdbPersonId is null
                && nominee.ForWorkTmdbMovieId is null && nominee.ForWorkTmdbTvId is null))
            {
                definition.Warnings.Add($"{category.Key}: '{nominee.DisplayName}' has no TMDB id; it will show without a poster.");
            }
        }

        return definition;
    }

    /// <summary>
    /// Matches "award received" statements to the nominees of <paramref name="definition"/> (a draft or an
    /// export of the stored event) by TMDB ids, falling back to the name for songs.
    /// </summary>
    public static AwardWinnersDefinition MapWinners(
        AwardEventDefinition definition,
        IReadOnlyList<WikidataAwardStatement> wins)
    {
        var result = new AwardWinnersDefinition { Slug = definition.Slug };
        var winners = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        foreach (var award in wins.GroupBy(statement => statement.AwardId))
        {
            var key = CategoryKey(award.First().AwardLabel);
            var category = definition.Categories.FirstOrDefault(row => row.Key == key);
            if (category is null)
            {
                result.Warnings.Add($"{key}: Wikidata has a winner but the event has no such category.");
                continue;
            }

            var found = winners.TryGetValue(key, out var set) ? set : winners[key] = new SortedSet<string>(StringComparer.Ordinal);
            var unmatched = new List<string>();
            foreach (var statement in award)
            {
                var match = MatchWinner(category, statement);
                if (match is null)
                {
                    unmatched.Add(Describe(statement));
                }
                else
                {
                    found.Add(AwardDefinitionJson.NomineeKey(match));
                }
            }

            if (found.Count == 0 && unmatched.Count > 0)
            {
                result.Warnings.Add($"{key}: could not match the winner ({string.Join("; ", unmatched)}).");
            }
        }

        foreach (var category in definition.Categories)
        {
            if (!winners.TryGetValue(category.Key, out var keys) || keys.Count == 0)
            {
                result.Warnings.Add($"{category.Key}: no winner on Wikidata; add it by hand.");
                continue;
            }

            if (keys.Count > 1)
            {
                result.Warnings.Add($"{category.Key}: {keys.Count} winners matched ({string.Join(", ", keys)}). Keep both only for a real tie.");
            }

            result.Categories.Add(new AwardCategoryWinners { Key = category.Key, Nominees = keys.ToList() });
        }

        return result;
    }

    private static List<AwardNomineeDefinition> MapPersonCategory(
        string key,
        List<WikidataAwardStatement> statements,
        List<string> warnings)
    {
        var nominees = new List<AwardNomineeDefinition>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in statements.Where(statement => statement.Subject.IsHuman))
        {
            var work = statement.Work is { IsHuman: false } candidate ? candidate : null;
            if (!seen.Add($"{statement.Subject.Id}|{work?.Id}"))
            {
                continue;
            }

            nominees.Add(new AwardNomineeDefinition
            {
                DisplayName = statement.Subject.Label,
                Subtitle = work?.Label,
                TmdbPersonId = statement.Subject.TmdbPersonId,
                ForWorkTmdbMovieId = work?.TmdbMovieId,
                ForWorkTmdbTvId = work?.TmdbTvId,
                WikidataId = statement.Subject.Id,
            });
        }

        // A film item in a person category is the "win attached to the film" pattern. It is redundant
        // when a person was nominated for that film; otherwise the person is missing and someone must add them.
        foreach (var statement in statements.Where(statement => !statement.Subject.IsHuman))
        {
            var film = statement.Subject;
            var covered = nominees.Any(nominee =>
                (film.TmdbMovieId is not null && nominee.ForWorkTmdbMovieId == film.TmdbMovieId)
                || (film.TmdbTvId is not null && nominee.ForWorkTmdbTvId == film.TmdbTvId)
                || string.Equals(nominee.Subtitle, film.Label, StringComparison.OrdinalIgnoreCase));
            if (covered || !seen.Add($"film|{film.Id}"))
            {
                continue;
            }

            warnings.Add($"{key}: '{film.Label}' is nominated without a person; replace it with the person by hand.");
            nominees.Add(new AwardNomineeDefinition
            {
                DisplayName = film.Label,
                TmdbMovieId = film.TmdbMovieId,
                TmdbTvId = film.TmdbTvId,
                WikidataId = film.Id,
            });
        }

        return nominees.OrderBy(nominee => nominee.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<AwardNomineeDefinition> MapWorkCategory(
        string key,
        List<WikidataAwardStatement> statements,
        List<string> warnings)
    {
        var groups = new Dictionary<string, WorkGroup>(StringComparer.Ordinal);
        var loosePeople = new List<WikidataItem>();

        foreach (var statement in statements)
        {
            var (item, film) = GroupItem(statement);
            if (item is null)
            {
                loosePeople.Add(statement.Subject);
                continue;
            }

            if (!groups.TryGetValue(item.Id, out var group))
            {
                group = new WorkGroup(item, film);
                groups[item.Id] = group;
            }

            group.Film ??= film;
            if (statement.Subject.IsHuman)
            {
                group.People.Add(statement.Subject.Label);
            }
        }

        // Songs: Wikidata often has the songwriter twice, once for the song and once for its film. A film
        // group whose every person already sits in a non-film group (the song) is that duplicate.
        var songPeople = groups.Values
            .Where(group => !group.Item.IsFilmOrShow)
            .SelectMany(group => group.People)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups.Values.Where(group =>
            group.Item.IsFilmOrShow && group.People.Count > 0 && group.People.All(songPeople.Contains)).ToList())
        {
            groups.Remove(group.Item.Id);
        }

        foreach (var person in loosePeople)
        {
            if (!groups.Values.Any(group => group.People.Contains(person.Label)))
            {
                warnings.Add($"{key}: '{person.Label}' is nominated without a work; add the nominee by hand if one is missing.");
            }
        }

        return groups.Values
            .Select(group =>
            {
                var isSong = !group.Item.IsFilmOrShow;
                var credits = group.People.OrderBy(person => person, StringComparer.OrdinalIgnoreCase).ToList();
                return new AwardNomineeDefinition
                {
                    DisplayName = group.Item.Label,
                    Subtitle = isSong ? group.Film?.Label ?? CreditLine(credits) : CreditLine(credits),
                    TmdbMovieId = isSong ? null : group.Item.TmdbMovieId,
                    TmdbTvId = isSong ? null : group.Item.TmdbTvId,
                    ForWorkTmdbMovieId = isSong ? group.Film?.TmdbMovieId : null,
                    ForWorkTmdbTvId = isSong ? group.Film?.TmdbTvId : null,
                    WikidataId = group.Item.Id,
                    Credits = credits.Count == 0 ? null : credits,
                };
            })
            .OrderBy(nominee => nominee.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// What a statement nominates in a work category, and the film that goes with it. Null when a person
    /// is named with no work.
    /// </summary>
    private static (WikidataItem? Item, WikidataItem? Film) GroupItem(WikidataAwardStatement statement)
    {
        var subject = statement.Subject;
        var work = statement.Work is { IsHuman: false } candidate && candidate.Id != subject.Id ? candidate : null;
        if (subject.IsHuman)
        {
            return work is null ? (null, null) : (work, work.IsFilmOrShow ? work : null);
        }

        if (work is null)
        {
            return (subject, subject.IsFilmOrShow ? subject : null);
        }

        // A film with a song as its work means the song; a song with a film as its work means the song.
        return subject.IsFilmOrShow && !work.IsFilmOrShow ? (work, subject)
            : !subject.IsFilmOrShow && work.IsFilmOrShow ? (subject, work)
            : (subject, subject.IsFilmOrShow ? subject : null);
    }

    private static AwardNomineeDefinition? MatchWinner(AwardCategoryDefinition category, WikidataAwardStatement statement)
    {
        var subject = statement.Subject;
        var work = statement.Work is { IsHuman: false } candidate && candidate.Id != subject.Id ? candidate : null;

        if (category.Kind == AwardCategoryKinds.Person)
        {
            if (subject.IsHuman)
            {
                var people = category.Nominees.Where(nominee =>
                    (subject.TmdbPersonId is not null && nominee.TmdbPersonId == subject.TmdbPersonId)
                    || string.Equals(nominee.DisplayName, subject.Label, StringComparison.OrdinalIgnoreCase)).ToList();
                if (people.Count > 1 && work is not null)
                {
                    people = people.Where(nominee => SameWork(nominee, work)).ToList();
                }

                return people.Count == 1 ? people[0] : null;
            }

            var forFilm = category.Nominees.Where(nominee => SameWork(nominee, subject)).ToList();
            return forFilm.Count == 1 ? forFilm[0] : null;
        }

        var (item, film) = GroupItem(statement);
        if (item is null)
        {
            return null;
        }

        var byId = category.Nominees.Where(nominee =>
            (item.TmdbMovieId is not null && nominee.TmdbMovieId == item.TmdbMovieId)
            || (item.TmdbTvId is not null && nominee.TmdbTvId == item.TmdbTvId)).ToList();
        if (byId.Count == 1)
        {
            return byId[0];
        }

        var byName = category.Nominees.Where(nominee =>
            string.Equals(nominee.DisplayName, item.Label, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byName.Count == 1)
        {
            return byName[0];
        }

        // A song won "for" its film: the one song nominee from that film.
        if (film is not null)
        {
            var fromFilm = category.Nominees.Where(nominee => SameWork(nominee, film)).ToList();
            return fromFilm.Count == 1 ? fromFilm[0] : null;
        }

        return null;
    }

    private static bool SameWork(AwardNomineeDefinition nominee, WikidataItem work) =>
        (work.TmdbMovieId is not null && (nominee.ForWorkTmdbMovieId == work.TmdbMovieId || nominee.TmdbMovieId == work.TmdbMovieId))
        || (work.TmdbTvId is not null && (nominee.ForWorkTmdbTvId == work.TmdbTvId || nominee.TmdbTvId == work.TmdbTvId))
        || string.Equals(nominee.Subtitle, work.Label, StringComparison.OrdinalIgnoreCase);

    /// <summary>A film years older than the ceremony is usually a same-named item linked by mistake.</summary>
    private static void FlagOldWorks(
        string key,
        List<AwardNomineeDefinition> nominees,
        List<WikidataAwardStatement> statements,
        int ceremonyYear,
        List<string> warnings)
    {
        var flagged = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in statements)
        {
            foreach (var item in new[] { statement.Subject, statement.Work })
            {
                if (item is { IsHuman: false, Year: int year } && year < ceremonyYear - 3 && flagged.Add(item.Id)
                    && nominees.Any(nominee => nominee.WikidataId == item.Id || nominee.Subtitle == item.Label
                        || (item.TmdbMovieId is not null && (nominee.TmdbMovieId == item.TmdbMovieId || nominee.ForWorkTmdbMovieId == item.TmdbMovieId))))
                {
                    warnings.Add($"{key}: '{item.Label}' ({item.Id}) is from {year}; check it is the right film.");
                }
            }
        }
    }

    private static string? CreditLine(List<string> credits) =>
        credits.Count == 0
            ? null
            : credits.Count <= MaxCreditsInSubtitle
                ? string.Join(", ", credits)
                : string.Join(", ", credits.Take(MaxCreditsInSubtitle)) + $" +{credits.Count - MaxCreditsInSubtitle}";

    private static string Describe(WikidataAwardStatement statement) =>
        statement.Work is null ? $"{statement.Subject.Label} ({statement.Subject.Id})"
            : $"{statement.Subject.Label} for {statement.Work.Label}";

    [GeneratedRegex("(^|-)(actor|actress|director|directing|performance)(-|$)")]
    private static partial Regex PersonCategory();

    private sealed class WorkGroup(WikidataItem item, WikidataItem? film)
    {
        public WikidataItem Item { get; } = item;

        public WikidataItem? Film { get; set; } = film;

        public HashSet<string> People { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
