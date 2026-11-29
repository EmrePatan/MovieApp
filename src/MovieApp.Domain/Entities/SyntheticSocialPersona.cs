namespace MovieApp.Domain.Entities;

public sealed class SyntheticSocialPersona
{
    public Guid UserId { get; set; }

    /// <summary>BCP-47 content locale, e.g. tr-TR, en-US, ar-SA.</summary>
    public string Locale { get; set; } = "tr-TR";

    /// <summary>casual | cinephile | hype | dry</summary>
    public string Tone { get; set; } = "casual";

    /// <summary>local | typo | neutral | reviewish</summary>
    public string RegisterBias { get; set; } = "local";

    /// <summary>Genre lane key: drama, horror, scifi, comedy, general, …</summary>
    public string GenreLane { get; set; } = "general";

    /// <summary>Inclusive UTC hour start for activity window (0-23).</summary>
    public int ActiveHourStartUtc { get; set; }

    /// <summary>Inclusive UTC hour end for activity window (0-23).</summary>
    public int ActiveHourEndUtc { get; set; } = 23;

    public bool IsLurker { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public static SyntheticSocialPersona Create(
        Guid userId,
        string locale,
        string tone,
        string registerBias,
        string genreLane,
        int activeHourStartUtc,
        int activeHourEndUtc,
        bool isLurker,
        DateTime utcNow)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        return new SyntheticSocialPersona
        {
            UserId = userId,
            Locale = locale.Trim(),
            Tone = tone.Trim(),
            RegisterBias = registerBias.Trim(),
            GenreLane = genreLane.Trim(),
            ActiveHourStartUtc = Math.Clamp(activeHourStartUtc, 0, 23),
            ActiveHourEndUtc = Math.Clamp(activeHourEndUtc, 0, 23),
            IsLurker = isLurker,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };
    }

    public bool IsActiveAt(DateTime utcNow)
    {
        var hour = utcNow.Hour;
        if (ActiveHourStartUtc <= ActiveHourEndUtc)
        {
            return hour >= ActiveHourStartUtc && hour <= ActiveHourEndUtc;
        }

        // Window wraps midnight.
        return hour >= ActiveHourStartUtc || hour <= ActiveHourEndUtc;
    }
}
