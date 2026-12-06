using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class PublicSitemapTests
{
    private static readonly Guid MovieId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TvId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static PublicWebSitemapItem Movie => new(MovieId, "Interstellar", 2014);

    private static PublicWebSitemapItem Tv => new(TvId, "Breaking Bad", 2008);

    [Fact]
    public void Build_ListsHomeMovieAndSeriesPagesAtReadableUrls()
    {
        var entries = new PublicWebSitemapEntries([Movie, Movie], [Tv]);

        var xml = PublicSitemap.Build("https://moviecaveapp.com/", entries);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", xml, StringComparison.Ordinal);
        Assert.Contains("<loc>https://moviecaveapp.com/</loc>", xml, StringComparison.Ordinal);
        Assert.Contains(
            $"<loc>https://moviecaveapp.com/movie/interstellar-2014-{CatalogPathSegment.EncodeId(MovieId)}</loc>",
            xml,
            StringComparison.Ordinal);
        Assert.Contains(
            $"<loc>https://moviecaveapp.com/tv/breaking-bad-2008-{CatalogPathSegment.EncodeId(TvId)}</loc>",
            xml,
            StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(xml, "/movie/"));
        Assert.DoesNotContain(MovieId.ToString("D"), xml, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_NeverListsPrivatePages()
    {
        var entries = new PublicWebSitemapEntries([Movie], [Tv]);

        var xml = PublicSitemap.Build("https://moviecaveapp.com", entries);

        Assert.DoesNotContain("/u/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/watch/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/watchlist/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/daily", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_WithoutTitles_StillListsHome()
    {
        var xml = PublicSitemap.Build("https://moviecaveapp.com", new PublicWebSitemapEntries([], []));

        Assert.Equal(1, CountOccurrences(xml, "<url>"));
        Assert.Contains("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">", xml, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
