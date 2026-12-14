namespace MovieApp.Application.Validation;

/// <summary>
/// The region of the person making the current request. Set once per request by the API from the
/// <c>X-Region</c> header; empty in background jobs and for apps that do not send it.
/// </summary>
public static class RequestRegion
{
    public const string HeaderName = "X-Region";

    private static readonly AsyncLocal<string?> Value = new();

    public static string? Current => Value.Value;

    /// <summary>Anything that is not a two-letter code is ignored.</summary>
    public static void Set(string? region) =>
        Value.Value = !string.IsNullOrWhiteSpace(region) && WatchProviderRegionValidator.Validate(region).IsValid
            ? WatchProviderRegionValidator.Normalize(region)
            : null;

    /// <summary>An explicit value wins, then the request's region, then the configured default.</summary>
    public static string Resolve(string? explicitRegion, string defaultRegion) =>
        WatchProviderRegionValidator.Normalize(
            !string.IsNullOrWhiteSpace(explicitRegion) ? explicitRegion : Current ?? defaultRegion);
}
