namespace MovieApp.Domain.Entities;

/// <summary>
/// A user's watch goal for one calendar year (in the user's own time zone).
/// One row per user and year. The show target is optional.
/// </summary>
public sealed class UserWatchGoal
{
    public const int MinMovieTarget = 1;
    public const int MaxMovieTarget = 1000;
    public const int MinShowTarget = 1;
    public const int MaxShowTarget = 200;

    public Guid UserId { get; set; }

    public int Year { get; set; }

    public int MovieTarget { get; set; }

    public int? ShowTarget { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public User User { get; set; } = null!;
}
