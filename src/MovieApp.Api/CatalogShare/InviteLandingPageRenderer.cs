using System.Net;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.InviteCodes;

namespace MovieApp.Api.CatalogShare;

/// <summary>
/// The page behind <c>/join/{code}</c>: who invited you, the code, and the store buttons that carry the
/// code to the install. No script, no data beyond the inviter's display name.
/// </summary>
internal static class InviteLandingPageRenderer
{
    internal static string CreateNonce() => WatchRoomPageRenderer.CreateNonce();

    internal static string ContentSecurityPolicy(string nonce) =>
        $"default-src 'none'; style-src 'nonce-{nonce}'; img-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    internal static string Render(
        InviteCodePreview preview,
        string language,
        CatalogShareOptions options,
        string nonce,
        PublicStoreLinks stores)
    {
        var turkish = language == "tr";
        var (title, body) = Copy(preview.Kind, preview.InviterDisplayName, turkish);
        var publicBaseUrl = options.PublicWebBaseUrl.TrimEnd('/');
        var display = InviteCodeFormat.Display(preview.Code);
        var openApp = turkish ? "Uygulamada aç" : "Open in app";
        var codeLabel = turkish ? "Davet kodun" : "Your invite code";
        var steps = turkish
            ? "Uygulamayı kur, hesap aç ve başlangıç ekranında “Davet kodum var” seçeneğine bu kodu yaz. Android'de kod kendiliğinden dolar."
            : "Install the app, sign up and enter this code under “I have an invite code” on the start screen. On Android it fills in by itself.";

        var openAppLink = options.WatchRoomAppLinksEnabled
            ? $"<a href=\"{Encode($"{options.CustomUrlScheme}://join/{preview.Code}")}\">{Encode(openApp)}</a>"
            : string.Empty;
        var roomLink = preview.RoomToken is null
            ? string.Empty
            : $"<a href=\"{Encode($"{publicBaseUrl}/watch/{preview.RoomToken}?c={preview.Code}")}\">{Encode(turkish ? "Odayı tarayıcıda aç" : "Open the room in your browser")}</a>";
        var storeButtons = stores.RenderButtons(PublicStoreLinks.CampaignInvite, string.Empty, preview.Code);

        return $$"""
            <!DOCTYPE html>
            <html lang="{{(turkish ? "tr" : "en")}}">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <meta name="theme-color" content="#050508" />
            <meta name="robots" content="noindex, nofollow" />
            <meta name="referrer" content="no-referrer" />
            <title>{{Encode(title)}} — Movie Cave</title>
            <meta name="description" content="{{Encode(body)}}" />
            <meta property="og:type" content="website" />
            <meta property="og:title" content="{{Encode(title)}}" />
            <meta property="og:description" content="{{Encode(body)}}" />
            <meta property="og:image" content="{{Encode(publicBaseUrl)}}/assets/images/watch-room-invite.jpg" />
            <meta name="twitter:card" content="summary_large_image" />
            <link rel="icon" href="/assets/images/movie-cave-logo.png" type="image/png" />
            <style nonce="{{nonce}}">
            body{margin:0;background:#050508;color:#f4f4f8;font:16px/1.5 system-ui,sans-serif}
            .wrap{max-width:440px;margin:0 auto;padding:32px 20px;text-align:center}
            img{width:72px;height:72px;border-radius:16px}
            h1{font-size:22px;margin:20px 0 8px}
            p{color:#b8b8c4;margin:0 0 16px}
            .code{display:inline-block;margin:8px 0 20px;padding:12px 20px;border-radius:12px;background:#14141c;border:1px solid #2a2a38;color:#fff;font-size:28px;font-weight:700;letter-spacing:.14em}
            .links{display:flex;flex-wrap:wrap;gap:10px;justify-content:center}
            a{color:#fff;background:#e50914;padding:10px 16px;border-radius:10px;text-decoration:none;font-weight:600}
            </style>
            </head>
            <body>
            <div class="wrap">
            <img src="/assets/images/movie-cave-logo.png" alt="Movie Cave" />
            <h1>{{Encode(title)}}</h1>
            <p>{{Encode(body)}}</p>
            <p>{{Encode(codeLabel)}}</p>
            <div class="code">{{Encode(display)}}</div>
            <p>{{Encode(steps)}}</p>
            <div class="links">{{openAppLink}}{{roomLink}}{{storeButtons}}</div>
            </div>
            </body>
            </html>
            """;
    }

    private static (string Title, string Body) Copy(string kind, string? inviter, bool turkish)
    {
        var name = string.IsNullOrWhiteSpace(inviter) ? null : inviter;
        return kind switch
        {
            InviteCodeKinds.Watchlist => turkish
                ? (name is null ? "Ortak bir listeye davetlisin" : $"{name} seni ortak listesine çağırıyor",
                    "Birlikte film ve dizi ekleyebileceğiniz bir liste.")
                : (name is null ? "You are invited to a shared list" : $"{name} invited you to a shared list",
                    "A list you can add films and shows to together."),
            InviteCodeKinds.Room => turkish
                ? (name is null ? "Bu akşam ne izleyelim?" : $"{name} seninle film seçmek istiyor",
                    "Filmleri kaydır, ortak beğeniyi bulun.")
                : (name is null ? "What should we watch tonight?" : $"{name} wants to pick a film with you",
                    "Swipe films and find one you all like."),
            _ => turkish
                ? (name is null ? "Movie Cave'de seni takip etmeye çağırıyorlar" : $"{name} Movie Cave'de seni takip etmeye çağırıyor",
                    "İzlediklerini ve listelerini birbirinize gösterin.")
                : (name is null ? "You are invited to follow on Movie Cave" : $"{name} invited you to follow them on Movie Cave",
                    "Share what you watch and your lists with each other."),
        };
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
