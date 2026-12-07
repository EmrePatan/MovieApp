using System.Net;
using System.Security.Cryptography;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.InviteCodes;

namespace MovieApp.Api.CatalogShare;

/// <summary>
/// The shell of the web voting page. It carries no room data: names and films only arrive through the
/// API, so link previews and caches never see them.
/// </summary>
internal static class WatchRoomPageRenderer
{
    private static readonly string Script = ReadResource("WatchRoomPage.js");
    private static readonly string Styles = ReadResource("WatchRoomPage.css");

    internal static string CreateNonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

    internal static string ContentSecurityPolicy(string nonce, CatalogShareOptions options) =>
        "default-src 'none'; " +
        $"script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; " +
        $"img-src 'self' {new Uri(options.ImageCdnBaseUrl).GetLeftPart(UriPartial.Authority)}; connect-src 'self'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <param name="token">Must already have passed the token format check.</param>
    internal static string Render(
        string token,
        string language,
        CatalogShareOptions options,
        string nonce,
        PublicStoreLinks stores,
        string? inviteCode = null)
    {
        var turkish = language == "tr";
        var htmlLanguage = turkish ? "tr" : "en";
        var title = turkish ? "Bu akşam ne izleyelim? — Movie Cave" : "What should we watch tonight? — Movie Cave";
        var description = turkish
            ? "Davet edildin: filmleri kaydır, ortak beğeniyi bulun. Uygulama gerekmez."
            : "You are invited: swipe films and find one you all like. No app needed.";
        var getApp = turkish ? "Uygulamayı indir" : "Get the app";
        var openApp = turkish ? "Uygulamada aç" : "Open in app";
        var publicBaseUrl = options.PublicWebBaseUrl.TrimEnd('/');
        var image = $"{publicBaseUrl}/assets/images/watch-room-invite.jpg";
        var pageUrl = $"{publicBaseUrl}/watch/{token}";
        var storeButtons = stores.RenderButtons(PublicStoreLinks.CampaignRoom, string.Empty, inviteCode);

        // An installed version without the room screen cannot open this, so it waits for the same switch
        // as universal links.
        var openAppLink = options.WatchRoomAppLinksEnabled
            ? $"<a href=\"{Encode($"{options.CustomUrlScheme}://watch/{token}")}\">{Encode(openApp)}</a>"
            : string.Empty;

        var codeLine = string.IsNullOrEmpty(inviteCode)
            ? string.Empty
            : $"<p class=\"invite-code\">{Encode(turkish ? "Davet kodun" : "Your invite code")}: <strong>{Encode(InviteCodeFormat.Display(inviteCode))}</strong></p>";

        return $$"""
            <!DOCTYPE html>
            <html lang="{{htmlLanguage}}">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <meta name="theme-color" content="#050508" />
            <meta name="robots" content="noindex, nofollow" />
            <meta name="referrer" content="no-referrer" />
            <title>{{Encode(title)}}</title>
            <meta name="description" content="{{Encode(description)}}" />
            <meta property="og:type" content="website" />
            <meta property="og:title" content="{{Encode(title)}}" />
            <meta property="og:description" content="{{Encode(description)}}" />
            <meta property="og:url" content="{{Encode(pageUrl)}}" />
            <meta property="og:image" content="{{Encode(image)}}" />
            <meta property="og:image:width" content="1200" />
            <meta property="og:image:height" content="630" />
            <meta name="twitter:card" content="summary_large_image" />
            <meta name="twitter:title" content="{{Encode(title)}}" />
            <meta name="twitter:description" content="{{Encode(description)}}" />
            <meta name="twitter:image" content="{{Encode(image)}}" />
            <link rel="icon" href="/assets/images/movie-cave-logo.png" type="image/png" />
            <style nonce="{{nonce}}">{{Styles}}</style>
            </head>
            <body>
            <div class="wrap">
            <header>
            <img src="/assets/images/movie-cave-logo.png" alt="Movie Cave" />
            <div class="links">{{openAppLink}}<a id="store-link" href="{{Encode(publicBaseUrl)}}/app">{{Encode(getApp)}}</a>{{storeButtons}}</div>
            </header>
            {{codeLine}}<p id="notice" role="status"></p>
            <main id="room" data-token="{{Encode(token)}}" data-image-base="{{Encode(options.ImageCdnBaseUrl.TrimEnd('/'))}}"></main>
            </div>
            <script nonce="{{nonce}}">{{Script}}</script>
            </body>
            </html>
            """;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string ReadResource(string name)
    {
        var assembly = typeof(WatchRoomPageRenderer).Assembly;
        using var stream = assembly.GetManifestResourceStream($"MovieApp.Api.CatalogShare.{name}")
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
