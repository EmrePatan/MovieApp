namespace MovieApp.Domain.Entities;

public enum AwardEventStatus
{
    /// <summary>Being prepared by ops. Not shown to members.</summary>
    Draft = 0,

    /// <summary>Shown; picks are taken until <see cref="AwardEvent.PredictionsLockAtUtc"/>.</summary>
    Open = 1,

    /// <summary>Picks closed. Winners may be entered but are not shown yet.</summary>
    Locked = 2,

    /// <summary>Winners confirmed and results computed. Winners and the leaderboard are shown.</summary>
    Scored = 3,
}

/// <summary>
/// One award ceremony people predict, for example the 99th Academy Awards. Data comes from an ops
/// import that a person reviews; nothing imported is shown before an explicit "open".
/// </summary>
public sealed class AwardEvent
{
    public const int SlugMaxLength = 80;

    public const int NameMaxLength = 200;

    public Guid Id { get; set; }

    /// <summary>Stable lower-case id used in URLs and by the ops tool, for example "oscars-2027".</summary>
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Wikidata item of the ceremony (for example Q85315082) when there is one.</summary>
    public string? WikidataId { get; set; }

    public DateTime CeremonyAtUtc { get; set; }

    /// <summary>Picks are refused from this instant on, checked against database time.</summary>
    public DateTime PredictionsLockAtUtc { get; set; }

    public AwardEventStatus Status { get; set; }

    /// <summary>Set when winners changed or ops asked for scoring. The job scores while this is newer than <see cref="ScoredAtUtc"/>.</summary>
    public DateTime? ScoringRequestedAtUtc { get; set; }

    public DateTime? ScoredAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public List<AwardCategory> Categories { get; set; } = [];
}

/// <summary>One category of an event. <see cref="Key"/> is stable across years so the app can translate it.</summary>
public sealed class AwardCategory
{
    public const int KeyMaxLength = 80;

    public Guid Id { get; set; }

    public Guid EventId { get; set; }

    public string Key { get; set; } = string.Empty;

    /// <summary>Server-side name, used when the app has no translation for <see cref="Key"/>.</summary>
    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    /// <summary>Points for a correct pick.</summary>
    public int Points { get; set; } = 1;

    public AwardEvent Event { get; set; } = null!;

    public List<AwardNominee> Nominees { get; set; } = [];
}

/// <summary>
/// One nominee. A film category names the film; a person category names the person and the work
/// they were nominated for. Catalog links are optional: a display name always exists.
/// </summary>
public sealed class AwardNominee
{
    public const int KeyMaxLength = 120;

    public const int DisplayNameMaxLength = 300;

    public Guid Id { get; set; }

    public Guid CategoryId { get; set; }

    /// <summary>Stable id inside the category (for example "tmdb-person-6193"), so a re-import updates instead of duplicating.</summary>
    public string Key { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Second line: the work for a person, the film for a song, the people for a film.</summary>
    public string? Subtitle { get; set; }

    public Guid? MovieId { get; set; }

    public Guid? TvShowId { get; set; }

    public Guid? PersonId { get; set; }

    public Guid? ForWorkMovieId { get; set; }

    public Guid? ForWorkTvShowId { get; set; }

    public bool IsWinner { get; set; }

    public int SortOrder { get; set; }

    public AwardCategory Category { get; set; } = null!;
}

/// <summary>A member's pick in one category. One row per member and category; changing the pick updates it.</summary>
public sealed class AwardPrediction
{
    public Guid UserId { get; set; }

    public Guid CategoryId { get; set; }

    /// <summary>Copied from the category so an event's picks are read without a join.</summary>
    public Guid EventId { get; set; }

    public Guid NomineeId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>A member's computed result for a scored event. Replaced as a whole on every scoring run.</summary>
public sealed class AwardEventResult
{
    public Guid EventId { get; set; }

    public Guid UserId { get; set; }

    public int Score { get; set; }

    public int CorrectCount { get; set; }

    public int PickCount { get; set; }

    /// <summary>Competition rank: equal scores share a rank and the next rank skips (1, 1, 3).</summary>
    public int Rank { get; set; }

    /// <summary>Share of players with a lower score, 0 to 100, rounded down.</summary>
    public int Percentile { get; set; }

    public DateTime ComputedAtUtc { get; set; }
}
