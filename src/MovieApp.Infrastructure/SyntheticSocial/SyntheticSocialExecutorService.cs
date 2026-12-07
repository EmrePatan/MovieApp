using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Abstractions.SyntheticSocial;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.Watchlists;
using MovieApp.Application.Services.Favorites;
using MovieApp.Application.Services.Ratings;
using MovieApp.Application.Services.Reviews;
using MovieApp.Application.Services.WatchHistory;
using MovieApp.Application.Services.Watchlists;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.SyntheticSocial;

public sealed class SyntheticSocialExecutorService(
    ApplicationDbContext dbContext,
    IReviewService reviewService,
    IRatingService ratingService,
    IWatchHistoryService watchHistoryService,
    IAddMovieFavoriteService addMovieFavoriteService,
    IAddTvShowFavoriteService addTvShowFavoriteService,
    ICreateWatchlistService createWatchlistService,
    IAddMovieToWatchlistService addMovieToWatchlistService,
    IAddTvShowToWatchlistService addTvShowToWatchlistService,
    ISocialInteractionService socialInteractionService,
    ISocialFollowService socialFollowService,
    IOptions<SyntheticSocialOptions> options,
    ILogger<SyntheticSocialExecutorService> logger) : ISyntheticSocialExecutorService
{
    public async Task<SyntheticSocialExecutorResult> ExecuteDueAsync(CancellationToken cancellationToken = default)
    {
        // Bootstrap runs in the hourly planner, which is the only producer of actions for this queue.
        // Running it here too re-read every bot library and rewrote all bot users every five minutes.
        var now = DateTime.UtcNow;
        var batchSize = Math.Max(1, options.Value.ExecutorBatchSize);
        var due = await dbContext.SyntheticSocialActions
            .Where(a => a.Status == SyntheticSocialActionStatus.Pending && a.DueAtUtc <= now)
            .OrderBy(a => a.DueAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var succeeded = 0;
        var failed = 0;
        var skipped = 0;

        foreach (var action in due)
        {
            try
            {
                using (CurrentUserAmbient.Push(action.BotUserId))
                {
                    var outcome = await DispatchAsync(action, cancellationToken);
                    if (outcome == "skipped")
                    {
                        action.MarkSkipped("No-op or already exists", now);
                        skipped++;
                    }
                    else
                    {
                        action.MarkDone(now);
                        succeeded++;
                    }
                }
            }
            catch (Exception ex) when (ex is ConflictException or NotFoundException or ValidationException)
            {
                action.MarkSkipped(ex.Message, now);
                skipped++;
            }
            catch (Exception ex)
            {
                SyntheticSocialLogMessages.LogActionFailed(logger, ex, action.Id);
                action.MarkFailed(ex.Message, now);
                failed++;
            }
        }

        if (due.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        SyntheticSocialLogMessages.LogExecutorFinished(
            logger,
            due.Count,
            succeeded,
            skipped,
            failed);

        return new SyntheticSocialExecutorResult(due.Count, succeeded, failed, skipped);
    }

    private async Task<string> DispatchAsync(
        Domain.Entities.SyntheticSocialAction action,
        CancellationToken cancellationToken)
    {
        var payload = SyntheticActionPayload.Parse(action.PayloadJson);
        var persona = await dbContext.SyntheticSocialPersonas.AsNoTracking()
            .FirstAsync(p => p.UserId == action.BotUserId, cancellationToken);

        switch (action.ActionType)
        {
            case SyntheticSocialActionType.ReviewAndRate:
            {
                if (payload.ContentId is null
                    || (payload.ContentType is not ("Movie" or "TvShow")))
                {
                    return "skipped";
                }

                var text = payload.Text ?? "İzlendi.";
                var locale = persona.Locale;
                var score = Math.Clamp(payload.Score ?? 7, 1, 10);
                if (payload.ContentType == "Movie")
                {
                    await watchHistoryService.MarkMovieWatchedAsync(payload.ContentId.Value, cancellationToken);
                    await reviewService.CreateMovieReviewAsync(payload.ContentId.Value, text, locale, cancellationToken);
                    await ratingService.UpsertMovieRatingAsync(payload.ContentId.Value, score, cancellationToken);
                }
                else
                {
                    await MarkSomeEpisodesWatchedAsync(payload.ContentId.Value, cancellationToken);
                    await reviewService.CreateTvShowReviewAsync(payload.ContentId.Value, text, locale, cancellationToken);
                    await ratingService.UpsertTvShowRatingAsync(payload.ContentId.Value, score, cancellationToken);
                }

                return "ok";
            }
            case SyntheticSocialActionType.Favorite:
            {
                if (payload.ContentId is null
                    || (payload.ContentType is not ("Movie" or "TvShow")))
                {
                    return "skipped";
                }

                if (payload.ContentType == "Movie")
                {
                    await watchHistoryService.MarkMovieWatchedAsync(payload.ContentId.Value, cancellationToken);
                    await addMovieFavoriteService.AddAsync(payload.ContentId.Value, cancellationToken);
                }
                else
                {
                    await MarkSomeEpisodesWatchedAsync(payload.ContentId.Value, cancellationToken);
                    await addTvShowFavoriteService.AddAsync(payload.ContentId.Value, cancellationToken);
                }

                return "ok";
            }
            case SyntheticSocialActionType.WatchlistAdd:
            {
                if (payload.ContentId is null
                    || (payload.ContentType is not ("Movie" or "TvShow")))
                {
                    return "skipped";
                }

                var watchlistId = await dbContext.Watchlists.AsNoTracking()
                    .Where(w => w.UserId == action.BotUserId)
                    .OrderBy(w => w.CreatedAt)
                    .Select(w => (Guid?)w.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (watchlistId is null)
                {
                    var created = await createWatchlistService.CreateAsync(
                        new CreateWatchlistRequest(
                            SyntheticContentSnippetBank.PickListName(persona.Locale, Random.Shared)),
                        cancellationToken);
                    watchlistId = created.Id;
                }

                if (payload.ContentType == "Movie")
                {
                    await addMovieToWatchlistService.AddAsync(watchlistId.Value, payload.ContentId.Value, cancellationToken);
                }
                else
                {
                    await addTvShowToWatchlistService.AddAsync(watchlistId.Value, payload.ContentId.Value, cancellationToken);
                }

                return "ok";
            }
            case SyntheticSocialActionType.EnsureList:
            {
                var name = string.IsNullOrWhiteSpace(payload.ListName)
                    ? SyntheticContentSnippetBank.PickListName(persona.Locale, Random.Shared)
                    : payload.ListName!;
                var exists = await dbContext.Watchlists.AsNoTracking()
                    .AnyAsync(w => w.UserId == action.BotUserId && w.Name == name, cancellationToken);
                if (exists)
                {
                    return "skipped";
                }

                await createWatchlistService.CreateAsync(new CreateWatchlistRequest(name), cancellationToken);
                return "ok";
            }
            case SyntheticSocialActionType.CommentOnReview:
            {
                if (payload.TargetActivityId is null || string.IsNullOrWhiteSpace(payload.Text))
                {
                    return "skipped";
                }

                await socialInteractionService.CreateCommentAsync(
                    payload.TargetActivityId.Value,
                    parentCommentId: null,
                    payload.Text,
                    persona.Locale,
                    cancellationToken);
                return "ok";
            }
            case SyntheticSocialActionType.LikeActivity:
            {
                if (payload.TargetActivityId is null)
                {
                    return "skipped";
                }

                await socialInteractionService.SetActivityLikeAsync(
                    payload.TargetActivityId.Value, isLiked: true, cancellationToken);
                return "ok";
            }
            case SyntheticSocialActionType.LikeComment:
            {
                if (payload.TargetCommentId is null)
                {
                    return "skipped";
                }

                await socialInteractionService.SetCommentLikeAsync(
                    payload.TargetCommentId.Value, isLiked: true, cancellationToken);
                return "ok";
            }
            case SyntheticSocialActionType.FollowBot:
            {
                if (payload.FollowTargetUserId is null)
                {
                    return "skipped";
                }

                await socialFollowService.FollowAsync(payload.FollowTargetUserId.Value, cancellationToken);
                return "ok";
            }
            default:
                return "skipped";
        }
    }

    private async Task MarkSomeEpisodesWatchedAsync(Guid tvShowId, CancellationToken cancellationToken)
    {
        var episodeIds = await dbContext.Episodes.AsNoTracking()
            .Where(e => e.Season.TvShowId == tvShowId)
            .OrderBy(e => e.Season.SeasonNumber)
            .ThenBy(e => e.EpisodeNumber)
            .Select(e => e.Id)
            .Take(3)
            .ToListAsync(cancellationToken);

        foreach (var episodeId in episodeIds)
        {
            await watchHistoryService.MarkEpisodeWatchedAsync(episodeId, cancellationToken);
        }
    }
}
