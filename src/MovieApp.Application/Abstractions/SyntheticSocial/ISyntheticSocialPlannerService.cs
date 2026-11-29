namespace MovieApp.Application.Abstractions.SyntheticSocial;

public interface ISyntheticSocialPlannerService
{
    Task<SyntheticSocialPlannerResult> PlanAsync(CancellationToken cancellationToken = default);
}

public sealed record SyntheticSocialPlannerResult(int ActionsEnqueued, int BotsConsidered);
