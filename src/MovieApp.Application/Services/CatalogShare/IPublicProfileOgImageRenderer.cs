namespace MovieApp.Application.Services.CatalogShare;

public interface IPublicProfileOgImageRenderer
{
    /// <summary>Renders the 1200x630 link-preview PNG for an already-authorised public profile.</summary>
    Task<byte[]> RenderPngAsync(PublicProfilePageModel model, CancellationToken cancellationToken = default);
}
