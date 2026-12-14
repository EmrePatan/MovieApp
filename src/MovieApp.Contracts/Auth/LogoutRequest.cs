namespace MovieApp.Contracts.Auth;

/// <summary>RefreshToken may be omitted by the web client, which sends it in an HttpOnly cookie.</summary>
public sealed record LogoutRequest(string? RefreshToken = null);
