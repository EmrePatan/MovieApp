using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MovieApp.Application.Abstractions.Onboarding;
using MovieApp.Application.Exceptions;

namespace MovieApp.Api.Controllers;

/// <summary>New-account onboarding state. Stored on the account so it survives reinstall and sign-out.</summary>
[Authorize]
[ApiController]
[Route("api/onboarding")]
public sealed class OnboardingController(IOnboardingService onboarding) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OnboardingStateResult>> Get(CancellationToken cancellationToken)
    {
        try { return Ok(await onboarding.GetAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPost("start")]
    public async Task<ActionResult<OnboardingStateResult>> Start(CancellationToken cancellationToken)
    {
        try { return Ok(await onboarding.StartAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }

    [HttpPost("finish")]
    public async Task<ActionResult<OnboardingStateResult>> Finish(CancellationToken cancellationToken)
    {
        try { return Ok(await onboarding.FinishAsync(cancellationToken)); }
        catch (AuthenticationException exception) { return Unauthorized(new ProblemDetails { Title = exception.Message }); }
    }
}
