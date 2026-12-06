using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class PublicStoreLinksTests
{
    private const string AppStoreUrl = "https://apps.apple.com/app/id6814454427";
    private const string GooglePlayUrl = "https://play.google.com/store/apps/details?id=com.movieapp.mobile";

    /// <summary>Store URLs as the app config ships them; shared with the renderer tests.</summary>
    internal static MobileAppConfigOptions StoreConfig() => new()
    {
        Versions = new MobileAppConfigVersionsOptions
        {
            Ios = new MobileAppConfigPlatformVersionOptions { StoreUrl = AppStoreUrl },
            Android = new MobileAppConfigPlatformVersionOptions { StoreUrl = GooglePlayUrl },
        },
    };

    private static CatalogShareOptions Share(string providerToken = "") => new()
    {
        PublicWebBaseUrl = "https://moviecaveapp.com",
        AppStoreProviderToken = providerToken,
    };

    [Fact]
    public void From_ReadsStoreUrlsFromMobileAppConfig()
    {
        var links = PublicStoreLinks.From(StoreConfig(), Share());

        Assert.Equal(AppStoreUrl, links.AppStoreUrl);
        Assert.Equal(GooglePlayUrl, links.GooglePlayUrl);
        Assert.Equal("6814454427", links.IosAppId);
    }

    [Fact]
    public void From_DropsStoreUrlOnTheWrongHost()
    {
        // Android must not fall back to the App Store link when its own URL is missing or wrong.
        var config = StoreConfig();
        config.Versions.Android.StoreUrl = AppStoreUrl;

        var links = PublicStoreLinks.From(config, Share());

        Assert.False(links.HasGooglePlay);
        Assert.DoesNotContain("Google Play", links.RenderButtons(PublicStoreLinks.CampaignHome, string.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void From_RejectsPlainHttpStoreUrl()
    {
        var config = StoreConfig();
        config.Versions.Ios.StoreUrl = "http://apps.apple.com/app/id6814454427";

        var links = PublicStoreLinks.From(config, Share());

        Assert.False(links.HasAppStore);
        Assert.Null(links.IosAppId);
        Assert.Null(links.SmartBannerContent(null));
    }

    [Fact]
    public void AppStoreLink_CarriesCampaignAndMediaTypeWithoutProviderTokenByDefault()
    {
        var links = PublicStoreLinks.From(StoreConfig(), Share());

        Assert.Equal(
            "https://apps.apple.com/app/id6814454427?mt=8&ct=web_tv",
            links.AppStoreLink(PublicStoreLinks.CampaignTv));
    }

    [Fact]
    public void AppStoreLink_AddsProviderTokenWhenConfigured()
    {
        var links = PublicStoreLinks.From(StoreConfig(), Share(providerToken: "12345678"));

        Assert.Equal(
            "https://apps.apple.com/app/id6814454427?mt=8&ct=web_room&pt=12345678",
            links.AppStoreLink(PublicStoreLinks.CampaignRoom));
    }

    [Fact]
    public void GooglePlayLink_PutsCampaignInEncodedReferrer()
    {
        var links = PublicStoreLinks.From(StoreConfig(), Share());

        Assert.Equal(
            "https://play.google.com/store/apps/details?id=com.movieapp.mobile"
            + "&referrer=utm_source%3Dmoviecaveapp_web%26utm_medium%3Dweb%26utm_campaign%3Dweb_profile",
            links.GooglePlayLink(PublicStoreLinks.CampaignProfile));
    }

    [Fact]
    public void SmartBannerContent_UsesIosAppIdAndOptionalArgument()
    {
        var links = PublicStoreLinks.From(StoreConfig(), Share());

        Assert.Equal("app-id=6814454427", links.SmartBannerContent(null));
        Assert.Equal(
            "app-id=6814454427, app-argument=https://moviecaveapp.com/watchlist/abc",
            links.SmartBannerContent("https://moviecaveapp.com/watchlist/abc"));
    }

    [Fact]
    public void RenderButtons_EmitsOnlyConfiguredStoresWithoutClassWhenEmpty()
    {
        var config = StoreConfig();
        config.Versions.Android.StoreUrl = string.Empty;
        var links = PublicStoreLinks.From(config, Share());

        var html = links.RenderButtons(PublicStoreLinks.CampaignDaily, string.Empty);

        Assert.Equal(
            "<a href=\"https://apps.apple.com/app/id6814454427?mt=8&amp;ct=web_daily\">App Store</a>",
            html);
    }
}
