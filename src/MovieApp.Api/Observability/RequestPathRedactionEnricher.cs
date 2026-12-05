using Serilog.Core;
using Serilog.Events;

namespace MovieApp.Api.Observability;

/// <summary>
/// ASP.NET adds <c>RequestPath</c> to every event written while a request runs, which structured sinks
/// store. Redacting the request summary line alone would leave the token on all the others.
/// <c>Path</c> is what the hosting "Request starting/finished" events use when their level is enabled.
/// </summary>
internal sealed class RequestPathRedactionEnricher : ILogEventEnricher
{
    private static readonly string[] PropertyNames = ["RequestPath", "Path"];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var propertyName in PropertyNames)
        {
            if (logEvent.Properties.TryGetValue(propertyName, out var value)
                && value is ScalarValue { Value: string path })
            {
                var redacted = RequestPathRedaction.Redact(path);
                if (!string.Equals(redacted, path, StringComparison.Ordinal))
                {
                    logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(propertyName, redacted));
                }
            }
        }
    }
}
