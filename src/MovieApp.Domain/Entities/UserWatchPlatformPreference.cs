namespace MovieApp.Domain.Entities;

/// <summary>
/// Streaming platforms the user subscribes to, as provider ids. A missing row means none selected.
/// </summary>
public sealed class UserWatchPlatformPreference
{
    public Guid UserId { get; set; }

    public List<int> ProviderIds { get; set; } = [];

    /// <summary>ISO 3166-1 country whose catalogs apply. Null until the app reports it.</summary>
    public string? Region { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;
}
