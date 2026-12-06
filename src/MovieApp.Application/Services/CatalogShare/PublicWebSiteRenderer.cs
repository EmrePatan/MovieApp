using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;

namespace MovieApp.Application.Services.CatalogShare;

public sealed class PublicWebSiteRenderer(
    IOptions<CatalogShareOptions> catalogShareOptions,
    IOptions<MobileAppConfigOptions> mobileAppConfigOptions)
{
    /// <summary>
    /// Visual tokens mirror MovieApp.Mobile <c>src/theme/colors.ts</c> / glass / layout poster rails.
    /// </summary>
    private const string SharedStyles =
        "<style>"
        + ":root{color-scheme:dark;--bg:#050508;--surface:#0C0C12;--surface-elevated:#14141C;--text:#F5F5F7;"
        + "--text-secondary:#A1A1B5;--muted:#6B6B80;--accent:#C4A35A;--accent-strong:#D4B36A;"
        + "--border:#2A2A3A;--glass:rgba(255,255,255,.07);--glass-border:rgba(255,255,255,.18);"
        + "--accent-tint:rgba(196,163,90,.14);--poster-w:120px}"
        + "*,*::before,*::after{box-sizing:border-box}"
        + "html{scroll-behavior:smooth}"
        + "@media(prefers-reduced-motion:reduce){html{scroll-behavior:auto}}"
        + "body{margin:0;min-height:100vh;font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;"
        + "background:radial-gradient(ellipse 80% 50% at 50% -10%,rgba(196,163,90,.1),transparent 55%),var(--bg);"
        + "color:var(--text);line-height:1.5;-webkit-font-smoothing:antialiased}"
        + "a{color:var(--accent);text-decoration:none}"
        + "a:hover{color:var(--accent-strong)}"
        + "img{max-width:100%;height:auto;display:block}"
        + ".skip{position:absolute;left:-9999px;top:0;background:var(--accent);color:#111;padding:.75rem 1rem;z-index:100}"
        + ".skip:focus{left:1rem;top:1rem}"
        + ":focus-visible{outline:2px solid var(--accent-strong);outline-offset:3px}"
        + ".site{max-width:1100px;margin:0 auto;padding:0 16px 48px}"
        + ".top{position:sticky;top:0;z-index:20;display:flex;align-items:center;justify-content:space-between;"
        + "gap:12px;flex-wrap:wrap;margin:0 -16px 28px;padding:12px 16px;"
        + "background:rgba(8,8,14,.82);border-bottom:1px solid var(--border);backdrop-filter:blur(16px);-webkit-backdrop-filter:blur(16px)}"
        + ".logo{display:inline-flex;align-items:center;line-height:0;flex-shrink:0}"
        + ".logo img{height:36px;width:auto}"
        + ".nav{display:flex;gap:16px;font-size:.95rem;font-weight:500}"
        + ".nav a{color:var(--text-secondary);min-height:44px;display:inline-flex;align-items:center}"
        + ".nav a:hover,.nav a[aria-current=page]{color:var(--text)}"
        + ".cta,.button-primary{display:inline-flex;align-items:center;justify-content:center;min-height:44px;"
        + "padding:10px 18px;border-radius:999px;background:var(--accent-strong);color:#1a1408;font-weight:700;"
        + "border:1px solid rgba(255,240,200,.55);white-space:nowrap}"
        + ".cta:hover,.button-primary:hover{color:#1a1408;filter:brightness(1.05)}"
        + ".button-secondary{display:inline-flex;align-items:center;justify-content:center;min-height:44px;"
        + "padding:10px 18px;border-radius:999px;background:var(--glass);color:var(--text);"
        + "border:1px solid var(--glass-border);font-weight:600}"
        + ".hero{margin-bottom:32px;padding:8px 0 4px}"
        + ".hero h1{font-size:clamp(1.75rem,4.5vw,2.5rem);margin:0 0 10px;line-height:1.15;letter-spacing:.01em;font-weight:700}"
        + ".hero p{color:var(--text-secondary);max-width:42ch;line-height:1.55;margin:0;font-size:1.05rem}"
        + ".hero-actions{display:flex;flex-wrap:wrap;gap:10px;margin-top:18px}"
        + ".section{margin-bottom:32px}"
        + ".section-head{display:flex;align-items:center;justify-content:space-between;gap:12px;margin:0 0 14px}"
        + ".section-head h2{font-size:1.125rem;margin:0;font-weight:600;letter-spacing:.15px}"
        + ".see-all{color:var(--accent);font-size:.75rem;font-weight:600;min-height:44px;display:inline-flex;align-items:center}"
        + ".see-all:hover{color:var(--accent-strong)}"
        + ".rail{display:flex;gap:8px;overflow-x:auto;padding:2px 0 10px;scroll-snap-type:x mandatory;"
        + "-webkit-overflow-scrolling:touch;scrollbar-width:none}"
        + ".rail::-webkit-scrollbar{display:none}"
        + ".card{flex:0 0 var(--poster-w);scroll-snap-align:start;color:inherit;border-radius:10px;overflow:hidden;"
        + "transition:transform .15s ease}"
        + ".card:hover{transform:translateY(-2px);color:inherit}"
        + ".card img{width:100%;aspect-ratio:2/3;object-fit:cover;background:var(--surface-elevated);border-radius:10px;"
        + "border:1px solid rgba(255,255,255,.08)}"
        + ".card-body{padding:8px 2px 0}"
        + ".card-title{font-size:.8125rem;font-weight:600;line-height:1.25;margin:0 0 2px;"
        + "display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}"
        + ".card-meta{font-size:.75rem;color:var(--muted);margin:0}"
        + ".grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(var(--poster-w),1fr));gap:16px 8px}"
        + ".grid>.card{flex:unset}"
        + ".value{padding:24px 20px;border-radius:16px;background:var(--glass);border:1px solid var(--glass-border)}"
        + ".value h2{margin:0 0 14px;font-size:1.25rem;font-weight:700}"
        + ".value ul{margin:0;padding-left:18px;color:var(--text-secondary);line-height:1.7}"
        + ".value-actions{display:flex;flex-wrap:wrap;gap:10px;margin-top:18px}"
        + ".detail-card{display:flex;gap:20px;flex-wrap:wrap;align-items:flex-start}"
        + ".detail-poster{width:min(180px,42vw);border-radius:12px;border:1px solid var(--border);background:var(--surface-elevated)}"
        + ".detail-meta{flex:1;min-width:240px}"
        + ".detail-meta h1{margin:0 0 8px;font-size:clamp(1.4rem,3vw,1.85rem);font-weight:700;line-height:1.2}"
        + ".muted{color:var(--text-secondary)}"
        + ".actions{margin-top:22px;display:flex;flex-wrap:wrap;gap:10px}"
        + ".footer{margin-top:40px;padding-top:20px;border-top:1px solid var(--border);font-size:.85rem;color:var(--muted)}"
        + ".footer-links{display:flex;flex-wrap:wrap;gap:8px 16px;margin-bottom:10px}"
        + ".footer-links a{color:var(--muted);min-height:44px;display:inline-flex;align-items:center}"
        + ".footer-links a:hover{color:var(--text)}"
        + "@media(max-width:540px){.top{gap:10px}.nav{order:3;width:100%;justify-content:flex-start}"
        + ".cta{margin-left:auto}.hero-actions .cta,.hero-actions .button-secondary,.value-actions .cta{flex:1 1 100%;text-align:center}}"
        + "</style>";

    public string RenderLanding(PublicWebLandingPageModel model, string? acceptLanguageHeader)
    {
        var shareOptions = catalogShareOptions.Value;
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var getAppUrl = BuildGetAppUrl();
        var stores = StoreLinks();

        var builder = new StringBuilder();
        AppendHead(
            builder,
            site.SiteTitle,
            site.SiteDescription,
            model.CanonicalPageUrl,
            null,
            language,
            smartBanner: stores.SmartBannerContent(appArgument: null));
        builder.Append("<body><a class=\"skip\" href=\"#main\">Skip to content</a><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main id=\"main\">");
        builder.Append("<section class=\"hero\"><h1>").Append(Encode(site.HeroHeadline)).Append("</h1><p>")
            .Append(Encode(site.SiteDescription)).Append("</p>")
            .Append("<div class=\"hero-actions\"><a class=\"cta\" href=\"").Append(Encode(getAppUrl)).Append("\">")
            .Append(Encode(site.GetTheApp)).Append("</a>")
            .Append("<a class=\"button-secondary\" href=\"/movies\">").Append(Encode(site.NavMovies))
            .Append("</a>").Append(stores.RenderButtons(PublicStoreLinks.CampaignHome, "button-secondary"))
            .Append("</div></section>");
        AppendRailSection(builder, site.TrendingMovies, "/movies", model.TrendingMovies, site, shareOptions);
        AppendRailSection(builder, site.TrendingTv, "/tv", model.TrendingTvShows, site, shareOptions);
        AppendValueSection(builder, site, getAppUrl, stores.RenderButtons(PublicStoreLinks.CampaignHome, "button-secondary"));
        builder.Append("</main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    public string RenderListing(PublicWebCatalogListingPageModel model, string? acceptLanguageHeader)
    {
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var getAppUrl = BuildGetAppUrl();
        var shareOptions = catalogShareOptions.Value;

        var builder = new StringBuilder();
        AppendHead(builder, model.PageTitle, model.PageDescription, model.CanonicalPageUrl, null, language);
        builder.Append("<body><a class=\"skip\" href=\"#main\">Skip to content</a><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main id=\"main\">");
        builder.Append("<section class=\"section\"><h1>").Append(Encode(model.PageTitle.Split('—')[0].Trim()))
            .Append("</h1><p class=\"muted\">").Append(Encode(model.PageDescription)).Append("</p>")
            .Append("<div class=\"actions\">")
            .Append(StoreLinks().RenderButtons(PublicStoreLinks.CampaignListing, "button-secondary"))
            .Append("</div></section>");
        builder.Append("<section class=\"section\"><div class=\"grid\">");
        foreach (var card in model.Items)
        {
            AppendGridCard(builder, card, site, shareOptions);
        }

        builder.Append("</div></section></main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    public string RenderContentPage(CatalogPublicSharePageModel model, string? acceptLanguageHeader)
    {
        var detail = CatalogShareWebCopy.Resolve(acceptLanguageHeader);
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var typeLabel = model.ContentKind == CatalogShareContentKind.Movie ? detail.MovieLabel : detail.TvLabel;
        var year = CatalogShareWebCopy.FormatYear(model.Year);
        var titleWithYear = string.IsNullOrEmpty(year) ? model.Title : $"{model.Title} ({year})";
        var genres = model.Genres.Count > 0 ? string.Join(" · ", model.Genres) : string.Empty;
        var posterUrl = ResolvePosterUrl(model.PosterPath);
        var ogType = model.ContentKind == CatalogShareContentKind.Movie ? "video.movie" : "video.tv_show";
        var rating = FormatRating(model.VoteAverage, site.RatingLabel);
        var getAppUrl = BuildGetAppUrl();

        var builder = new StringBuilder();
        var description = Truncate(model.Overview, 200);
        if (string.IsNullOrWhiteSpace(description))
        {
            // No overview: still give search engines a real sentence instead of an empty description.
            description = string.IsNullOrEmpty(genres)
                ? $"{titleWithYear} — {typeLabel}"
                : $"{titleWithYear} — {typeLabel} · {genres}";
        }

        var stores = StoreLinks();
        var storeCampaign = model.ContentKind == CatalogShareContentKind.Movie
            ? PublicStoreLinks.CampaignMovie
            : PublicStoreLinks.CampaignTv;
        var structuredData = "<script type=\"application/ld+json\">" + CatalogStructuredData.Build(model, posterUrl) + "</script>";
        AppendHead(
            builder,
            $"{titleWithYear} — Movie Cave",
            description,
            model.CanonicalPageUrl,
            posterUrl,
            language,
            ogType,
            extraHead: ProvidersStyles + structuredData,
            smartBanner: stores.SmartBannerContent(model.CanonicalPageUrl));
        builder.Append("<body><a class=\"skip\" href=\"#main\">Skip to content</a><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main id=\"main\"><article class=\"detail-card\"><img class=\"detail-poster\" src=\"")
            .Append(Encode(posterUrl)).Append("\" alt=\"").Append(Encode(model.Title))
            .Append("\" width=\"180\" height=\"270\" loading=\"lazy\" /><div class=\"detail-meta\"><h1>")
            .Append(Encode(model.Title));
        if (!string.IsNullOrEmpty(year))
        {
            builder.Append(" (").Append(year).Append(')');
        }

        builder.Append("</h1><p class=\"muted\">").Append(Encode(typeLabel));
        if (!string.IsNullOrEmpty(rating))
        {
            builder.Append(" · ").Append(Encode(rating));
        }

        builder.Append("</p>");
        if (!string.IsNullOrEmpty(genres))
        {
            builder.Append("<p class=\"muted\">").Append(Encode(genres)).Append("</p>");
        }

        if (!string.IsNullOrWhiteSpace(model.Overview))
        {
            builder.Append("<p>").Append(Encode(model.Overview)).Append("</p>");
        }

        builder.Append("<div class=\"actions\"><a class=\"button-primary\" href=\"")
            .Append(Encode(model.OpenInAppUrl)).Append("\">").Append(Encode(detail.OpenInApp)).Append("</a>")
            .Append("<a class=\"button-secondary\" href=\"").Append(Encode(getAppUrl)).Append("\">")
            .Append(Encode(site.GetTheApp)).Append("</a>")
            .Append(stores.RenderButtons(storeCampaign, "button-secondary"))
            .Append("</div>")
            .Append("</div></article>");
        AppendTurkeyWatchProviders(builder, model, acceptLanguageHeader);
        builder.Append("</main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    private const string ProvidersStyles =
        "<style>"
        + ".providers{list-style:none;margin:0;padding:0;display:grid;gap:8px}"
        + ".providers li{display:flex;justify-content:space-between;gap:12px;padding:10px 14px;border-radius:12px;"
        + "background:var(--glass);border:1px solid var(--glass-border)}"
        + "</style>";

    /// <summary>Turkey availability. No data means no section at all (no empty heading).</summary>
    private static void AppendTurkeyWatchProviders(
        StringBuilder builder,
        CatalogPublicSharePageModel model,
        string? acceptLanguageHeader)
    {
        if (model.TurkeyWatchProviders is not { Count: > 0 } providers)
        {
            return;
        }

        var copy = CatalogWatchProvidersWebCopy.Resolve(acceptLanguageHeader);
        builder.Append("<section class=\"section\" id=\"where-to-watch\"><div class=\"section-head\"><h2>")
            .Append(Encode(copy.Heading)).Append("</h2></div><ul class=\"providers\">");
        foreach (var provider in providers)
        {
            var labels = provider.AvailabilityTypes
                .Distinct()
                .OrderBy(type => type)
                .Select(type => CatalogWatchProvidersWebCopy.Label(copy, type));
            builder.Append("<li><strong>").Append(Encode(provider.Name)).Append("</strong><span class=\"muted\">")
                .Append(Encode(string.Join(" · ", labels))).Append("</span></li>");
        }

        builder.Append("</ul></section>");
    }

    public string RenderWatchlistSharePage(
        PublicWatchlistSharePageModel model,
        string? acceptLanguageHeader,
        string openAppUrl)
    {
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var shareOptions = catalogShareOptions.Value;
        var ogImage = CatalogShareWebUrls.BuildPublicAppIconImageUrl(shareOptions);
        var getAppUrl = BuildGetAppUrl();
        var stores = StoreLinks();

        var builder = new StringBuilder();
        AppendHead(
            builder,
            model.PageTitle,
            model.PageDescription,
            model.CanonicalPageUrl,
            ogImage,
            language,
            ogImageWidth: 1024,
            ogImageHeight: 1024,
            twitterCard: "summary",
            smartBanner: model.IsUnavailable ? null : stores.SmartBannerContent(model.CanonicalPageUrl));
        builder.Append("<body><a class=\"skip\" href=\"#main\">Skip to content</a><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main id=\"main\"><section class=\"section\"><h1>").Append(Encode(model.Heading)).Append("</h1>");
        if (!string.IsNullOrEmpty(model.ItemCountLabel))
        {
            builder.Append("<p class=\"muted\">").Append(Encode(model.ItemCountLabel)).Append("</p>");
        }

        if (!string.IsNullOrWhiteSpace(model.ListDescription))
        {
            builder.Append("<p>").Append(Encode(model.ListDescription)).Append("</p>");
        }

        builder.Append("</section>");
        if (model.IsUnavailable)
        {
            builder.Append("<p>").Append(Encode(model.PageDescription)).Append("</p>");
        }
        else
        {
            builder.Append("<section class=\"section\"><div class=\"grid\">");
            foreach (var card in model.Items)
            {
                AppendGridCard(builder, card, site, shareOptions);
            }

            builder.Append("</div></section>");
        }

        if (!string.IsNullOrWhiteSpace(openAppUrl))
        {
            builder.Append("<div class=\"actions\"><a class=\"button-primary\" href=\"")
                .Append(Encode(openAppUrl)).Append("\">").Append(Encode(site.OpenMovieCave)).Append("</a>")
                .Append(stores.RenderButtons(PublicStoreLinks.CampaignWatchlist, "button-secondary"))
                .Append("</div>");
        }

        builder.Append("</main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    private const string ProfileStyles =
        "<style>"
        + ".profile{display:flex;align-items:center;gap:18px;flex-wrap:wrap;margin-bottom:28px}"
        + ".profile-avatar{width:96px;height:96px;border-radius:50%;object-fit:cover;flex:none;"
        + "background:var(--surface-elevated);border:2px solid var(--accent)}"
        + ".profile-avatar-fallback{display:flex;align-items:center;justify-content:center;font-size:2.4rem;font-weight:700;color:var(--accent)}"
        + ".profile h1{margin:0;font-size:clamp(1.5rem,4vw,2.1rem);line-height:1.15;word-break:break-word}"
        + ".profile-handle{margin:2px 0 0;color:var(--text-secondary)}"
        + ".profile-counts{display:flex;gap:22px;margin:10px 0 0;padding:0;list-style:none}"
        + ".profile-counts strong{display:block;font-size:1.25rem}"
        + ".profile-counts span{font-size:.8rem;color:var(--muted)}"
        + ".dna{padding:18px 20px;border-radius:16px;background:var(--glass);border:1px solid var(--glass-border);margin-bottom:28px}"
        + ".dna h2{margin:0 0 12px;font-size:1.125rem}"
        + ".dna-genres{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 14px;padding:0;list-style:none}"
        + ".dna-genres li{padding:6px 12px;border-radius:999px;background:var(--accent-tint);color:var(--accent-strong);font-weight:600;font-size:.9rem}"
        + ".dna-mix{display:flex;height:8px;border-radius:999px;overflow:hidden;background:var(--surface-elevated)}"
        + ".dna-mix-movies{background:var(--accent-strong)}.dna-mix-series{background:var(--text-secondary)}"
        + ".dna-legend{display:flex;justify-content:space-between;margin:6px 0 0;font-size:.8rem;color:var(--muted)}"
        + "</style>";

    public string RenderPublicProfilePage(PublicProfilePageModel model, string? acceptLanguageHeader)
    {
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var copy = PublicProfileWebCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var shareOptions = catalogShareOptions.Value;
        var getAppUrl = BuildGetAppUrl();
        var stores = StoreLinks();

        var builder = new StringBuilder();
        AppendHead(
            builder,
            model.PageTitle,
            model.PageDescription,
            model.CanonicalPageUrl,
            model.OgImageUrl,
            language,
            ogType: "profile",
            ogImageWidth: 1200,
            ogImageHeight: 630,
            robots: "noindex, nofollow",
            extraHead: ProfileStyles,
            smartBanner: stores.SmartBannerContent(model.CanonicalPageUrl));
        builder.Append("<body><a class=\"skip\" href=\"#main\">Skip to content</a><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main id=\"main\"><section class=\"profile\">");
        if (!string.IsNullOrWhiteSpace(model.AvatarUrl)
            && model.AvatarUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            builder.Append("<img class=\"profile-avatar\" src=\"").Append(Encode(model.AvatarUrl))
                .Append("\" alt=\"\" width=\"96\" height=\"96\" referrerpolicy=\"no-referrer\" />");
        }
        else
        {
            builder.Append("<div class=\"profile-avatar profile-avatar-fallback\" aria-hidden=\"true\">")
                .Append(Encode(InitialOf(model.DisplayName))).Append("</div>");
        }

        builder.Append("<div><h1>").Append(Encode(model.DisplayName)).Append("</h1><p class=\"profile-handle\">@")
            .Append(Encode(model.Handle)).Append("</p><ul class=\"profile-counts\"><li><strong>")
            .Append(model.FollowersCount.ToString(CultureInfo.InvariantCulture)).Append("</strong><span>")
            .Append(Encode(copy.Followers)).Append("</span></li><li><strong>")
            .Append(model.FollowingCount.ToString(CultureInfo.InvariantCulture)).Append("</strong><span>")
            .Append(Encode(copy.Following)).Append("</span></li></ul></div></section>");

        if (model.Dna is { } dna)
        {
            builder.Append("<section class=\"dna\"><h2>").Append(Encode(copy.FilmDna)).Append("</h2><ul class=\"dna-genres\">");
            foreach (var genre in dna.TopGenres)
            {
                builder.Append("<li>").Append(Encode(genre.Name)).Append("</li>");
            }

            builder.Append("</ul>");
            if (dna.MovieSharePercent + dna.SeriesSharePercent > 0)
            {
                builder.Append("<div class=\"dna-mix\" role=\"img\" aria-label=\"")
                    .Append(Encode($"{copy.Movies} {FormatPercent(dna.MovieSharePercent)} / {copy.Series} {FormatPercent(dna.SeriesSharePercent)}"))
                    .Append("\"><div class=\"dna-mix-movies\" style=\"width:")
                    .Append(dna.MovieSharePercent.ToString("0.#", CultureInfo.InvariantCulture))
                    .Append("%\"></div><div class=\"dna-mix-series\" style=\"width:")
                    .Append(dna.SeriesSharePercent.ToString("0.#", CultureInfo.InvariantCulture))
                    .Append("%\"></div></div><p class=\"dna-legend\"><span>")
                    .Append(Encode($"{copy.Movies} {FormatPercent(dna.MovieSharePercent)}")).Append("</span><span>")
                    .Append(Encode($"{copy.Series} {FormatPercent(dna.SeriesSharePercent)}")).Append("</span></p>");
            }

            builder.Append("</section>");
        }

        foreach (var shelf in model.Shelves)
        {
            builder.Append("<section class=\"section\"><div class=\"section-head\"><h2>")
                .Append(Encode(PublicProfileWebCopy.ShelfTitle(shelf.Key, copy))).Append("</h2></div><div class=\"grid\">");
            foreach (var card in shelf.Items)
            {
                AppendGridCard(builder, card, site, shareOptions);
            }

            builder.Append("</div></section>");
        }

        builder.Append("<div class=\"actions\"><a class=\"button-primary\" href=\"")
            .Append(Encode(model.OpenInAppUrl)).Append("\">").Append(Encode(site.OpenMovieCave)).Append("</a>")
            .Append(stores.RenderButtons(PublicStoreLinks.CampaignProfile, "button-secondary"))
            .Append("</div></main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    private static string InitialOf(string displayName)
    {
        var trimmed = displayName.Trim();
        return trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
    }

    private static string FormatPercent(decimal value) =>
        $"{value.ToString("0.#", CultureInfo.InvariantCulture)}%";

    public string RenderNotFoundPage(string? acceptLanguageHeader)
    {
        var copy = CatalogShareWebCopy.Resolve(acceptLanguageHeader);
        var site = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var language = CatalogShareWebCopy.HtmlLang(CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader));
        var homeUrl = catalogShareOptions.Value.PublicWebBaseUrl.TrimEnd('/');
        var getAppUrl = BuildGetAppUrl();

        var builder = new StringBuilder();
        builder.Append("<!DOCTYPE html><html lang=\"").Append(language).Append("\"><head><meta charset=\"utf-8\" />")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />")
            .Append("<meta name=\"theme-color\" content=\"#050508\" />")
            .Append("<meta name=\"robots\" content=\"noindex\" />")
            .Append("<link rel=\"icon\" href=\"/assets/images/movie-cave-logo.png\" type=\"image/png\" />")
            .Append("<title>").Append(Encode(copy.ContentNotFoundTitle)).Append(" — Movie Cave</title>")
            .Append(SharedStyles).Append("</head>");
        builder.Append("<body><div class=\"site\">");
        AppendHeader(builder, site, getAppUrl);
        builder.Append("<main><h1>").Append(Encode(copy.ContentNotFoundTitle)).Append("</h1><p>")
            .Append(Encode(copy.ContentNotFoundBody)).Append("</p>")
            .Append("<p><a class=\"button-secondary\" href=\"").Append(Encode(homeUrl)).Append("\">Movie Cave</a></p></main>");
        AppendFooter(builder, site);
        builder.Append("</div></body></html>");
        return builder.ToString();
    }

    private string BuildGetAppUrl() => $"{catalogShareOptions.Value.PublicWebBaseUrl.TrimEnd('/')}/app";

    private PublicStoreLinks StoreLinks() => PublicStoreLinks.From(mobileAppConfigOptions.Value, catalogShareOptions.Value);

    private static void AppendHead(
        StringBuilder builder,
        string title,
        string description,
        string canonicalUrl,
        string? ogImage,
        string language,
        string ogType = "website",
        int? ogImageWidth = null,
        int? ogImageHeight = null,
        string twitterCard = "summary_large_image",
        string? robots = null,
        string? extraHead = null,
        string? smartBanner = null)
    {
        builder.Append("<!DOCTYPE html><html lang=\"").Append(language).Append("\"><head><meta charset=\"utf-8\" />")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />")
            .Append("<meta name=\"theme-color\" content=\"#050508\" />")
            .Append("<link rel=\"icon\" href=\"/assets/images/movie-cave-logo.png\" type=\"image/png\" />")
            .Append("<title>").Append(Encode(title)).Append("</title>")
            .Append("<meta name=\"description\" content=\"").Append(Encode(description)).Append("\" />")
            .Append("<link rel=\"canonical\" href=\"").Append(Encode(canonicalUrl)).Append("\" />")
            .Append("<meta property=\"og:title\" content=\"").Append(Encode(title)).Append("\" />")
            .Append("<meta property=\"og:description\" content=\"").Append(Encode(description)).Append("\" />")
            .Append("<meta property=\"og:url\" content=\"").Append(Encode(canonicalUrl)).Append("\" />")
            .Append("<meta property=\"og:type\" content=\"").Append(ogType).Append("\" />");
        if (!string.IsNullOrEmpty(ogImage))
        {
            builder.Append("<meta property=\"og:image\" content=\"").Append(Encode(ogImage)).Append("\" />");
            if (ogImageWidth is > 0 && ogImageHeight is > 0)
            {
                builder.Append("<meta property=\"og:image:width\" content=\"")
                    .Append(ogImageWidth.Value.ToString(CultureInfo.InvariantCulture))
                    .Append("\" />")
                    .Append("<meta property=\"og:image:height\" content=\"")
                    .Append(ogImageHeight.Value.ToString(CultureInfo.InvariantCulture))
                    .Append("\" />");
            }

            builder.Append("<meta name=\"twitter:card\" content=\"").Append(Encode(twitterCard)).Append("\" />")
                .Append("<meta name=\"twitter:title\" content=\"").Append(Encode(title)).Append("\" />")
                .Append("<meta name=\"twitter:description\" content=\"").Append(Encode(description)).Append("\" />")
                .Append("<meta name=\"twitter:image\" content=\"").Append(Encode(ogImage)).Append("\" />");
        }

        if (!string.IsNullOrEmpty(robots))
        {
            builder.Append("<meta name=\"robots\" content=\"").Append(Encode(robots)).Append("\" />");
        }

        // iOS Safari reads this tag and offers the installed app (or the App Store) at the top of the page.
        if (!string.IsNullOrEmpty(smartBanner))
        {
            builder.Append("<meta name=\"apple-itunes-app\" content=\"").Append(Encode(smartBanner)).Append("\" />");
        }

        builder.Append(SharedStyles).Append(extraHead).Append("</head>");
    }

    private static void AppendHeader(StringBuilder builder, PublicWebSiteCopy.SiteCopy site, string getAppUrl)
    {
        builder.Append("<header class=\"top\"><a class=\"logo\" href=\"/\"><img src=\"/assets/images/movie-cave-logo.png\" alt=\"Movie Cave\" width=\"148\" height=\"40\" loading=\"eager\" /></a><nav class=\"nav\" aria-label=\"Primary\"><a href=\"/movies\">")
            .Append(Encode(site.NavMovies)).Append("</a><a href=\"/tv\">").Append(Encode(site.NavTv))
            .Append("</a></nav><a class=\"cta\" href=\"").Append(Encode(getAppUrl)).Append("\">")
            .Append(Encode(site.OpenMovieCave)).Append("</a></header>");
    }

    private static void AppendRailSection(
        StringBuilder builder,
        string title,
        string seeAllHref,
        IReadOnlyList<PublicWebCatalogCard> cards,
        PublicWebSiteCopy.SiteCopy site,
        CatalogShareOptions shareOptions)
    {
        builder.Append("<section class=\"section\"><div class=\"section-head\"><h2>").Append(Encode(title))
            .Append("</h2><a class=\"see-all\" href=\"").Append(Encode(seeAllHref)).Append("\">")
            .Append(Encode(site.SeeAll)).Append("</a></div><div class=\"rail\">");
        foreach (var card in cards)
        {
            AppendRailCard(builder, card, site, shareOptions);
        }

        builder.Append("</div></section>");
    }

    private static void AppendRailCard(
        StringBuilder builder,
        PublicWebCatalogCard card,
        PublicWebSiteCopy.SiteCopy site,
        CatalogShareOptions shareOptions)
    {
        var poster = ResolvePosterUrlStatic(card.PosterPath, shareOptions);
        builder.Append("<a class=\"card\" href=\"").Append(Encode(card.CanonicalDetailUrl)).Append("\">")
            .Append("<img src=\"").Append(Encode(poster)).Append("\" alt=\"").Append(Encode(card.Title))
            .Append("\" width=\"120\" height=\"180\" loading=\"lazy\" /><div class=\"card-body\"><p class=\"card-title\">")
            .Append(Encode(card.Title))
            .Append("</p><p class=\"card-meta\">").Append(Encode(FormatCardMeta(card.Year, card.VoteAverage, site)))
            .Append("</p></div></a>");
    }

    private static void AppendGridCard(
        StringBuilder builder,
        PublicWebCatalogCard card,
        PublicWebSiteCopy.SiteCopy site,
        CatalogShareOptions shareOptions)
    {
        AppendRailCard(builder, card, site, shareOptions);
    }

    private static void AppendValueSection(
        StringBuilder builder,
        PublicWebSiteCopy.SiteCopy site,
        string getAppUrl,
        string storeButtons)
    {
        builder.Append("<section class=\"value\"><h2>").Append(Encode(site.ValueHeadline)).Append("</h2><ul><li>")
            .Append(Encode(site.ValueDiscover)).Append("</li><li>").Append(Encode(site.ValueRatings))
            .Append("</li><li>").Append(Encode(site.ValueLibrary)).Append("</li><li>")
            .Append(Encode(site.ValueEpisodes)).Append("</li></ul>")
            .Append("<div class=\"value-actions\"><a class=\"cta\" href=\"").Append(Encode(getAppUrl)).Append("\">")
            .Append(Encode(site.GetTheApp)).Append("</a>").Append(storeButtons).Append("</div></section>");
    }

    private static void AppendFooter(StringBuilder builder, PublicWebSiteCopy.SiteCopy site)
    {
        builder.Append("<footer class=\"footer\"><div class=\"footer-links\">")
            .Append("<a href=\"/privacy/\">").Append(Encode(site.Privacy)).Append("</a>")
            .Append("<a href=\"/terms/\">").Append(Encode(site.Terms)).Append("</a>")
            .Append("<a href=\"/app\">").Append(Encode(site.GetTheApp)).Append("</a>")
            .Append("</div><p>Movie Cave</p></footer>");
    }

    private string ResolvePosterUrl(string? posterPath) => ResolvePosterUrlStatic(posterPath, catalogShareOptions.Value);

    private static string ResolvePosterUrlStatic(string? posterPath, CatalogShareOptions? options = null)
    {
        options ??= new CatalogShareOptions { PublicWebBaseUrl = "https://moviecaveapp.com", ImageCdnBaseUrl = "https://image.tmdb.org/t/p/w500" };
        if (string.IsNullOrWhiteSpace(posterPath))
        {
            return $"{options.PublicWebBaseUrl.TrimEnd('/')}/assets/images/movie-cave-logo.png";
        }

        if (posterPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            posterPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return posterPath;
        }

        var baseUrl = options.ImageCdnBaseUrl.TrimEnd('/');
        var path = posterPath.StartsWith('/') ? posterPath : $"/{posterPath}";
        return $"{baseUrl}{path}";
    }

    private static string FormatCardMeta(int? year, decimal voteAverage, PublicWebSiteCopy.SiteCopy site)
    {
        var parts = new List<string>();
        if (year is not null)
        {
            parts.Add(year.Value.ToString(CultureInfo.InvariantCulture));
        }

        if (voteAverage > 0)
        {
            parts.Add($"{voteAverage.ToString("0.0", CultureInfo.InvariantCulture)} ★");
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : site.RatingLabel;
    }

    private static string FormatRating(decimal? voteAverage, string ratingLabel)
    {
        if (voteAverage is null or <= 0)
        {
            return string.Empty;
        }

        return $"{ratingLabel} {voteAverage.Value.ToString("0.0", CultureInfo.InvariantCulture)} ★";
    }

    /// <summary>
    /// Escape HTML special characters only. Keep Unicode letters intact for UTF-8 pages
    /// (WebUtility.HtmlEncode would turn Turkish/German copy into numeric entities).
    /// </summary>
    private static string Encode(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&#39;", StringComparison.Ordinal);
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd() + "…";
    }
}
