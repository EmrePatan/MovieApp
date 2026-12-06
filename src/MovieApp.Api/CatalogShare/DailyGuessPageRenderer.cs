using System.Net;
using System.Security.Cryptography;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.Api.CatalogShare;

/// <summary>
/// The shell of the web "movie of the day" page. It carries no puzzle data: clues and results only arrive
/// through the API, so link previews and caches never see them, and the answer is never in this page.
/// </summary>
internal static class DailyGuessPageRenderer
{
    private static readonly string Script = ReadResource("DailyGuessPage.js");
    private static readonly string Styles = ReadResource("DailyGuessPage.css");

    internal static string CreateNonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

    // data: lets the server-blurred scene arrive inside the API response instead of as a separate URL.
    internal static string ContentSecurityPolicy(string nonce, CatalogShareOptions options) =>
        "default-src 'none'; " +
        $"script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; " +
        $"img-src 'self' data: {ImageCdnOrigin(options)}; connect-src 'self'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    internal static string Render(string language, CatalogShareOptions options, string nonce, PublicStoreLinks stores)
    {
        // The resolved content locale is a full tag such as tr-TR; the page only ships Turkish and English.
        var turkish = language.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
        var htmlLanguage = turkish ? "tr" : "en";
        var title = turkish ? "Günün Filmi — Movie Cave" : "Movie of the Day — Movie Cave";
        var description = turkish
            ? "Her gün herkese aynı bir film: bulanık sahneden ve ipuçlarından tahmin et, sonucu spoiler vermeden paylaş. Üyelik gerekmez."
            : "One film a day, the same for everyone: guess it from a blurred scene and clues, then share your result without spoilers. No account needed.";
        var getApp = turkish ? "Uygulamayı indir" : "Get the app";
        var noscript = turkish ? "Bu oyun JavaScript gerektirir." : "This game needs JavaScript.";
        var publicBaseUrl = options.PublicWebBaseUrl.TrimEnd('/');
        var pageUrl = $"{publicBaseUrl}/daily";
        var storeButtons = stores.RenderButtons(PublicStoreLinks.CampaignDaily, string.Empty);

        return $$"""
            <!DOCTYPE html>
            <html lang="{{htmlLanguage}}">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <meta name="theme-color" content="#050508" />
            <meta name="referrer" content="no-referrer" />
            <title>{{Encode(title)}}</title>
            <link rel="canonical" href="{{Encode(pageUrl)}}" />
            <meta name="description" content="{{Encode(description)}}" />
            <meta property="og:type" content="website" />
            <meta property="og:title" content="{{Encode(title)}}" />
            <meta property="og:description" content="{{Encode(description)}}" />
            <meta property="og:url" content="{{Encode(pageUrl)}}" />
            <meta name="twitter:card" content="summary" />
            <meta name="twitter:title" content="{{Encode(title)}}" />
            <meta name="twitter:description" content="{{Encode(description)}}" />
            <link rel="icon" href="/assets/images/movie-cave-logo.png" type="image/png" />
            <style nonce="{{nonce}}">{{Styles}}</style>
            </head>
            <body>
            <div class="wrap">
            <header>
            <img src="/assets/images/movie-cave-logo.png" alt="Movie Cave" />
            <a href="/">{{Encode(getApp)}}</a>{{storeButtons}}
            </header>
            <h1 id="title"></h1>
            <p id="subtitle" class="muted"></p>
            <p id="notice" role="status" aria-live="polite"></p>
            <main id="game" data-image-base="{{Encode(options.ImageCdnBaseUrl.TrimEnd('/'))}}">
            <ol id="slots" class="slots"></ol>
            <section id="clues" aria-live="polite"></section>
            <section id="play" hidden>
            <form id="guess-form" autocomplete="off">
            <label id="guess-label" for="guess-input"></label>
            <input id="guess-input" type="text" maxlength="80" role="combobox" aria-autocomplete="list" aria-expanded="false" aria-controls="suggestions" autocapitalize="off" autocorrect="off" spellcheck="false" />
            <ul id="suggestions" role="listbox" hidden></ul>
            <div class="actions"><button id="guess-submit" class="primary" type="submit"></button></div>
            </form>
            <div class="actions"><button id="skip" class="secondary" type="button"></button></div>
            </section>
            <ul id="past-guesses" class="past" hidden></ul>
            <section id="result" class="result" hidden></section>
            </main>
            <noscript><p>{{Encode(noscript)}}</p></noscript>
            </div>
            <script nonce="{{nonce}}">{{Script}}</script>
            </body>
            </html>
            """;
    }

    private static string ImageCdnOrigin(CatalogShareOptions options) =>
        new Uri(options.ImageCdnBaseUrl).GetLeftPart(UriPartial.Authority);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string ReadResource(string name)
    {
        var assembly = typeof(DailyGuessPageRenderer).Assembly;
        using var stream = assembly.GetManifestResourceStream($"MovieApp.Api.CatalogShare.{name}")
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
