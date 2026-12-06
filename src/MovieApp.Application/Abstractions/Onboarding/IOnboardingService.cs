namespace MovieApp.Application.Abstractions.Onboarding;

/// <param name="Eligible">The app should show the new-account onboarding flow now.</param>
public sealed record OnboardingStateResult(
    bool Eligible,
    DateTime? StartedAtUtc,
    DateTime? FinishedAtUtc);

public interface IOnboardingService
{
    Task<OnboardingStateResult> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Records the first time the flow was shown. Later calls keep the first time.</summary>
    Task<OnboardingStateResult> StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Ends the flow for good, whether it was completed or skipped. Repeat calls are no-ops.</summary>
    Task<OnboardingStateResult> FinishAsync(CancellationToken cancellationToken = default);
}
