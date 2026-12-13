using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

public sealed class AwardPickPostService(ApplicationDbContext dbContext, ICurrentUser currentUser)
    : IAwardPickPostService
{
    /// <summary>Picks named on the card; the rest are only counted.</summary>
    public const int MaxShownPicks = 6;

    public const string TargetContentType = "AwardEvent";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<AwardPickPostShared> ShareAsync(string slug, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var normalized = AwardLeagueService.NormalizeSlug(slug)
            ?? throw new NotFoundException("Award event not found.");
        var awardEvent = await dbContext.AwardEvents.AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.Slug == normalized && item.Status != AwardEventStatus.Draft, cancellationToken)
            ?? throw new NotFoundException("Award event not found.");

        var activityId = await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();

            // Two shares at once (double tap, two devices) queue here, so there is one post.
            var lockKey = $"award-pick-post:{userId:N}:{awardEvent.Id:N}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);

            var picks = await LoadPicksAsync(awardEvent.Id, userId, ct);
            if (picks.Count == 0)
            {
                throw new ConflictException("Make at least one pick before sharing.", "award_no_picks");
            }

            var categoryCount = await dbContext.AwardCategories
                .CountAsync(category => category.EventId == awardEvent.Id, ct);
            var activity = await dbContext.SocialActivities.FirstOrDefaultAsync(
                item => item.ActorId == userId
                    && item.ActivityType == SocialActivityType.AwardPicks
                    && item.SourceEntityId == awardEvent.Id, ct);
            if (activity is null)
            {
                activity = SocialActivity.Create(
                    userId, SocialActivityType.AwardPicks, awardEvent.Id, awardEvent.Id, TargetContentType,
                    DateTime.UtcNow);
                dbContext.SocialActivities.Add(activity);
            }
            else if (activity.IsDeleted)
            {
                activity.IsDeleted = false;
                activity.CreatedAt = DateTime.UtcNow;
            }

            var post = await dbContext.AwardPickPosts.FirstOrDefaultAsync(item => item.ActivityId == activity.Id, ct);
            if (post is null)
            {
                post = new AwardPickPost { ActivityId = activity.Id };
                dbContext.AwardPickPosts.Add(post);
            }

            post.EventSlug = awardEvent.Slug;
            post.EventName = awardEvent.Name;
            post.TotalPicks = picks.Count;
            post.CategoryCount = categoryCount;
            post.Picks = JsonSerializer.Serialize(picks.Take(MaxShownPicks), Json);

            await dbContext.SaveChangesAsync(ct);
            return activity.Id;
        }, cancellationToken);

        return new AwardPickPostShared(activityId);
    }

    public async Task DeleteAsync(Guid activityId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        // The row stays, so reports keep their target; sharing again revives it.
        var changed = await dbContext.SocialActivities
            .Where(item => item.Id == activityId && item.ActorId == userId
                && item.ActivityType == SocialActivityType.AwardPicks)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IsDeleted, true), cancellationToken);
        if (changed == 0)
        {
            throw new NotFoundException("Activity not found.");
        }
    }

    public static IReadOnlyList<SocialAwardPick> ReadPicks(string json) =>
        JsonSerializer.Deserialize<List<SocialAwardPick>>(json, Json) ?? [];

    private async Task<List<SocialAwardPick>> LoadPicksAsync(
        Guid eventId, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
            from prediction in dbContext.AwardPredictions.AsNoTracking()
            join category in dbContext.AwardCategories.AsNoTracking() on prediction.CategoryId equals category.Id
            join nominee in dbContext.AwardNominees.AsNoTracking() on prediction.NomineeId equals nominee.Id
            where prediction.EventId == eventId && prediction.UserId == userId
            orderby category.SortOrder
            select new
            {
                category.Key,
                category.Name,
                nominee.DisplayName,
                nominee.Subtitle,
                MoviePoster = dbContext.Movies.Where(movie => movie.Id == (nominee.MovieId ?? nominee.ForWorkMovieId))
                    .Select(movie => movie.PosterPath).FirstOrDefault(),
                ShowPoster = dbContext.TvShows.Where(show => show.Id == (nominee.TvShowId ?? nominee.ForWorkTvShowId))
                    .Select(show => show.PosterPath).FirstOrDefault(),
                Profile = dbContext.People.Where(person => person.Id == nominee.PersonId)
                    .Select(person => person.ProfilePath).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new SocialAwardPick(
                row.Key, row.Name, row.DisplayName, row.Subtitle, row.MoviePoster ?? row.ShowPoster, row.Profile))
            .ToList();
    }

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
