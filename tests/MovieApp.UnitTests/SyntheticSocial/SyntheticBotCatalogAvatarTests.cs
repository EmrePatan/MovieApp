using MovieApp.Infrastructure.SyntheticSocial;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticBotCatalogAvatarTests
{
    private static readonly SyntheticAvatarPools SamplePools = new(
        MalePersonPaths: ["/m1.jpg", "/m2.jpg", "/m3.jpg"],
        FemalePersonPaths: ["/f1.jpg", "/f2.jpg", "/f3.jpg"],
        MoviePosterPaths: ["/mp1.jpg", "/mp2.jpg"],
        TvPosterPaths: ["/tp1.jpg", "/tp2.jpg"]);

    [Fact]
    public void InferGender_MatchesObviousNames()
    {
        Assert.Equal(SyntheticAvatarGender.Female, SyntheticBotAvatars.InferGender("Mara Frames"));
        Assert.Equal(SyntheticAvatarGender.Female, SyntheticBotAvatars.InferGender("Ayşe Korkmaz"));
        Assert.Equal(SyntheticAvatarGender.Male, SyntheticBotAvatars.InferGender("Barış Kılıç"));
        Assert.Equal(SyntheticAvatarGender.Male, SyntheticBotAvatars.InferGender("Furkan Öz"));
        Assert.Equal(SyntheticAvatarGender.Neutral, SyntheticBotAvatars.InferGender("Jordan Lee"));
    }

    [Fact]
    public void ResolveAvatarUrl_FemaleFaceUsesFemalePool()
    {
        // Force face kind: female names with StableIndex landing on face — try several slugs.
        var femaleFace = false;
        foreach (var slug in new[] { "maraframes", "aysekorkmaz", "selinreel", "lenakino", "sofiareel" })
        {
            var url = SyntheticBotCatalog.ResolveAvatarUrl(slug, "Mara Frames", SamplePools);
            if (url.Contains("/f1.jpg", StringComparison.Ordinal)
                || url.Contains("/f2.jpg", StringComparison.Ordinal)
                || url.Contains("/f3.jpg", StringComparison.Ordinal))
            {
                femaleFace = true;
                Assert.DoesNotContain("/m1.jpg", url, StringComparison.Ordinal);
                break;
            }
        }

        Assert.True(femaleFace, "expected at least one female-face slug to resolve from female pool");
    }

    [Fact]
    public void ResolveAvatarUrl_MaleFaceUsesMalePool()
    {
        var maleFace = false;
        foreach (var slug in new[] { "bariskilic", "furkanoz", "enessahin", "jakerewatch", "omarreel" })
        {
            var url = SyntheticBotCatalog.ResolveAvatarUrl(slug, "Barış Kılıç", SamplePools);
            if (url.Contains("/m1.jpg", StringComparison.Ordinal)
                || url.Contains("/m2.jpg", StringComparison.Ordinal)
                || url.Contains("/m3.jpg", StringComparison.Ordinal))
            {
                maleFace = true;
                Assert.DoesNotContain("/f1.jpg", url, StringComparison.Ordinal);
                break;
            }
        }

        Assert.True(maleFace, "expected at least one male-face slug to resolve from male pool");
    }

    [Fact]
    public void ResolveAvatarUrl_MixesNonFaceKindsAcrossSlugs()
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        string[] slugs =
        [
            "maraframes", "bariskilic", "furkanoz", "jordanlee", "silentdawn",
            "creadigol", "dolares", "nightowltr", "cinecafe42", "ghent1",
            "aysekorkmaz", "linuswatch", "harpercole", "korkukolik", "bialente",
        ];

        foreach (var slug in slugs)
        {
            var name = slug.Contains("mara", StringComparison.Ordinal) || slug.Contains("ayse", StringComparison.Ordinal)
                ? "Mara Frames"
                : slug.Contains("jordan", StringComparison.Ordinal)
                    ? "Jordan Lee"
                    : "Barış Kılıç";
            var url = SyntheticBotCatalog.ResolveAvatarUrl(slug, name, SamplePools);
            if (url.Contains("loremflickr", StringComparison.OrdinalIgnoreCase))
            {
                kinds.Add("scenic");
            }
            else if (url.Contains("/mp", StringComparison.Ordinal) || url.Contains("/tp", StringComparison.Ordinal))
            {
                kinds.Add("poster");
            }
            else if (url.Contains("/m", StringComparison.Ordinal) || url.Contains("/f", StringComparison.Ordinal)
                     || url.Contains("randomuser", StringComparison.OrdinalIgnoreCase))
            {
                kinds.Add("face");
            }
        }

        Assert.Contains("poster", kinds);
        Assert.Contains("scenic", kinds);
        Assert.True(kinds.Count >= 2, $"expected mixed kinds, got {string.Join(",", kinds)}");
    }

    [Fact]
    public void ResolveAvatarUrl_IsStablePerSlug()
    {
        var first = SyntheticBotCatalog.ResolveAvatarUrl("bariskilic", "Barış Kılıç", SamplePools);
        var second = SyntheticBotCatalog.ResolveAvatarUrl("bariskilic", "Barış Kılıç", SamplePools);
        Assert.Equal(first, second);
    }

    [Fact]
    public void ResolveAvatarUrl_FallsBackWhenPoolsEmpty()
    {
        var empty = new SyntheticAvatarPools([], [], [], []);
        var url = SyntheticBotCatalog.ResolveAvatarUrl("maraframes", "Mara Frames", empty);
        Assert.False(string.IsNullOrWhiteSpace(url));
    }

    [Fact]
    public void DesiredWatchedCount_ActiveBotsAreAboveLevelOneFloor()
    {
        var count = SyntheticBotCatalog.DesiredWatchedCount("maraframes", isLurker: false);
        Assert.True(count >= 30, $"expected active watches >= 30, got {count}");
    }

    [Fact]
    public void DesiredEpisodeWatchedCount_ActiveBotsGetEpisodes()
    {
        var count = SyntheticBotCatalog.DesiredEpisodeWatchedCount("maraframes", isLurker: false);
        Assert.True(count >= 20, $"expected active episode watches >= 20, got {count}");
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
