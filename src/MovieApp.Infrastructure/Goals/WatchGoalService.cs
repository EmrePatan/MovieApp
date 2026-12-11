using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Goals;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.Insights;
using MovieApp.Application.Services.WatchHistory;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.Infrastructure.Goals;

public sealed class WatchGoalService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IWatchGoalService
{
    private const int MinReadableYear = 1970;

    public async Task<WatchGoalResult> GetAsync(
        int year,
        string? timeZoneId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var timeZone = InsightsTimeZoneGuard.RequireValidTimeZone(timeZoneId);
        var currentYear = CurrentLocalYear(timeZone);
        if (year < MinReadableYear || year > currentYear + 1)
        {
            throw new ValidationException($"Year must be between {MinReadableYear} and {currentYear + 1}.");
        }

        return await BuildResultAsync(userId, year, timeZone, cancellationToken);
    }

    public async Task<WatchGoalResult> UpsertAsync(
        int year,
        string? timeZoneId,
        int movieTarget,
        int? showTarget,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var timeZone = InsightsTimeZoneGuard.RequireValidTimeZone(timeZoneId);
        var currentYear = CurrentLocalYear(timeZone);
        if (year < currentYear - 1 || year > currentYear + 1)
        {
            throw new ValidationException($"A goal can be set for {currentYear - 1}, {currentYear} or {currentYear + 1}.");
        }

        if (movieTarget is < UserWatchGoal.MinMovieTarget or > UserWatchGoal.MaxMovieTarget)
        {
            throw new ValidationException(
                $"Film target must be between {UserWatchGoal.MinMovieTarget} and {UserWatchGoal.MaxMovieTarget}.");
        }

        if (showTarget is < UserWatchGoal.MinShowTarget or > UserWatchGoal.MaxShowTarget)
        {
            throw new ValidationException(
                $"Show target must be between {UserWatchGoal.MinShowTarget} and {UserWatchGoal.MaxShowTarget}.");
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        if (dbContext.Database.IsRelational())
        {
            // One statement, so two concurrent saves for the same year cannot race into a duplicate key.
            await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO user_watch_goals ("UserId", "Year", "MovieTarget", "ShowTarget", "CreatedAtUtc", "UpdatedAtUtc")
                VALUES ({userId}, {year}, {movieTarget}, {showTarget}, {utcNow}, {utcNow})
                ON CONFLICT ("UserId", "Year") DO UPDATE SET
                    "MovieTarget" = EXCLUDED."MovieTarget",
                    "ShowTarget" = EXCLUDED."ShowTarget",
                    "UpdatedAtUtc" = EXCLUDED."UpdatedAtUtc"
                """, cancellationToken);
        }
        else
        {
            var goal = await dbContext.UserWatchGoals
                .FirstOrDefaultAsync(item => item.UserId == userId && item.Year == year, cancellationToken);
            if (goal is null)
            {
                goal = new UserWatchGoal { UserId = userId, Year = year, CreatedAtUtc = utcNow };
                dbContext.UserWatchGoals.Add(goal);
            }

            goal.MovieTarget = movieTarget;
            goal.ShowTarget = showTarget;
            goal.UpdatedAtUtc = utcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return await BuildResultAsync(userId, year, timeZone, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int year, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var deleted = await dbContext.UserWatchGoals
            .Where(goal => goal.UserId == userId && goal.Year == year)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted > 0;
    }

    private async Task<WatchGoalResult> BuildResultAsync(
        Guid userId,
        int year,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken)
    {
        var goal = await dbContext.UserWatchGoals
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.Year == year)
            .Select(item => new WatchGoalTargets(item.MovieTarget, item.ShowTarget, item.UpdatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        var (startUtc, endUtc) = InsightsV3TimeRangeHelper.GetCalendarYearUtcBounds(year, timeZone);
        var movies = await LoadMovieProgressAsync(userId, timeZone, startUtc, endUtc, cancellationToken);
        var showsCompleted = await CountShowsCompletedAsync(userId, startUtc, endUtc, cancellationToken);

        return new WatchGoalResult(
            year,
            goal,
            new WatchGoalProgress(movies.Total, movies.ByMonth, movies.YearOnly, showsCompleted));
    }

    private async Task<(int Total, int[] ByMonth, int YearOnly)> LoadMovieProgressAsync(
        Guid userId,
        TimeZoneInfo timeZone,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken)
    {
        // At most one row per film (unique index on user + movie), so a year is a small read.
        var watches = await dbContext.WatchedMovies
            .AsNoTracking()
            .Where(watched => watched.UserId == userId
                && watched.WatchedAtPrecision != WatchDatePrecision.Unknown
                && watched.WatchedAt >= startUtc
                && watched.WatchedAt < endUtc)
            .Select(watched => new { watched.WatchedAt, watched.WatchedAtPrecision })
            .ToListAsync(cancellationToken);

        var byMonth = new int[12];
        var yearOnly = 0;
        foreach (var watch in watches)
        {
            if (watch.WatchedAtPrecision == WatchDatePrecision.Year)
            {
                yearOnly++;
                continue;
            }

            var localDate = InsightsV3TimeRangeHelper.ToLocalDate(watch.WatchedAt, timeZone);
            byMonth[localDate.Month - 1]++;
        }

        return (watches.Count, byMonth, yearOnly);
    }

    private async Task<int> CountShowsCompletedAsync(
        Guid userId,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken)
    {
        var startedShows = await TvShowCompletionQueries.LoadStartedShowsAsync(dbContext, userId, cancellationToken);
        var completedShowIds = startedShows
            .Where(show => TvShowCompletionPolicy.IsCompleted(
                show.IsConcluded,
                show.RegularTotalEpisodes,
                show.RegularWatchedEpisodes))
            .Select(show => show.TvShowId)
            .ToList();
        if (completedShowIds.Count == 0)
        {
            return 0;
        }

        // A show finishes on its last watched regular episode. If that last watch has no known
        // date (e.g. an import without dates is stamped "now"), the finish date is unknown and
        // the show is not credited to any year.
        var lastWatches = await dbContext.WatchedEpisodes
            .AsNoTracking()
            .Where(watched => watched.UserId == userId
                && watched.Episode.Season.SeasonNumber >= 1
                && completedShowIds.Contains(watched.Episode.Season.TvShowId))
            .GroupBy(watched => watched.Episode.Season.TvShowId)
            .Select(group => new
            {
                LastAt = group.Max(watched => watched.WatchedAt),
                LastDatedAt = group
                    .Where(watched => watched.WatchedAtPrecision != WatchDatePrecision.Unknown)
                    .Max(watched => (DateTime?)watched.WatchedAt),
            })
            .ToListAsync(cancellationToken);

        return lastWatches.Count(show =>
            show.LastDatedAt == show.LastAt
            && show.LastAt >= startUtc
            && show.LastAt < endUtc);
    }

    private int CurrentLocalYear(TimeZoneInfo timeZone) =>
        InsightsV3TimeRangeHelper.ResolveYear(null, timeZone, timeProvider.GetUtcNow().UtcDateTime);

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
