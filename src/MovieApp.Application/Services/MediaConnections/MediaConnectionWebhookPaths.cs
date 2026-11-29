using MovieApp.Domain.MediaConnections;

namespace MovieApp.Application.Services.MediaConnections;

public static class MediaConnectionWebhookPaths
{
    public static string BuildPath(string provider, string rawToken)
    {
        var normalized = MediaConnectionProviders.Normalize(provider);
        return $"/api/webhooks/{normalized}/{rawToken}";
    }

    public static string BuildAbsoluteUrl(string? publicApiBaseUrl, string provider, string rawToken)
    {
        var path = BuildPath(provider, rawToken);
        if (string.IsNullOrWhiteSpace(publicApiBaseUrl))
        {
            return path;
        }

        return $"{publicApiBaseUrl.TrimEnd('/')}{path}";
    }
}
