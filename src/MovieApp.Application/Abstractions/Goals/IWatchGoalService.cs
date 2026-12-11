namespace MovieApp.Application.Abstractions.Goals;

public interface IWatchGoalService
{
    Task<WatchGoalResult> GetAsync(int year, string? timeZoneId, CancellationToken cancellationToken = default);

    Task<WatchGoalResult> UpsertAsync(
        int year,
        string? timeZoneId,
        int movieTarget,
        int? showTarget,
        CancellationToken cancellationToken = default);

    /// <summary>Returns <c>true</c> when a goal existed and was removed.</summary>
    Task<bool> DeleteAsync(int year, CancellationToken cancellationToken = default);
}

/// <param name="Goal">Null when the user has not set a goal for this year.</param>
public sealed record WatchGoalResult(
    int Year,
    WatchGoalTargets? Goal,
    WatchGoalProgress Progress);

public sealed record WatchGoalTargets(
    int MovieTarget,
    int? ShowTarget,
    DateTime UpdatedAtUtc);

/// <param name="MoviesWatched">Distinct films whose watch date falls in the year, including year-only dates.</param>
/// <param name="MoviesByMonth">Twelve entries, January first. Year-only dates are not in any month.</param>
/// <param name="YearOnlyMovies">Films the user dated to this year without a day.</param>
/// <param name="ShowsCompleted">Concluded shows whose last regular episode the user watched in this year.</param>
public sealed record WatchGoalProgress(
    int MoviesWatched,
    IReadOnlyList<int> MoviesByMonth,
    int YearOnlyMovies,
    int ShowsCompleted);
