using Serilog.Core;
using Serilog.Events;

namespace MovieApp.Api.Observability;

/// <summary>
/// ASP.NET adds <c>RequestPath</c> to every event written while a request runs, which structured sinks
/// store. Redacting the request summary line alone would leave the token on all the others.
/// </summary>
internal sealed class RequestPathRedactionEnricher : ILogEventEnricher
{
    private const string PropertyName = "RequestPath";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (logEvent.Properties.TryGetValue(PropertyName, out var value)
            && value is ScalarValue { Value: string path })
        {
            var redacted = RequestPathRedaction.Redact(path);
            if (!string.Equals(redacted, path, StringComparison.Ordinal))
            {
                logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(PropertyName, redacted));
            }
        }
    }
}
