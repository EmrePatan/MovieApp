namespace MovieApp.Application.Abstractions.SyntheticSocial;

public interface ISyntheticSocialExecutorService
{
    Task<SyntheticSocialExecutorResult> ExecuteDueAsync(CancellationToken cancellationToken = default);
}

public sealed record SyntheticSocialExecutorResult(
    int Claimed,
    int Succeeded,
    int Failed,
    int Skipped);
