namespace MovieApp.Application.Models.Recommendations;

public sealed record UserRecommendationContext(
    IReadOnlyList<UserBehaviorSignal> Signals,
    IReadOnlySet<Guid> ExcludedMovieIds,
    IReadOnlySet<Guid> ExcludedTvShowIds,
    int MeaningfulInteractionCount)
{
    /// <summary>
    /// Watchlisted titles that are excluded from discovery candidates but may still be offered as something
    /// to watch: not watched or started, rated, favorited, or dismissed.
    /// </summary>
    public IReadOnlySet<Guid> PendingWatchlistMovieIds { get; init; } = new HashSet<Guid>();

    public IReadOnlySet<Guid> PendingWatchlistTvShowIds { get; init; } = new HashSet<Guid>();
}
