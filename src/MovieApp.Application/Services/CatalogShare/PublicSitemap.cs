using System.Security;
using System.Text;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>Ids that belong in the sitemap. Private pages (profiles, watch rooms, watchlists) have no field here, so they cannot be listed.</summary>
public sealed record PublicWebSitemapEntries(IReadOnlyList<Guid> MovieIds, IReadOnlyList<Guid> TvShowIds);

public static class PublicSitemap
{
    /// <summary>Builds sitemap.xml: home page, then film and series pages. Nothing else.</summary>
    public static string Build(string publicWebBaseUrl, PublicWebSitemapEntries entries)
    {
        var baseUrl = publicWebBaseUrl.Trim().TrimEnd('/');
        var builder = new StringBuilder();
        builder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
            .Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        AppendUrl(builder, $"{baseUrl}/");
        foreach (var id in entries.MovieIds.Distinct())
        {
            AppendUrl(builder, $"{baseUrl}/movie/{id:D}");
        }

        foreach (var id in entries.TvShowIds.Distinct())
        {
            AppendUrl(builder, $"{baseUrl}/tv/{id:D}");
        }

        builder.Append("</urlset>\n");
        return builder.ToString();
    }

    private static void AppendUrl(StringBuilder builder, string location) =>
        builder.Append("  <url><loc>").Append(SecurityElement.Escape(location)).Append("</loc></url>\n");
}
