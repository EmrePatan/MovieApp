namespace MovieApp.Application.Abstractions.SyntheticSocial;

public interface ISyntheticSocialBootstrapService
{
    Task<SyntheticSocialBootstrapResult> EnsureBootstrapAsync(CancellationToken cancellationToken = default);
}

public sealed record SyntheticSocialBootstrapResult(
    int ActiveBots,
    int LurkerBots,
    int FollowEdgesCreated,
    int ListsEnsured);
