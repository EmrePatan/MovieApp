using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.InviteCodes;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.WatchlistShare;

namespace MovieApp.Api.CatalogShare;

public static class CatalogShareEndpointRouteBuilderExtensions
{
    private const string AppleAppSiteAssociationPath = "/.well-known/apple-app-site-association";
    private const string AssetLinksPath = "/.well-known/assetlinks.json";

    public static IEndpointRouteBuilder MapCatalogShareEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/", HandleHomePageAsync);
        endpoints.MapGet("/sitemap.xml", HandleSitemapAsync);
        endpoints.MapGet("/movies", HandleMoviesListingAsync);
        endpoints.MapGet("/tv", HandleTvListingAsync);
        // The segment is "slug-year-id22" (readable) or a bare GUID (old shared links, redirected to the readable form).
        endpoints.MapGet("/movie/{segment}", HandleMoviePageAsync);
        endpoints.MapGet("/tv/{segment}", HandleTvPageAsync);
        endpoints.MapGet("/watchlist/{token}", HandleWatchlistSharePageAsync);
        endpoints.MapGet("/daily", HandleDailyGuessPage);
        endpoints.MapGet("/watch/{token}", HandleWatchRoomPage);
        endpoints.MapGet("/join/{code}", HandleInviteLandingPageAsync);
        endpoints.MapGet("/u/{handle}", HandlePublicProfilePageAsync);
        endpoints.MapGet("/u/{handle}/og.png", HandlePublicProfileOgImageAsync);
        endpoints.MapGet(AppleAppSiteAssociationPath, HandleAppleAppSiteAssociation);
        endpoints.MapGet(AssetLinksPath, HandleAssetLinks);

