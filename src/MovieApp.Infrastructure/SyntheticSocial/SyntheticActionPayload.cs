using System.Text.Json;
using System.Text.Json.Serialization;

namespace MovieApp.Infrastructure.SyntheticSocial;

internal sealed class SyntheticActionPayload
{
    public string? ContentType { get; set; }

    public Guid? ContentId { get; set; }

    public string? Title { get; set; }

    public string? Overview { get; set; }

    public string? PosterPath { get; set; }

    public int? Score { get; set; }

    public string? Text { get; set; }

    public Guid? TargetActivityId { get; set; }

    public Guid? TargetCommentId { get; set; }

    public Guid? WatchlistId { get; set; }

    public string? ListName { get; set; }

    public Guid? FollowTargetUserId { get; set; }

    public string? PopularityTier { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static SyntheticActionPayload Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SyntheticActionPayload();
        }

        return JsonSerializer.Deserialize<SyntheticActionPayload>(json, JsonOptions)
               ?? new SyntheticActionPayload();
    }
}
