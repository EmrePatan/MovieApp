using MovieApp.Application.Configuration;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.SyntheticSocial;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticSocialSamplingTests
{
    [Theory]
    [InlineData(0.0, "A")]
    [InlineData(0.49, "A")]
    [InlineData(0.50, "B")]
    [InlineData(0.74, "B")]
    [InlineData(0.75, "C")]
    [InlineData(0.92, "C")]
    [InlineData(0.93, "D")]
    [InlineData(0.99, "D")]
    public void PickTitleTier_MatchesPowerLawBoundaries(double roll, string expectedTier)
    {
        var (tier, minVotes, maxVotes) = SyntheticSocialSampling.PickTitleTier(roll);
        Assert.Equal(expectedTier, tier);
        Assert.True(minVotes <= maxVotes || maxVotes == int.MaxValue);
    }

    [Fact]
    public void SampleAction_RespectsDominantReviewWeight()
    {
        var opts = new SyntheticSocialOptions();
        var weights = SyntheticSocialSampling.BuildActionWeights(opts);
        var random = new Random(123);
        var counts = new Dictionary<SyntheticSocialActionType, int>();

        for (var i = 0; i < 2000; i++)
        {
            var action = SyntheticSocialSampling.SampleAction(weights, random);
            counts[action] = counts.GetValueOrDefault(action) + 1;
        }

        Assert.True(counts[SyntheticSocialActionType.ReviewAndRate] > counts.GetValueOrDefault(SyntheticSocialActionType.CommentOnReview));
        Assert.True(counts[SyntheticSocialActionType.ReviewAndRate] > 800);
        Assert.True(counts.GetValueOrDefault(SyntheticSocialActionType.CommentOnReview) < 250);
    }

    [Fact]
    public void SampleAction_FallsBackWhenAllWeightsZero()
    {
        var weights = new List<(SyntheticSocialActionType Type, int Weight)>
        {
            (SyntheticSocialActionType.Favorite, 0),
            (SyntheticSocialActionType.FollowBot, 0),
        };

        var action = SyntheticSocialSampling.SampleAction(weights, new Random(1));
        Assert.Equal(SyntheticSocialActionType.ReviewAndRate, action);
    }
}
