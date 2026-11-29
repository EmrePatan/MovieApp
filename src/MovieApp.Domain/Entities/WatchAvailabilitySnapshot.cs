namespace MovieApp.Domain.Entities;

/// <summary>Subscription platforms a watchlisted title had in a region at the last check.</summary>
public sealed class WatchAvailabilitySnapshot
{
    public Guid Id { get; set; }

    public Guid? MovieId { get; set; }

    public Guid? TvShowId { get; set; }

    public string Region { get; set; } = string.Empty;

    public List<int> ProviderIds { get; set; } = [];

    public DateTime CheckedAtUtc { get; set; }

    public Movie? Movie { get; set; }

    public TvShow? TvShow { get; set; }
}
