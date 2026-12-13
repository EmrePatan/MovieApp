namespace MovieApp.Domain.Entities;

/// <summary>
/// What a shared award ballot showed when it was last shared. A copy on purpose: changing a pick
/// afterwards must not change the post until the member shares again.
/// </summary>
public sealed class AwardPickPost
{
    public Guid ActivityId { get; set; }

    public string EventSlug { get; set; } = string.Empty;

    public string EventName { get; set; } = string.Empty;

    public int TotalPicks { get; set; }

    public int CategoryCount { get; set; }

    /// <summary>JSON array of the picks on the card, in category order.</summary>
    public string Picks { get; set; } = "[]";
}
