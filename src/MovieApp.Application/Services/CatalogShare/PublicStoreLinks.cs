using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MovieApp.Application.Configuration;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>
/// Store buttons and install tracking for the public web pages. Store URLs come only from
/// <c>MobileAppConfig</c>, the values the app reads too, so the web pages and the API cannot disagree.
/// Every page type has its own campaign tag, so an install can be traced to the page that sent it.
/// </summary>
public sealed record PublicStoreLinks(string AppStoreUrl, string GooglePlayUrl, string AppStoreProviderToken)
{
    public const string CampaignHome = "web_home";
    public const string CampaignListing = "web_listing";
    public const string CampaignMovie = "web_movie";
    public const string CampaignTv = "web_tv";
    public const string CampaignWatchlist = "web_watchlist";
    public const string CampaignRoom = "web_room";
    public const string CampaignProfile = "web_profile";
    public const string CampaignDaily = "web_daily";
    public const string CampaignInvite = "web_invite";

    private const string AppStoreHost = "apps.apple.com";
    private const string GooglePlayHost = "play.google.com";
    private static readonly Regex IosAppIdPattern = new(@"/id(\d+)", RegexOptions.CultureInvariant);

    public static PublicStoreLinks From(MobileAppConfigOptions mobile, CatalogShareOptions share) =>
        new(
            ValidStoreUrl(mobile.Versions.Ios.StoreUrl, AppStoreHost),
            ValidStoreUrl(mobile.Versions.Android.StoreUrl, GooglePlayHost),
            share.AppStoreProviderToken?.Trim() ?? string.Empty);

    public bool HasAppStore => AppStoreUrl.Length > 0;

    public bool HasGooglePlay => GooglePlayUrl.Length > 0;

    /// <summary>The App Store id (digits after "id" in the store URL), or null when none is configured.</summary>
    public string? IosAppId
    {
        get
        {
            var match = HasAppStore ? IosAppIdPattern.Match(AppStoreUrl) : Match.Empty;
            return match.Success ? match.Groups[1].Value : null;
        }
    }

    /// <summary>
    /// App Store link with Apple's campaign tags: <c>ct</c> names the page type, <c>pt</c> is the provider
    /// token from the developer account and is added only when configured.
    /// </summary>
    public string AppStoreLink(string campaign)
    {
        var query = new StringBuilder("mt=8&ct=").Append(Uri.EscapeDataString(campaign));
        if (AppStoreProviderToken.Length > 0)
        {
            query.Append("&pt=").Append(Uri.EscapeDataString(AppStoreProviderToken));
        }

        return AppendQuery(AppStoreUrl, query.ToString());
    }

    /// <summary>Google Play link with the campaign in the install referrer (<c>utm_*</c> pairs).</summary>
    public string GooglePlayLink(string campaign, string? inviteCode = null)
    {
        var referrer = $"utm_source=moviecaveapp_web&utm_medium=web&utm_campaign={campaign}";
        if (!string.IsNullOrEmpty(inviteCode))
        {
            // The app reads this once after the install and offers to join. Only a normalized code gets here.
            referrer += "&invite=" + Uri.EscapeDataString(inviteCode);
        }

        return AppendQuery(GooglePlayUrl, "referrer=" + Uri.EscapeDataString(referrer));
    }

    /// <summary>
    /// Content of the iOS Smart App Banner meta tag. <paramref name="appArgument"/> is the page the installed app
    /// should open (its universal link). Null when no App Store id is configured.
    /// </summary>
    public string? SmartBannerContent(string? appArgument)
    {
        var appId = IosAppId;
        if (appId is null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(appArgument)
            ? $"app-id={appId}"
            : $"app-id={appId}, app-argument={appArgument.Trim()}";
    }

    /// <summary>Store buttons as anchor tags, one per configured store. Empty when neither store is set.</summary>
    public string RenderButtons(string campaign, string cssClass, string? inviteCode = null)
    {
        var classAttribute = cssClass.Length > 0 ? $" class=\"{WebUtility.HtmlEncode(cssClass)}\"" : string.Empty;
        var html = new StringBuilder();
        if (HasAppStore)
        {
            html.Append("<a").Append(classAttribute).Append(" href=\"")
                .Append(WebUtility.HtmlEncode(AppStoreLink(campaign))).Append("\">App Store</a>");
        }

        if (HasGooglePlay)
        {
            html.Append("<a").Append(classAttribute).Append(" href=\"")
                .Append(WebUtility.HtmlEncode(GooglePlayLink(campaign, inviteCode))).Append("\">Google Play</a>");
        }

        return html.ToString();
    }

    private static string AppendQuery(string url, string query) =>
        url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query;

    /// <summary>A store URL is used only when it is HTTPS and on the store's own host, so a wrong config value cannot turn a Google Play button into an App Store link.</summary>
    private static string ValidStoreUrl(string? value, string expectedHost)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.Equals(uri.Host, expectedHost, StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : string.Empty;
    }
}
