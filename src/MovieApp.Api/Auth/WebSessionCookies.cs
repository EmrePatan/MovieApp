using Microsoft.Extensions.Options;
using MovieApp.Infrastructure.Configuration;

namespace MovieApp.Api.Auth;

public sealed class WebSessionCookieOptions
{
    public const string SectionName = "WebSession";

    public string CookieName { get; set; } = "movieapp_rt";

    /// <summary>
    /// Lax when the web app and the API share a site (for example app.example.com and api.example.com).
    /// None is needed while they are on different sites, and requires Secure.
    /// </summary>
    public string SameSite { get; set; } = "Lax";
}

public interface IWebSessionCookies
{
    /// <summary>True when the request is from the browser web client and its Origin is on the CORS allow list.</summary>
    bool IsWebClient(HttpRequest request);

    string? ReadRefreshToken(HttpRequest request);

    void WriteRefreshToken(HttpResponse response, string refreshToken, DateTime expiresAtUtc);

    void Clear(HttpResponse response);
}

/// <summary>
/// Keeps the refresh token of the web client in an HttpOnly cookie so page scripts cannot read it.
/// Native clients never send X-Client: web and keep getting the token in the response body.
/// </summary>
public sealed class WebSessionCookies(
    IOptions<CorsOptions> corsOptions,
    IOptions<WebSessionCookieOptions> cookieOptions,
    IHostEnvironment environment) : IWebSessionCookies
{
    public const string ClientHeaderName = "X-Client";
    public const string WebClientValue = "web";
    public const string CookiePath = "/api/auth";

    public bool IsWebClient(HttpRequest request)
    {
        if (!string.Equals(request.Headers[ClientHeaderName], WebClientValue, StringComparison.Ordinal))
        {
            return false;
        }

        var cors = corsOptions.Value;
        if (!cors.Enabled)
        {
            return false;
        }

        var origin = request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(origin))
        {
            return false;
        }

        return cors.GetValidOrigins(requireHttps: !IsDevelopmentOrTesting())
            .Contains(origin.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    public string? ReadRefreshToken(HttpRequest request) =>
        request.Cookies.TryGetValue(cookieOptions.Value.CookieName, out var value) &&
        !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

    public void WriteRefreshToken(HttpResponse response, string refreshToken, DateTime expiresAtUtc) =>
        response.Cookies.Append(
            cookieOptions.Value.CookieName,
            refreshToken,
            BuildOptions(new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc))));

    public void Clear(HttpResponse response) =>
        response.Cookies.Append(
            cookieOptions.Value.CookieName,
            string.Empty,
            BuildOptions(DateTimeOffset.UnixEpoch));

    private CookieOptions BuildOptions(DateTimeOffset expires)
    {
        var sameSite = Enum.TryParse<SameSiteMode>(cookieOptions.Value.SameSite, ignoreCase: true, out var parsed)
            ? parsed
            : SameSiteMode.Lax;

        return new CookieOptions
        {
            HttpOnly = true,
            Secure = !IsDevelopmentOrTesting() || sameSite == SameSiteMode.None,
            SameSite = sameSite,
            Path = CookiePath,
            Expires = expires,
            IsEssential = true
        };
    }

    private bool IsDevelopmentOrTesting() =>
        environment.IsDevelopment() || environment.IsEnvironment("Testing");
}
