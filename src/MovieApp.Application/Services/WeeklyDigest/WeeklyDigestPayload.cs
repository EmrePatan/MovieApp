using System.Text.Json;
using System.Text.Json.Serialization;

namespace MovieApp.Application.Services.WeeklyDigest;

/// <summary>What the digest says. Stored as JSON in the notification body, sentences are built when pushed.</summary>
public sealed record WeeklyDigestPayload(
    [property: JsonPropertyName("w")] int Watched,
    [property: JsonPropertyName("lc")] int LeavingCount,
    [property: JsonPropertyName("l")] WeeklyDigestLeaving? Leaving,
    [property: JsonPropertyName("ec")] int EpisodeCount,
    [property: JsonPropertyName("es")] int EpisodeShowCount,
    [property: JsonPropertyName("s")] WeeklyDigestShow? Show,
    [property: JsonPropertyName("x")] int NewsCount = 0)
{
    public const int MaxNameLength = 40;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>A digest with nothing to act on is never sent.</summary>
    [JsonIgnore]
    public bool HasContent => LeavingCount > 0 || EpisodeCount > 0 || NewsCount > 0;

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static WeeklyDigestPayload? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<WeeklyDigestPayload>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string TrimName(string name) =>
        name.Length <= MaxNameLength ? name : string.Concat(name.AsSpan(0, MaxNameLength - 1), "…");
}

/// <summary>The title leaving soonest. <see cref="Type"/> is "movie" or "tv".</summary>
public sealed record WeeklyDigestLeaving(
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("v")] string Service,
    [property: JsonPropertyName("d")] int Days,
    [property: JsonPropertyName("t")] string Type,
    [property: JsonPropertyName("i")] Guid Id);

/// <summary>Set only when every new episode belongs to one show.</summary>
public sealed record WeeklyDigestShow(
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("i")] Guid Id);