        return endpoints;
    }

    private static async Task<IResult> HandleHomePageAsync(
        HttpContext httpContext,
        [FromServices] IPublicWebLandingService landingService,
        [FromServices] PublicWebSiteRenderer renderer,
        CancellationToken cancellationToken)
    {
        var locale = ResolveContentLocale(httpContext);
        var model = await landingService.GetHomeAsync(locale, cancellationToken);
        return HtmlResult(renderer.RenderLanding(model, locale));
    }

    /// <summary>Home, film and series pages only. Profiles, watchlists and watch rooms are never listed.</summary>
    private static async Task<IResult> HandleSitemapAsync(
        HttpContext httpContext,
        [FromServices] IPublicWebLandingService landingService,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        CancellationToken cancellationToken)
    {
        var entries = await landingService.GetSitemapEntriesAsync(cancellationToken);
        var xml = PublicSitemap.Build(catalogShareOptions.Value.PublicWebBaseUrl, entries);
        httpContext.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Content(xml, "application/xml; charset=utf-8");
    }

    private static async Task<IResult> HandleMoviesListingAsync(
        HttpContext httpContext,
        [FromServices] IPublicWebLandingService landingService,
        [FromServices] PublicWebSiteRenderer renderer,
        CancellationToken cancellationToken)
    {
        var locale = ResolveContentLocale(httpContext);
        var model = await landingService.GetMoviesListingAsync(locale, cancellationToken);
        return HtmlResult(renderer.RenderListing(model, locale));
    }

    private static async Task<IResult> HandleTvListingAsync(
        HttpContext httpContext,
        [FromServices] IPublicWebLandingService landingService,
        [FromServices] PublicWebSiteRenderer renderer,
        CancellationToken cancellationToken)
    {
        var locale = ResolveContentLocale(httpContext);
        var model = await landingService.GetTvListingAsync(locale, cancellationToken);
        return HtmlResult(renderer.RenderListing(model, locale));
    }

    private static async Task<IResult> HandleMoviePageAsync(
        string segment,
        HttpContext httpContext,
        [FromServices] ICatalogPublicSharePageService pageService,
        [FromServices] CatalogPublicSharePageRenderer renderer,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        CancellationToken cancellationToken)
    {
        if (!CatalogPathSegment.TryParseId(segment, out var id) || !IsValidCatalogId(id))
        {
            return NotFoundHtml(httpContext, renderer);
        }

        var openRedirect = TryRedirectAppOpenHostToCanonical(httpContext, catalogShareOptions.Value, "movie", id);
        if (openRedirect is not null)
        {
            return openRedirect;
        }

        var locale = ResolveContentLocale(httpContext);
        var model = await pageService.TryGetMoviePageAsync(id, locale, cancellationToken);
        if (model is null)
        {
            return NotFoundHtml(httpContext, renderer);
        }

        return TryRedirectToCanonicalSegment(httpContext, segment, model) ?? HtmlResult(renderer.RenderContentPage(model, locale));
    }

    private static async Task<IResult> HandleTvPageAsync(
        string segment,
        HttpContext httpContext,
        [FromServices] ICatalogPublicSharePageService pageService,
        [FromServices] CatalogPublicSharePageRenderer renderer,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        CancellationToken cancellationToken)
    {
        if (!CatalogPathSegment.TryParseId(segment, out var id) || !IsValidCatalogId(id))
        {
            return NotFoundHtml(httpContext, renderer);
        }

        var openRedirect = TryRedirectAppOpenHostToCanonical(httpContext, catalogShareOptions.Value, "tv", id);
        if (openRedirect is not null)
        {
            return openRedirect;
        }

        var locale = ResolveContentLocale(httpContext);
        var model = await pageService.TryGetTvShowPageAsync(id, locale, cancellationToken);
        if (model is null)
        {
            return NotFoundHtml(httpContext, renderer);
        }

        return TryRedirectToCanonicalSegment(httpContext, segment, model) ?? HtmlResult(renderer.RenderContentPage(model, locale));
    }

    /// <summary>
    /// Old GUID links, a wrong slug or a non-canonical id spelling all end up on the one readable URL (301).
    /// The query string is kept so campaign tags survive.
    /// </summary>
    private static IResult? TryRedirectToCanonicalSegment(
        HttpContext httpContext,
        string requestedSegment,
        CatalogPublicSharePageModel model)
    {
        if (string.IsNullOrEmpty(model.CanonicalSegment)
            || string.Equals(requestedSegment, model.CanonicalSegment, StringComparison.Ordinal))
        {
            return null;
        }

        var target = model.CanonicalPageUrl + httpContext.Request.QueryString.Value;
        httpContext.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Redirect(target, permanent: true);
    }

    private static async Task<IResult> HandleWatchlistSharePageAsync(
        string token,
        HttpContext httpContext,
        [FromServices] IPublicWatchlistSharePageService pageService,
        [FromServices] PublicWebSiteRenderer renderer,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        CancellationToken cancellationToken)
    {
        if (!WatchlistShareTokenParser.IsValidPublicToken(token))
        {
            return await WatchlistShareUnavailableAsync(pageService, renderer, token, cancellationToken);
        }

        var openRedirect = TryRedirectAppOpenHostToWatchlistCanonical(httpContext, catalogShareOptions.Value, token);
        if (openRedirect is not null)
        {
            return openRedirect;
        }

        var locale = ResolveContentLocale(httpContext);
        var model = await pageService.BuildPageAsync(token, locale, cancellationToken);
        var openAppUrl = CatalogShareWebUrls.BuildWatchlistAppOpenUrl(catalogShareOptions.Value, token);
        var statusCode = model.IsUnavailable
            ? StatusCodes.Status404NotFound
            : StatusCodes.Status200OK;

        return WatchlistHtmlResult(
            renderer.RenderWatchlistSharePage(model, locale, openAppUrl),
            statusCode);
    }

    /// <summary>
    /// Public member profile. 404 (and noindex) for everything that is not an opted-in public profile;
    /// "no such handle" and "profile switched off" are deliberately indistinguishable.
    /// </summary>
    private static async Task<IResult> HandlePublicProfilePageAsync(
        string handle,
        HttpContext httpContext,
        [FromServices] IPublicProfilePageService pageService,
        [FromServices] PublicWebSiteRenderer renderer,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        CancellationToken cancellationToken)
    {
        var locale = ResolveContentLocale(httpContext);
        if (CatalogShareWebUrls.IsAppOpenRequestHost(httpContext.Request.Host.Host, catalogShareOptions.Value))
        {
            return Results.Redirect(
                CatalogShareWebUrls.BuildProfileCanonicalUrl(catalogShareOptions.Value, handle.ToLowerInvariant()),
                permanent: false);
        }

        var model = await pageService.TryBuildPageAsync(handle, locale, cancellationToken);
        return model is null
            ? new ProfileHtmlResult(renderer.RenderNotFoundPage(locale), StatusCodes.Status404NotFound)
            : new ProfileHtmlResult(renderer.RenderPublicProfilePage(model, locale), StatusCodes.Status200OK);
    }

    private static async Task<IResult> HandlePublicProfileOgImageAsync(
        string handle,
        HttpContext httpContext,
        [FromServices] IPublicProfilePageService pageService,
        [FromServices] IPublicProfileOgImageRenderer ogRenderer,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        var model = await pageService.TryBuildPageAsync(handle, acceptLanguageHeader: null, cancellationToken);
        if (model is null)
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return Results.NotFound();
        }

        var png = await ogRenderer.RenderPngAsync(model, cancellationToken);
        httpContext.Response.Headers.CacheControl = "public, max-age=300";
        return Results.File(png, "image/png");
    }

    private static async Task<IResult> WatchlistShareUnavailableAsync(
        IPublicWatchlistSharePageService pageService,
        PublicWebSiteRenderer renderer,
        string token,
        CancellationToken cancellationToken)
    {
        var model = await pageService.BuildPageAsync(token, acceptLanguageHeader: null, cancellationToken);
        return WatchlistHtmlResult(
            renderer.RenderWatchlistSharePage(model, acceptLanguageHeader: null, openAppUrl: "/"),
            StatusCodes.Status404NotFound);
    }

    private static DailyGuessHtmlResult HandleDailyGuessPage(
        HttpContext httpContext,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        [FromServices] IOptions<MobileAppConfigOptions> mobileAppConfigOptions)
    {
        var options = catalogShareOptions.Value;
        var nonce = DailyGuessPageRenderer.CreateNonce();
        var stores = PublicStoreLinks.From(mobileAppConfigOptions.Value, options);
        var html = DailyGuessPageRenderer.Render(ResolveContentLocale(httpContext), options, nonce, stores);

        // The page is a fixed shell, so it may be cached; the puzzle itself never rides in it.
        httpContext.Response.Headers.ContentSecurityPolicy = DailyGuessPageRenderer.ContentSecurityPolicy(nonce, options);
        httpContext.Response.Headers.XContentTypeOptions = "nosniff";
        return new DailyGuessHtmlResult(html);
    }

    /// <summary>The page is the same for every valid-looking token; the API decides whether a room exists.</summary>
    private static async Task<IResult> HandleWatchRoomPage(
        string token,
        HttpContext httpContext,
        [FromServices] IInviteCodeService inviteCodes,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        [FromServices] IOptions<MobileAppConfigOptions> mobileAppConfigOptions,
        [FromServices] CatalogPublicSharePageRenderer notFoundRenderer)
    {
        if (!WatchlistShareTokenParser.IsValidPublicToken(token))
        {
            return NotFoundHtml(httpContext, notFoundRenderer);
        }

        var nonce = WatchRoomPageRenderer.CreateNonce();
        var language = ResolveContentLocale(httpContext).StartsWith("tr", StringComparison.OrdinalIgnoreCase)
            ? "tr"
            : "en";
        var headers = httpContext.Response.Headers;
        headers.CacheControl = "no-store";
        headers.Vary = "Accept-Language";
        headers.ContentSecurityPolicy = WatchRoomPageRenderer.ContentSecurityPolicy(nonce, catalogShareOptions.Value);
        headers["Referrer-Policy"] = "no-referrer";
        headers.XContentTypeOptions = "nosniff";
        headers["X-Robots-Tag"] = "noindex, nofollow";

        var stores = PublicStoreLinks.From(mobileAppConfigOptions.Value, catalogShareOptions.Value);
        var inviteCode = await ResolveRoomInviteCodeAsync(httpContext, token, inviteCodes);
        return Results.Content(
            WatchRoomPageRenderer.Render(token, language, catalogShareOptions.Value, nonce, stores, inviteCode),
            "text/html; charset=utf-8");
    }

    /// <summary>
    /// The room link may carry <c>?c=CODE</c>. It only shows when it is a live room code for this very room,
    /// so a made-up or reused code never appears on someone else's page. Link preview bots are not counted.
    /// </summary>
    private static async Task<string?> ResolveRoomInviteCodeAsync(
        HttpContext httpContext,
        string token,
        IInviteCodeService inviteCodes)
    {
        var raw = httpContext.Request.Query["c"].ToString();
        if (raw.Length == 0)
        {
            return null;
        }

        var preview = await inviteCodes.PreviewAsync(raw, httpContext.RequestAborted);
        if (preview is not { Kind: InviteCodeKinds.Room } || !string.Equals(preview.RoomToken, token, StringComparison.Ordinal))
        {
            return null;
        }

        // Count the open only for the room this code belongs to, so a code of another kind or room is not inflated.
        if (!IsLinkPreviewBot(httpContext))
        {
            await inviteCodes.RecordOpenedAsync(raw, httpContext.RequestAborted);
        }

        return preview.Code;
    }

    private static async Task<IResult> HandleInviteLandingPageAsync(
        string code,
        HttpContext httpContext,
        [FromServices] IInviteCodeService inviteCodes,
        [FromServices] IOptions<CatalogShareOptions> catalogShareOptions,
        [FromServices] IOptions<MobileAppConfigOptions> mobileAppConfigOptions,
        [FromServices] CatalogPublicSharePageRenderer notFoundRenderer)
    {
        var preview = IsLinkPreviewBot(httpContext)
            ? await inviteCodes.PreviewAsync(code, httpContext.RequestAborted)
            : await inviteCodes.RecordOpenedAsync(code, httpContext.RequestAborted);
        if (preview is null)
        {
            return NotFoundHtml(httpContext, notFoundRenderer);
        }

        var nonce = InviteLandingPageRenderer.CreateNonce();
        var language = ResolveContentLocale(httpContext).StartsWith("tr", StringComparison.OrdinalIgnoreCase)
            ? "tr"
            : "en";
        var headers = httpContext.Response.Headers;
        headers.CacheControl = "no-store";
        headers.Vary = "Accept-Language";
        headers.ContentSecurityPolicy = InviteLandingPageRenderer.ContentSecurityPolicy(nonce);
        headers["Referrer-Policy"] = "no-referrer";
        headers.XContentTypeOptions = "nosniff";
        headers["X-Robots-Tag"] = "noindex, nofollow";

        var stores = PublicStoreLinks.From(mobileAppConfigOptions.Value, catalogShareOptions.Value);
        return Results.Content(
            InviteLandingPageRenderer.Render(preview, language, catalogShareOptions.Value, nonce, stores),
            "text/html; charset=utf-8");
    }

    private static readonly string[] LinkPreviewAgents =
    [
        "bot", "crawler", "spider", "preview", "facebookexternalhit", "whatsapp", "slack", "telegram", "discord",
        "skype", "linkedin", "embedly", "pinterest", "vkshare",
    ];

    /// <summary>Messengers fetch a link the moment it is pasted. That is not a person opening it.</summary>
    private static bool IsLinkPreviewBot(HttpContext httpContext)
    {
        var agent = httpContext.Request.Headers.UserAgent.ToString();
        return agent.Length == 0
            || LinkPreviewAgents.Any(marker => agent.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static IResult HandleAppleAppSiteAssociation([FromServices] IOptions<CatalogShareOptions> options)
    {
        var teamId = options.Value.IosTeamId?.Trim();
        var payload = new Dictionary<string, object>
        {
            ["applinks"] = new Dictionary<string, object>
            {
                ["apps"] = Array.Empty<string>(),
                ["details"] = string.IsNullOrWhiteSpace(teamId)
                    ? Array.Empty<object>()
                    : new object[]
                    {
                        new Dictionary<string, object>
                        {
                            ["appID"] = $"{teamId}.com.movieapp.mobile",
                            ["paths"] = options.Value.WatchRoomAppLinksEnabled
                                ? new[] { "/movie/*", "/tv/*", "/watchlist/*", "/watch/*", "/u/*", "/join/*" }
                                : new[] { "/movie/*", "/tv/*", "/watchlist/*", "/u/*" },
                        },
                    },
            },
        };

        return Results.Json(payload, new JsonSerializerOptions { WriteIndented = false });
    }

    private static IResult HandleAssetLinks([FromServices] IOptions<CatalogShareOptions> options)
    {
        var fingerprint = options.Value.AndroidAppLinkSha256Fingerprint?.Trim();
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            return Results.Json(Array.Empty<object>());
        }

        var payload = new object[]
        {
            new Dictionary<string, object>
            {
                ["relation"] = new[] { "delegate_permission/common.handle_all_urls" },
                ["target"] = new Dictionary<string, object>
                {
                    ["namespace"] = "android_app",
                    ["package_name"] = "com.movieapp.mobile",
                    ["sha256_cert_fingerprints"] = new[] { fingerprint },
                },
            },
        };

        return Results.Json(payload);
    }

    private static bool IsValidCatalogId(Guid id) => id != Guid.Empty;

    private static IResult? TryRedirectAppOpenHostToCanonical(
        HttpContext httpContext,
        CatalogShareOptions options,
        string segment,
        Guid id)
    {
        if (!CatalogShareWebUrls.IsAppOpenRequestHost(httpContext.Request.Host.Host, options))
        {
            return null;
        }

        var canonicalUrl = CatalogShareWebUrls.BuildCanonicalUrl(options, segment, id);
        return Results.Redirect(canonicalUrl, permanent: false);
    }

    private static IResult? TryRedirectAppOpenHostToWatchlistCanonical(
        HttpContext httpContext,
        CatalogShareOptions options,
        string token)
    {
        if (!CatalogShareWebUrls.IsAppOpenRequestHost(httpContext.Request.Host.Host, options))
        {
            return null;
        }

        var canonicalUrl = CatalogShareWebUrls.BuildWatchlistCanonicalUrl(options, token);
        return Results.Redirect(canonicalUrl, permanent: false);
    }

    private static PublicCatalogHtmlResult NotFoundHtml(HttpContext httpContext, CatalogPublicSharePageRenderer renderer)
    {
        var locale = ResolveContentLocale(httpContext);
        return HtmlResult(renderer.RenderNotFoundPage(locale), StatusCodes.Status404NotFound, cacheSeconds: 60);
    }

    private static string ResolveContentLocale(HttpContext httpContext) =>
        ContentLocaleResolver.ResolveFromAcceptLanguage(httpContext.Request.Headers.AcceptLanguage.ToString());

    private static PublicCatalogHtmlResult HtmlResult(string html, int statusCode = StatusCodes.Status200OK, int cacheSeconds = 300) =>
        new(html, statusCode, cacheSeconds);

    private static WatchlistShareHtmlResult WatchlistHtmlResult(string html, int statusCode) =>
        new(html, statusCode);

    private sealed class PublicCatalogHtmlResult(string html, int statusCode, int cacheSeconds) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = statusCode;
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            httpContext.Response.Headers.CacheControl = $"public, max-age={cacheSeconds}";
            httpContext.Response.Headers.Vary = "Accept-Language";
            await httpContext.Response.WriteAsync(html);
        }
    }

    private sealed class DailyGuessHtmlResult(string html) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status200OK;
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            // The nonce in the CSP changes per response, so a shared cache must not replay the page.
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.Vary = "Accept-Language";
            await httpContext.Response.WriteAsync(html);
        }
    }

    private sealed class ProfileHtmlResult(string html, int statusCode) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = statusCode;
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            // Switching the profile off has to take effect immediately, so nothing may cache it.
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.Pragma = "no-cache";
            httpContext.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            httpContext.Response.Headers.Vary = "Accept-Language";
            await httpContext.Response.WriteAsync(html);
        }
    }

    private sealed class WatchlistShareHtmlResult(string html, int statusCode) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = statusCode;
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.Pragma = "no-cache";
            httpContext.Response.Headers.Vary = "Accept-Language";
            await httpContext.Response.WriteAsync(html);
        }
    }
}
