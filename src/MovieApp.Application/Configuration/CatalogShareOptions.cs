namespace MovieApp.Application.Configuration;

public sealed class CatalogShareOptions
{
    public const string SectionName = "CatalogShare";

    /// <summary>
    /// Public HTTPS web origin used in share links and Open Graph metadata (for example https://moviecaveapp.com).
    /// </summary>
    public string PublicWebBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// HTTPS origin used only for "Open in app" handoff (for example https://open.moviecaveapp.com).
    /// When empty, derived as open.&lt;PublicWebBaseUrl host&gt;.
    /// </summary>
    public string PublicAppOpenWebBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Apple Developer Team ID for Universal Links (for example ABCDE12345).
    /// </summary>
    public string IosTeamId { get; set; } = string.Empty;

    /// <summary>
    /// Production Android signing certificate SHA-256 fingerprint for verified App Links.
    /// </summary>
    public string AndroidAppLinkSha256Fingerprint { get; set; } = string.Empty;

    /// <summary>
    /// Apple Link Maker provider token (<c>pt</c>) added to App Store buttons on the public web pages.
    /// Empty leaves <c>pt</c> out; the campaign tag <c>ct</c> is sent either way.
    /// </summary>
    public string AppStoreProviderToken { get; set; } = string.Empty;

    public string CustomUrlScheme { get; set; } = "movieapp";

    /// <summary>
    /// Lets installed apps open watch room links. Turn on only after an app version with the room
    /// screen is in the stores: older versions would open the link and show nothing.
    /// </summary>
    public bool WatchRoomAppLinksEnabled { get; set; }

    /// <summary>
    /// TMDB image CDN base (no trailing path segment); poster paths are appended.
    /// </summary>
    public string ImageCdnBaseUrl { get; set; } = "https://image.tmdb.org/t/p/w500";
}
