using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Application.Models.Identity;
using MovieApp.Application.Services.Identity;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

public sealed class AwardLeagueService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IInsightsCache insightsCache,
    IUserAvatarPresentationService avatars) : IAwardLeagueService
{
    public const int GlobalLeaderboardSize = 100;

    public const int FollowingLeaderboardSize = 300;

    private const string EventNotFound = "Award event not found.";

    public async Task<IReadOnlyList<AwardEventSummary>> ListEventsAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;
        var events = await dbContext.AwardEvents.AsNoTracking()
            .Where(awardEvent => awardEvent.Status != AwardEventStatus.Draft)
            .Select(awardEvent => new
            {
                awardEvent.Id,
                awardEvent.Slug,
                awardEvent.Name,
                awardEvent.Status,
                awardEvent.CeremonyAtUtc,
                awardEvent.PredictionsLockAtUtc,
                Categories = awardEvent.Categories.Count,
                MyPicks = dbContext.AwardPredictions.Count(prediction =>
                    prediction.EventId == awardEvent.Id && prediction.UserId == userId),
            })
            .ToListAsync(cancellationToken);

        var scoredIds = events.Where(row => row.Status == AwardEventStatus.Scored).Select(row => row.Id).ToList();
        var results = await LoadMyResultsAsync(scoredIds, userId, cancellationToken);

        // Upcoming first (soonest ceremony on top), then finished ones, newest first.
        return events
            .Select(row => new AwardEventSummary(
                row.Slug,
                row.Name,
                EffectiveStatus(row.Status, row.PredictionsLockAtUtc, now),
                row.CeremonyAtUtc,
                row.PredictionsLockAtUtc,
                row.Categories,
                row.MyPicks,
                results.GetValueOrDefault(row.Id)))
            .OrderBy(summary => summary.Status == AwardEventStatusWire.Scored ? 1 : 0)
            .ThenBy(summary => summary.Status == AwardEventStatusWire.Scored ? -summary.CeremonyAtUtc.Ticks : summary.CeremonyAtUtc.Ticks)
            .ToList();
    }

    public async Task<AwardEventDetail> GetEventAsync(string slug, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;
        var awardEvent = await FindVisibleEventAsync(slug, cancellationToken);
        var status = EffectiveStatus(awardEvent.Status, awardEvent.PredictionsLockAtUtc, now);
        var scored = awardEvent.Status == AwardEventStatus.Scored;
        var picksVisible = status != AwardEventStatusWire.Open;

        var categories = await dbContext.AwardCategories.AsNoTracking()
            .Where(category => category.EventId == awardEvent.Id)
            .OrderBy(category => category.SortOrder)
            .Select(category => new
            {
                category.Id,
                category.Key,
                category.Name,
                category.Points,
                Nominees = category.Nominees
                    .OrderBy(nominee => nominee.SortOrder)
                    .Select(nominee => new
                    {
                        nominee.Id,
                        nominee.DisplayName,
                        nominee.Subtitle,
                        nominee.MovieId,
                        nominee.TvShowId,
                        nominee.PersonId,
                        nominee.ForWorkMovieId,
                        nominee.ForWorkTvShowId,
                        nominee.IsWinner,
                        MoviePoster = dbContext.Movies.Where(movie => movie.Id == (nominee.MovieId ?? nominee.ForWorkMovieId))
                            .Select(movie => movie.PosterPath).FirstOrDefault(),
                        ShowPoster = dbContext.TvShows.Where(show => show.Id == (nominee.TvShowId ?? nominee.ForWorkTvShowId))
                            .Select(show => show.PosterPath).FirstOrDefault(),
                        Profile = dbContext.People.Where(person => person.Id == nominee.PersonId)
                            .Select(person => person.ProfilePath).FirstOrDefault(),
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var myPicks = await dbContext.AwardPredictions.AsNoTracking()
            .Where(prediction => prediction.EventId == awardEvent.Id && prediction.UserId == userId)
            .ToDictionaryAsync(prediction => prediction.CategoryId, prediction => prediction.NomineeId, cancellationToken);

        // Community split is shown only once nobody can change a pick, so it cannot steer anyone.
        var distribution = picksVisible
            ? await dbContext.AwardPredictions.AsNoTracking()
                .Where(prediction => prediction.EventId == awardEvent.Id
                    && dbContext.Users.Any(user => user.Id == prediction.UserId && user.IsActive && !user.IsBot))
                .GroupBy(prediction => prediction.NomineeId)
                .Select(group => new { NomineeId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.NomineeId, row => row.Count, cancellationToken)
            : null;

        var views = categories
            .Select(category => new AwardCategoryView(
                category.Key,
                category.Name,
                category.Points,
                myPicks.TryGetValue(category.Id, out var picked) ? picked : null,
                distribution is null ? null : category.Nominees.Sum(nominee => distribution.GetValueOrDefault(nominee.Id)),
                category.Nominees
                    .Select(nominee => new AwardNomineeView(
                        nominee.Id,
                        nominee.DisplayName,
                        nominee.Subtitle,
                        nominee.MovieId,
                        nominee.TvShowId,
                        nominee.PersonId,
                        nominee.ForWorkMovieId,
                        nominee.ForWorkTvShowId,
                        nominee.MoviePoster ?? nominee.ShowPoster,
                        nominee.Profile,
                        scored ? nominee.IsWinner : null,
                        distribution?.GetValueOrDefault(nominee.Id)))
                    .ToList()))
            .ToList();

        var myResult = scored
            ? (await LoadMyResultsAsync([awardEvent.Id], userId, cancellationToken)).GetValueOrDefault(awardEvent.Id)
            : null;

        return new AwardEventDetail(
            awardEvent.Slug,
            awardEvent.Name,
            status,
            awardEvent.CeremonyAtUtc,
            awardEvent.PredictionsLockAtUtc,
            now,
            views,
            myResult);
    }

    public async Task<AwardPredictionSaved> PredictAsync(
        string slug,
        string categoryKey,
        Guid nomineeId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var normalizedSlug = NormalizeSlug(slug);
        var normalizedKey = categoryKey?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalizedSlug is null || normalizedKey.Length is 0 or > AwardCategory.KeyMaxLength || nomineeId == Guid.Empty)
        {
            throw new NotFoundException(EventNotFound);
        }

        // One statement: the lock is read with the database clock at the moment the row is written, and
        // ON CONFLICT turns a second pick, or two sent at once, into an update of the same row.
        var written = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO award_predictions ("UserId", "CategoryId", "EventId", "NomineeId", "CreatedAtUtc", "UpdatedAtUtc")
            SELECT {userId}, c."Id", e."Id", n."Id", now(), now()
            FROM award_events e
            JOIN award_categories c ON c."EventId" = e."Id"
            JOIN award_nominees n ON n."CategoryId" = c."Id"
            WHERE e."Slug" = {normalizedSlug}
              AND c."Key" = {normalizedKey}
              AND n."Id" = {nomineeId}
              AND e."Status" = {(int)AwardEventStatus.Open}
              AND e."PredictionsLockAtUtc" > now()
            ON CONFLICT ("UserId", "CategoryId")
            DO UPDATE SET "NomineeId" = EXCLUDED."NomineeId", "UpdatedAtUtc" = EXCLUDED."UpdatedAtUtc"
            """,
            cancellationToken);

        if (written > 0)
        {
            // A pick can complete a ballot, which is an achievement cached with the insights.
            await insightsCache.InvalidateForUserAsync(userId, cancellationToken);
            return new AwardPredictionSaved(normalizedKey, nomineeId);
        }

        // Nothing written: say why. Unknown things are 404; a known nominee after the lock is 409.
        var known = await dbContext.AwardNominees.AsNoTracking()
            .Where(nominee => nominee.Id == nomineeId
                && nominee.Category.Key == normalizedKey
                && nominee.Category.Event.Slug == normalizedSlug
                && nominee.Category.Event.Status != AwardEventStatus.Draft)
            .AnyAsync(cancellationToken);
        if (!known)
        {
            throw new NotFoundException("Nominee not found.");
        }

        throw new ConflictException("Predictions for this event are locked.", "AwardPredictionsLocked");
    }

    public async Task<AwardLeaderboard> GetLeaderboardAsync(
        string slug,
        string scope,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var awardEvent = await FindVisibleEventAsync(slug, cancellationToken);
        var status = EffectiveStatus(awardEvent.Status, awardEvent.PredictionsLockAtUtc, DateTime.UtcNow);
        if (awardEvent.Status != AwardEventStatus.Scored)
        {
            return new AwardLeaderboard(scope, status, 0, [], null);
        }

        var following = dbContext.UserFollows
            .Where(follow => follow.FollowerId == userId && follow.Status == UserFollowStatus.Accepted)
            .Select(follow => follow.FollowedUserId);

        var rows = dbContext.AwardEventResults.AsNoTracking()
            .Where(result => result.EventId == awardEvent.Id
                && dbContext.Users.Any(user => user.Id == result.UserId && user.IsActive && !user.IsBot)
                && !dbContext.UserBlocks.Any(block =>
                    (block.BlockerId == userId && block.BlockedUserId == result.UserId)
                    || (block.BlockerId == result.UserId && block.BlockedUserId == userId)));

        if (scope == AwardLeaderboardScopes.Following)
        {
            rows = rows.Where(result => result.UserId == userId || following.Contains(result.UserId));
        }

        var page = await rows
            .OrderBy(result => result.Rank)
            .ThenByDescending(result => result.CorrectCount)
            .ThenBy(result => result.UserId)
            .Take(scope == AwardLeaderboardScopes.Following ? FollowingLeaderboardSize : GlobalLeaderboardSize)
            .Select(result => new
            {
                result.UserId,
                result.Rank,
                result.Score,
                result.CorrectCount,
                UserName = dbContext.Users.Where(user => user.Id == result.UserId).Select(user => user.UserName).FirstOrDefault(),
                DisplayName = dbContext.Users.Where(user => user.Id == result.UserId).Select(user => user.DisplayName).FirstOrDefault(),
                IsPrivate = dbContext.UserPrivacySettings.Any(settings => settings.UserId == result.UserId && settings.IsPrivate),
                Followed = following.Contains(result.UserId),
            })
            .ToListAsync(cancellationToken);

        var shown = page.Where(row => row.UserId == userId || !row.IsPrivate || row.Followed).Select(row => row.UserId).ToArray();
        IReadOnlyDictionary<Guid, UserAvatarPresentation> avatarMap = shown.Length == 0
            ? new Dictionary<Guid, UserAvatarPresentation>()
            : await avatars.GetForUsersAsync(shown, cancellationToken);

        var entries = page
            .Select(row =>
            {
                var visible = row.UserId == userId || !row.IsPrivate || row.Followed;
                return new AwardLeaderboardEntry(
                    row.Rank,
                    row.Score,
                    row.CorrectCount,
                    row.UserId == userId,
                    visible
                        ? new AwardLeaderboardUser(
                            row.UserId,
                            row.UserName ?? string.Empty,
                            row.DisplayName ?? string.Empty,
                            avatarMap.TryGetValue(row.UserId, out var avatar) ? avatar.EffectiveAvatarUrl : null)
                        : null);
            })
            .ToList();

        var players = await dbContext.AwardEventResults.CountAsync(result => result.EventId == awardEvent.Id, cancellationToken);
        var me = (await LoadMyResultsAsync([awardEvent.Id], userId, cancellationToken)).GetValueOrDefault(awardEvent.Id);
        return new AwardLeaderboard(scope, status, players, entries, me);
    }

    public static string EffectiveStatus(AwardEventStatus status, DateTime lockAtUtc, DateTime nowUtc) => status switch
    {
        AwardEventStatus.Scored => AwardEventStatusWire.Scored,
        AwardEventStatus.Open when lockAtUtc > nowUtc => AwardEventStatusWire.Open,
        _ => AwardEventStatusWire.Locked,
    };

    public static string? NormalizeSlug(string? slug)
    {
        var trimmed = slug?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(trimmed)
            || trimmed.Length > AwardEvent.SlugMaxLength
            || trimmed.Any(character => character is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
            ? null
            : trimmed;
    }

    private async Task<Dictionary<Guid, AwardMyResult>> LoadMyResultsAsync(
        List<Guid> eventIds,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (eventIds.Count == 0)
        {
            return [];
        }

        return await dbContext.AwardEventResults.AsNoTracking()
            .Where(result => eventIds.Contains(result.EventId) && result.UserId == userId)
            .Select(result => new
            {
                result.EventId,
                Result = new AwardMyResult(
                    result.Score,
                    result.CorrectCount,
                    result.PickCount,
                    result.Rank,
                    result.Percentile,
                    dbContext.AwardEventResults.Count(other => other.EventId == result.EventId)),
            })
            .ToDictionaryAsync(row => row.EventId, row => row.Result, cancellationToken);
    }

    private async Task<AwardEvent> FindVisibleEventAsync(string slug, CancellationToken cancellationToken)
    {
        var normalized = NormalizeSlug(slug) ?? throw new NotFoundException(EventNotFound);
        return await dbContext.AwardEvents.AsNoTracking()
            .FirstOrDefaultAsync(
                awardEvent => awardEvent.Slug == normalized && awardEvent.Status != AwardEventStatus.Draft,
                cancellationToken)
            ?? throw new NotFoundException(EventNotFound);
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
