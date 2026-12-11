using System.Text.Json;
using System.Text.Json.Serialization;

namespace MovieApp.Application.Services.AwardLeague;

/// <summary>
/// The reviewable file an ops person edits before anything reaches members. Written by the Wikidata
/// import or by hand. Catalog links are TMDB ids, so the same file works against any environment.
/// Array order is display order.
/// </summary>
public sealed class AwardEventDefinition
{
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? WikidataId { get; set; }

    public DateTime CeremonyAtUtc { get; set; }

    public DateTime PredictionsLockAtUtc { get; set; }

    public List<AwardCategoryDefinition> Categories { get; set; } = [];

    /// <summary>Things the importer could not decide. Informational; apply ignores it.</summary>
    public List<string> Warnings { get; set; } = [];
}

public static class AwardCategoryKinds
{
    /// <summary>Nominees are films, shows or songs; people are listed as credits.</summary>
    public const string Work = "work";

    /// <summary>Nominees are people, each with the work they were nominated for.</summary>
    public const string Person = "person";
}

public sealed class AwardCategoryDefinition
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int Points { get; set; } = 1;

    public string Kind { get; set; } = AwardCategoryKinds.Work;

    public string? WikidataAwardId { get; set; }

    public List<AwardNomineeDefinition> Nominees { get; set; } = [];
}

public sealed class AwardNomineeDefinition
{
    /// <summary>Stable inside the category. Leave empty in a hand-written file to derive it from the ids or the name.</summary>
    public string? Key { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string? Subtitle { get; set; }

    public int? TmdbMovieId { get; set; }

    public int? TmdbTvId { get; set; }

    public int? TmdbPersonId { get; set; }

    public int? ForWorkTmdbMovieId { get; set; }

    public int? ForWorkTmdbTvId { get; set; }

    /// <summary>Kept for the reviewer; apply does not use it.</summary>
    public string? WikidataId { get; set; }

    /// <summary>People credited on a work nominee, for the reviewer. Not stored.</summary>
    public List<string>? Credits { get; set; }
}

/// <summary>Winners for some or all categories. A category listed with no nominees clears its winners.</summary>
public sealed class AwardWinnersDefinition
{
    public string Slug { get; set; } = string.Empty;

    public List<AwardCategoryWinners> Categories { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

public sealed class AwardCategoryWinners
{
    public string Key { get; set; } = string.Empty;

    /// <summary>Nominee keys. More than one means a tie.</summary>
    public List<string> Nominees { get; set; } = [];
}

public static class AwardDefinitionJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The key apply uses for a nominee: the file's own, else one built from catalog ids, else from the name.</summary>
    public static string NomineeKey(AwardNomineeDefinition nominee)
    {
        if (!string.IsNullOrWhiteSpace(nominee.Key))
        {
            return nominee.Key.Trim().ToLowerInvariant();
        }

        if (nominee.TmdbPersonId is int person)
        {
            return nominee.ForWorkTmdbMovieId is int work
                ? $"tmdb-person-{person}-movie-{work}"
                : nominee.ForWorkTmdbTvId is int show ? $"tmdb-person-{person}-tv-{show}" : $"tmdb-person-{person}";
        }

        if (nominee.TmdbMovieId is int movie)
        {
            return $"tmdb-movie-{movie}";
        }

        if (nominee.TmdbTvId is int tv)
        {
            return $"tmdb-tv-{tv}";
        }

        return "name-" + Slugify(nominee.DisplayName);
    }

    public static string Slugify(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        var dash = false;
        foreach (var character in value.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant())
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (character is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(character);
                dash = false;
            }
            else if (!dash && builder.Length > 0)
            {
                builder.Append('-');
                dash = true;
            }
        }

        return builder.ToString().Trim('-');
    }
}
