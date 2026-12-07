using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Search;

namespace MovieApp.Application.Services.CatalogShare;

public sealed class PublicWebLandingService(
    IDiscoveryService discoveryService,
    IOptions<CatalogShareOptions> catalogShareOptions) : IPublicWebLandingService
{
    private const int HomeRailSize = 10;
    private const int ListingPageSize = 24;
    private const int SitemapTitlesPerType = 50;

    public async Task<PublicWebLandingPageModel> GetHomeAsync(
        string? acceptLanguageHeader,
        CancellationToken cancellationToken = default)
    {
        var locale = acceptLanguageHeader ?? string.Empty;
        var movies = await LoadTrendingAsync(SearchContentType.Movie, HomeRailSize, locale, cancellationToken);
        var tv = await LoadTrendingAsync(SearchContentType.Tv, HomeRailSize, locale, cancellationToken);
        var options = catalogShareOptions.Value;
        var canonical = options.PublicWebBaseUrl.TrimEnd('/');

        // Landing CTA sends users to the store redirect page, not a random deep link.
        var getAppUrl = $"{canonical}/app";

        return new PublicWebLandingPageModel($"{canonical}/", getAppUrl, movies, tv);
    }

    public async Task<PublicWebCatalogListingPageModel> GetMoviesListingAsync(
        string? acceptLanguageHeader,
        CancellationToken cancellationToken = default)
    {
        var copy = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var locale = acceptLanguageHeader ?? string.Empty;
        var items = await LoadTrendingAsync(SearchContentType.Movie, ListingPageSize, locale, cancellationToken);
        var canonical = catalogShareOptions.Value.PublicWebBaseUrl.TrimEnd('/');

        return new PublicWebCatalogListingPageModel(
            $"{canonical}/movies",
            copy.MoviesPageTitle,
            copy.MoviesPageDescription,
            "movie",
            items);
    }

    public async Task<PublicWebCatalogListingPageModel> GetTvListingAsync(
        string? acceptLanguageHeader,
        CancellationToken cancellationToken = default)
    {
        var copy = PublicWebSiteCopy.Resolve(acceptLanguageHeader);
        var locale = acceptLanguageHeader ?? string.Empty;
        var items = await LoadTrendingAsync(SearchContentType.Tv, ListingPageSize, locale, cancellationToken);
        var canonical = catalogShareOptions.Value.PublicWebBaseUrl.TrimEnd('/');

        return new PublicWebCatalogListingPageModel(
            $"{canonical}/tv",
            copy.TvPageTitle,
            copy.TvPageDescription,
            "tv",
            items);
    }

    public async Task<PublicWebSitemapEntries> GetSitemapEntriesAsync(CancellationToken cancellationToken = default)
    {
        var movies = await LoadTrendingAsync(SearchContentType.Movie, SitemapTitlesPerType, string.Empty, cancellationToken);
        var tv = await LoadTrendingAsync(SearchContentType.Tv, SitemapTitlesPerType, string.Empty, cancellationToken);
        return new PublicWebSitemapEntries(
            movies.Select(card => new PublicWebSitemapItem(card.Id, card.Title, card.Year)).ToList(),
            tv.Select(card => new PublicWebSitemapItem(card.Id, card.Title, card.Year)).ToList());
    }

    private async Task<IReadOnlyList<PublicWebCatalogCard>> LoadTrendingAsync(
        SearchContentType type,
        int pageSize,
        string contentLocale,
        CancellationToken cancellationToken)
    {
        var criteria = new DiscoveryCriteria(type, Page: 1, PageSize: pageSize);
        var page = await discoveryService.GetTrendingAsync(criteria, contentLocale, cancellationToken);
        var options = catalogShareOptions.Value;
        var segment = type == SearchContentType.Movie ? "movie" : "tv";

        return page.Items
            .Select(item =>
            {
                var year = item.Year ?? item.ReleaseDate?.Year;
                return new PublicWebCatalogCard(
                    item.Id,
                    item.Title,
                    year,
                    item.VoteAverage,
                    item.PosterUrl,
                    CatalogShareWebUrls.BuildCanonicalUrl(options, segment, item.Id, item.Title, year));
            })
            .ToList();
    }
}
