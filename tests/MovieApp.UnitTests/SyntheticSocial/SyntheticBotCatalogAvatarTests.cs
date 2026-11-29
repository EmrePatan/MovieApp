using MovieApp.Infrastructure.SyntheticSocial;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticBotCatalogAvatarTests
{
    [Fact]
    public void ResolveAvatarUrl_UsesTmdbWhenProfilesExist()
    {
        var url = SyntheticBotCatalog.ResolveAvatarUrl("maraframes", ["/abc.jpg", "/def.jpg"]);
        Assert.StartsWith("https://image.tmdb.org/t/p/w185/", url, StringComparison.Ordinal);
        Assert.DoesNotContain("dicebear", url, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveAvatarUrl_FallsBackToDicebearWhenEmpty()
    {
        var url = SyntheticBotCatalog.ResolveAvatarUrl("maraframes", []);
        Assert.Contains("dicebear", url, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveAvatarUrl_IsStablePerSlug()
    {
        string[] paths = ["/a.jpg", "/b.jpg", "/c.jpg", "/d.jpg", "/e.jpg"];
        var first = SyntheticBotCatalog.ResolveAvatarUrl("bariskilic", paths);
        var second = SyntheticBotCatalog.ResolveAvatarUrl("bariskilic", paths);
        Assert.Equal(first, second);
    }

    [Fact]
    public void DesiredWatchedCount_ActiveBotsAreAboveLevelOneFloor()
    {
        var count = SyntheticBotCatalog.DesiredWatchedCount("maraframes", isLurker: false);
        Assert.True(count >= 30, $"expected active watches >= 30, got {count}");
    }

    [Fact]
    public void DesiredWatchedCount_MostLurkersStayEmpty()
    {
        var emptyish = 0;
        for (var i = 0; i < 20; i++)
        {
            if (SyntheticBotCatalog.DesiredWatchedCount($"lurker{i}", isLurker: true) == 0)
            {
                emptyish++;
            }
        }

        Assert.True(emptyish >= 12, $"expected most lurkers empty, emptyish={emptyish}");
    }
}
