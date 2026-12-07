namespace MovieApp.Api.RateLimiting;

public static class InviteCodeRateLimitPolicies
{
    public const string Create = "invite-code-create";

    public const string Claim = "invite-code-claim";

    /// <summary>Per address, tight: the code is the only thing an outsider has to guess.</summary>
    public const string Resolve = "invite-code-resolve";
}
