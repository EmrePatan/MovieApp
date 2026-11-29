using MovieApp.Application.Configuration;
using MovieApp.Domain.Enums;

namespace MovieApp.Infrastructure.SyntheticSocial;

internal static class SyntheticSocialSampling
{
    /// <summary>
    /// A/B/C/D vote-count tiers: ~50% high, ~25% mid, ~18% niche, ~7% deep.
    /// </summary>
    public static (string Tier, int MinVotes, int MaxVotes) PickTitleTier(double roll) =>
        roll switch
        {
            < 0.50 => ("A", 5000, int.MaxValue),
            < 0.75 => ("B", 800, 4999),
            < 0.93 => ("C", 80, 799),
            _ => ("D", 5, 79),
        };

    public static List<(SyntheticSocialActionType Type, int Weight)> BuildActionWeights(SyntheticSocialOptions opts) =>
    [
        (SyntheticSocialActionType.ReviewAndRate, opts.ReviewAndRateWeight),
        (SyntheticSocialActionType.Favorite, opts.FavoriteWeight),
        (SyntheticSocialActionType.WatchlistAdd, opts.WatchlistAddWeight),
        (SyntheticSocialActionType.EnsureList, opts.EnsureListWeight),
        (SyntheticSocialActionType.CommentOnReview, opts.CommentOnReviewWeight),
        (SyntheticSocialActionType.LikeActivity, opts.LikeActivityWeight),
        (SyntheticSocialActionType.LikeComment, opts.LikeCommentWeight),
        (SyntheticSocialActionType.FollowBot, opts.FollowBotWeight),
    ];

    public static SyntheticSocialActionType SampleAction(
        IReadOnlyList<(SyntheticSocialActionType Type, int Weight)> weights,
        Random random)
    {
        var total = weights.Sum(w => Math.Max(0, w.Weight));
        if (total <= 0)
        {
            return SyntheticSocialActionType.ReviewAndRate;
        }

        var roll = random.Next(total);
        var cumulative = 0;
        foreach (var (type, weight) in weights)
        {
            cumulative += Math.Max(0, weight);
            if (roll < cumulative)
            {
                return type;
            }
        }

        return SyntheticSocialActionType.ReviewAndRate;
    }
}
