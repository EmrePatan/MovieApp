namespace MovieApp.Application.Services.CatalogShare;

public interface IPublicProfilePageService
{
    /// <summary>Null when there is no public profile for the handle (never opted in, private, switched off).</summary>
    Task<PublicProfilePageModel?> TryBuildPageAsync(
        string handle,
        string? acceptLanguageHeader,
        CancellationToken cancellationToken = default);
}
