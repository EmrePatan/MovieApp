using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.SyntheticSocial;
using MovieApp.Application.Configuration;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.SyntheticSocial;

public sealed class SyntheticSocialPlannerService(
    ApplicationDbContext dbContext,
    ISyntheticSocialBootstrapService bootstrapService,
    ISyntheticTitlePicker titlePicker,
    ISyntheticContentGenerator contentGenerator,
    IOptions<SyntheticSocialOptions> options,
    ILogger<SyntheticSocialPlannerService> logger) : ISyntheticSocialPlannerService
{
    public async Task<SyntheticSocialPlannerResult> PlanAsync(CancellationToken cancellationToken = default)
    {
        await bootstrapService.EnsureBootstrapAsync(cancellationToken);

        var opts = options.Value;
        var now = DateTime.UtcNow;
        var random = Random.Shared;
        var dayBucket = now.ToString("yyyyMMddHH");

        var personas = await dbContext.SyntheticSocialPersonas.AsNoTracking()
            .Where(p => !p.IsLurker)
            .ToListAsync(cancellationToken);

        var active = personas.Where(p => p.IsActiveAt(now)).ToList();
        if (active.Count == 0)
        {
            return new SyntheticSocialPlannerResult(0, 0);
        }

        var actionCount = random.Next(
            Math.Max(1, opts.ActionsPerPlanMin),
            Math.Max(opts.ActionsPerPlanMin, opts.ActionsPerPlanMax) + 1);

        var weights = SyntheticSocialSampling.BuildActionWeights(opts);
        var enqueued = 0;

        for (var i = 0; i < actionCount; i++)
        {
            var persona = active[random.Next(active.Count)];
            var actionType = SyntheticSocialSampling.SampleAction(weights, random);
            var jitter = random.Next(opts.JitterMinutesMin, Math.Max(opts.JitterMinutesMin, opts.JitterMinutesMax) + 1);
            var dueAt = now.AddMinutes(jitter);

            SyntheticActionPayload payload;
            string idempotencySuffix;
            try
            {
                (payload, idempotencySuffix) = await BuildPayloadAsync(
                    persona, actionType, random, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Skipping synthetic plan action {ActionType}", actionType);
                continue;
            }

            var key = $"{persona.UserId:N}:{actionType}:{dayBucket}:{idempotencySuffix}:{i}";
            if (await dbContext.SyntheticSocialActions.AnyAsync(a => a.IdempotencyKey == key, cancellationToken))
            {
                continue;
            }

            dbContext.SyntheticSocialActions.Add(SyntheticSocialAction.Create(
                persona.UserId,
                actionType,
                payload.ToJson(),
                dueAt,
                key,
                now));
            enqueued++;
        }

        if (enqueued > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Synthetic social planner enqueued {Count} actions for {Bots} active bots",
            enqueued,
            active.Count);

        return new SyntheticSocialPlannerResult(enqueued, active.Count);
    }

    private async Task<(SyntheticActionPayload Payload, string Suffix)> BuildPayloadAsync(
        SyntheticSocialPersona persona,
        SyntheticSocialActionType actionType,
        Random random,
        CancellationToken cancellationToken)
    {
        switch (actionType)
        {
            case SyntheticSocialActionType.ReviewAndRate:
            case SyntheticSocialActionType.Favorite:
            case SyntheticSocialActionType.WatchlistAdd:
            {
                var title = await titlePicker.PickAsync(persona.GenreLane, cancellationToken)
                            ?? throw new InvalidOperationException("No catalog title available.");
                var score = contentGenerator.SuggestScore(persona.Tone, persona.RegisterBias);
                string? text = null;
                if (actionType == SyntheticSocialActionType.ReviewAndRate)
                {
                    text = await contentGenerator.GenerateReviewAsync(
                        new SyntheticContentRequest(
                            persona.Locale,
                            persona.Tone,
                            persona.RegisterBias,
                            title.Title,
                            title.Overview,
                            "review"),
                        cancellationToken);
                }

                return (new SyntheticActionPayload
                {
                    ContentType = title.ContentType,
                    ContentId = title.ContentId,
                    Title = title.Title,
                    Overview = title.Overview,
                    PosterPath = title.PosterPath,
                    Score = score,
                    Text = text,
                    PopularityTier = title.PopularityTier,
                }, title.ContentId.ToString("N"));
            }
            case SyntheticSocialActionType.EnsureList:
                return (new SyntheticActionPayload
                {
                    ListName = SyntheticContentSnippetBank.PickListName(persona.Locale, random),
                }, "list");
            case SyntheticSocialActionType.CommentOnReview:
            case SyntheticSocialActionType.LikeActivity:
            {
                var activity = await dbContext.SocialActivities.AsNoTracking()
                    .Where(a => !a.IsDeleted
                                && a.ActorId != persona.UserId
                                && (a.ActivityType == SocialActivityType.ReviewedMovie
                                    || a.ActivityType == SocialActivityType.ReviewedTvShow
                                    || a.ActivityType == SocialActivityType.ReviewedEpisode))
                    .OrderByDescending(a => a.CreatedAt)
                    .Select(a => new { a.Id })
                    .Skip(random.Next(0, 30))
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new InvalidOperationException("No review activity for engagement.");

                string? text = null;
                if (actionType == SyntheticSocialActionType.CommentOnReview)
                {
                    text = contentGenerator.GenerateComment(
                        new SyntheticContentRequest(
                            persona.Locale,
                            persona.Tone,
                            persona.RegisterBias,
                            "review",
                            null,
                            "comment"));
                }

                return (new SyntheticActionPayload
                {
                    TargetActivityId = activity.Id,
                    Text = text,
                }, activity.Id.ToString("N"));
            }
            case SyntheticSocialActionType.LikeComment:
            {
                var comment = await dbContext.SocialComments.AsNoTracking()
                    .Where(c => !c.IsDeleted && c.AuthorId != persona.UserId)
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => new { c.Id })
                    .Skip(random.Next(0, 20))
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new InvalidOperationException("No comment for like.");

                return (new SyntheticActionPayload { TargetCommentId = comment.Id }, comment.Id.ToString("N"));
            }
            case SyntheticSocialActionType.FollowBot:
            {
                var target = await dbContext.SyntheticSocialPersonas.AsNoTracking()
                    .Where(p => p.UserId != persona.UserId)
                    .OrderBy(p => p.UserId)
                    .Skip(random.Next(0, 40))
                    .Select(p => p.UserId)
                    .FirstOrDefaultAsync(cancellationToken);
                if (target == Guid.Empty)
                {
                    throw new InvalidOperationException("No follow target.");
                }

                return (new SyntheticActionPayload { FollowTargetUserId = target }, target.ToString("N"));
            }
            default:
                throw new InvalidOperationException($"Unsupported action {actionType}");
        }
    }

}
