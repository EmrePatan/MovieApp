using System.Security;
using System.Text;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>A film or series listed in the sitemap. Title and year build the readable URL; they are the default-locale values.</summary>
public sealed record PublicWebSitemapItem(Guid Id, string Title, int? Year);

/// <summary>Titles that belong in the sitemap. Private pages (profiles, watch rooms, watchlists) have no field here, so they cannot be listed.</summary>
public sealed record PublicWebSitemapEntries(
    IReadOnlyList<PublicWebSitemapItem> Movies,
    IReadOnlyList<PublicWebSitemapItem> TvShows);

public static class PublicSitemap
{
    /// <summary>Builds sitemap.xml: home page, then film and series pages at their readable canonical URLs. Nothing else.</summary>
    public static string Build(string publicWebBaseUrl, PublicWebSitemapEntries entries)
    {
        var baseUrl = publicWebBaseUrl.Trim().TrimEnd('/');
        var builder = new StringBuilder();
        builder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
            .Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        AppendUrl(builder, $"{baseUrl}/");
        foreach (var item in entries.Movies.DistinctBy(item => item.Id))
        {
            AppendUrl(builder, $"{baseUrl}/movie/{CatalogPathSegment.Build(item.Title, item.Year, item.Id)}");
        }

        foreach (var item in entries.TvShows.DistinctBy(item => item.Id))
        {
            AppendUrl(builder, $"{baseUrl}/tv/{CatalogPathSegment.Build(item.Title, item.Year, item.Id)}");
        }

        builder.Append("</urlset>\n");
        return builder.ToString();
    }

    private static void AppendUrl(StringBuilder builder, string location) =>
        builder.Append("  <url><loc>").Append(SecurityElement.Escape(location)).Append("</loc></url>\n");
}
