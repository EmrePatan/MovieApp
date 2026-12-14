using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MovieApp.Api.Auth;
using MovieApp.Infrastructure.Configuration;

namespace MovieApp.UnitTests.Authentication;

public sealed class WebSessionCookiesTests
{
    private const string AllowedOrigin = "https://app.example.com";

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static WebSessionCookies Create(bool corsEnabled = true, string sameSite = "Lax") =>
        new(
            Options.Create(new CorsOptions { Enabled = corsEnabled, AllowedOrigins = [AllowedOrigin] }),
            Options.Create(new WebSessionCookieOptions { SameSite = sameSite }),
            new FakeEnvironment(Environments.Production));

    private static DefaultHttpContext Request(string? client, string? origin)
    {
        var context = new DefaultHttpContext();
        if (client is not null)
        {
            context.Request.Headers[WebSessionCookies.ClientHeaderName] = client;
        }

        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        return context;
    }

    [Fact]
    public void IsWebClientRequiresHeaderAndAllowedOrigin()
    {
        var cookies = Create();

        Assert.True(cookies.IsWebClient(Request("web", AllowedOrigin).Request));
        Assert.False(cookies.IsWebClient(Request(null, AllowedOrigin).Request));
        Assert.False(cookies.IsWebClient(Request("web", null).Request));
        Assert.False(cookies.IsWebClient(Request("web", "https://evil.example").Request));
        Assert.False(cookies.IsWebClient(Request("mobile", AllowedOrigin).Request));
    }

    [Fact]
    public void IsWebClientIsFalseWhenCorsDisabled()
    {
        Assert.False(Create(corsEnabled: false).IsWebClient(Request("web", AllowedOrigin).Request));
    }

    [Fact]
    public void WriteSetsHttpOnlySecureScopedCookie()
    {
        var context = new DefaultHttpContext();

        Create().WriteRefreshToken(context.Response, "token-value", DateTime.UtcNow.AddDays(30));

        var header = context.Response.Headers.SetCookie.ToString();
        Assert.Contains("movieapp_rt=token-value", header);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", header, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WriteHonoursSameSiteNone()
    {
        var context = new DefaultHttpContext();

        Create(sameSite: "None").WriteRefreshToken(context.Response, "t", DateTime.UtcNow.AddDays(1));

        Assert.Contains("samesite=none", context.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadReturnsCookieValueAndNullWhenMissing()
    {
        var cookies = Create();
        var context = new DefaultHttpContext();
        Assert.Null(cookies.ReadRefreshToken(context.Request));

        context.Request.Headers.Cookie = "movieapp_rt=abc";
        Assert.Equal("abc", cookies.ReadRefreshToken(context.Request));
    }

    [Fact]
    public void ClearExpiresCookie()
    {
        var context = new DefaultHttpContext();

        Create().Clear(context.Response);

        var header = context.Response.Headers.SetCookie.ToString();
        Assert.Contains("movieapp_rt=;", header);
        Assert.Contains("1970", header);
    }
}
