using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace MovieApp.IntegrationTests.Observability;

/// <summary>
/// Needs no PostgreSQL: the connection points at a closed port, so each lookup also writes error
/// events during the request, which carry the scope-enriched <c>RequestPath</c>.
/// </summary>
public sealed class RequestPathRedactionApiTests
{
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=2";

    [Theory]
    [InlineData("GET", "/watchlist/{0}", "/watchlist/***")]
    [InlineData("GET", "/api/public/watchlists/{0}", "/api/public/watchlists/***")]
    [InlineData("POST", "/api/webhooks/plex/{0}", "/api/webhooks/plex/***")]
    public async Task TokenInPath_NeverReachesJsonLogs(string method, string route, string expectedPath)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var sink = new CompactJsonSink();
        await using var factory = new LogCapturingFactory(sink);
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            string.Format(CultureInfo.InvariantCulture, route, token));
        if (request.Method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { });
        }

        using var response = await client.SendAsync(request);

        var lines = sink.Lines.ToArray();
        Assert.DoesNotContain(lines, line => line.Contains(token, StringComparison.Ordinal));

        var events = lines.Select(line => JsonDocument.Parse(line).RootElement)
            .Where(json => json.TryGetProperty("RequestPath", out var path) && path.GetString() == expectedPath)
            .Select(json => json.TryGetProperty("SourceContext", out var source) ? source.GetString() : null)
            .ToArray();

        // The request summary line, and at least one event that only gets RequestPath from the scope.
        Assert.Contains("Serilog.AspNetCore.RequestLoggingMiddleware", events);
        Assert.Contains(events, source => source != "Serilog.AspNetCore.RequestLoggingMiddleware");
    }

    private sealed class CompactJsonSink : ILogEventSink
    {
        private readonly CompactJsonFormatter _formatter = new();

        public ConcurrentQueue<string> Lines { get; } = new();

        public void Emit(LogEvent logEvent)
        {
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            _formatter.Format(logEvent, writer);
            Lines.Enqueue(writer.ToString());
        }
    }

    private sealed class LogCapturingFactory(ILogEventSink sink) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("PostgreSql:ConnectionString", UnreachableDatabase);

            builder.ConfigureAppConfiguration((_, configurationBuilder) =>
            {
                var configuration = IntegrationTestJwtSettings.CreateConfiguration();
                configuration["PostgreSql:ConnectionString"] = UnreachableDatabase;
                configuration["Redis:ConnectionString"] = string.Empty;
                configuration["MovieProviders:Provider"] = "Fake";
                configuration["CatalogShare:PublicWebBaseUrl"] = "https://moviecaveapp.test";
                configuration["CatalogShare:CustomUrlScheme"] = "movieapp";
                configurationBuilder.AddInMemoryCollection(configuration);
            });

            builder.ConfigureServices(services => services.AddSingleton(sink));
        }
    }
}
