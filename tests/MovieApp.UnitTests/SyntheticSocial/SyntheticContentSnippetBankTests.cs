using MovieApp.Infrastructure.SyntheticSocial;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticContentSnippetBankTests
{
    [Fact]
    public void PickComment_ReturnsLocaleSpecificNonEmptyText()
    {
        var random = new Random(42);
        var tr = SyntheticContentSnippetBank.PickComment("tr-TR", random);
        var ar = SyntheticContentSnippetBank.PickComment("ar-SA", random);
        Assert.False(string.IsNullOrWhiteSpace(tr));
        Assert.False(string.IsNullOrWhiteSpace(ar));
    }

    [Fact]
    public void PickReviewTemplate_DoesNotLeadWithTitlePlaceholder()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var template = SyntheticContentSnippetBank.PickReviewTemplate("tr-TR", "casual", new Random(seed));
            Assert.False(
                template.StartsWith("{title}", StringComparison.OrdinalIgnoreCase),
                $"template led with title placeholder: {template}");
            Assert.False(
                template.StartsWith("{title} için", StringComparison.OrdinalIgnoreCase),
                $"template led with title için: {template}");
        }
    }

    [Fact]
    public void PickReviewTemplate_HypeOftenPlayful()
    {
        var playful = 0;
        for (var seed = 0; seed < 80; seed++)
        {
            var template = SyntheticContentSnippetBank.PickReviewTemplate("tr-TR", "hype", new Random(seed));
            if (LooksPlayful(template))
            {
                playful++;
            }
        }

        Assert.True(playful >= 35, $"expected many playful hype reviews, got {playful}/80");
    }

    private static bool LooksPlayful(string template) =>
        template.Contains("😭", StringComparison.Ordinal)
        || template.Contains("🍿", StringComparison.Ordinal)
        || template.Contains("😂", StringComparison.Ordinal)
        || template.Contains("😅", StringComparison.Ordinal)
        || template.Contains("💀", StringComparison.Ordinal)
        || template.Contains("🤡", StringComparison.Ordinal)
        || template.Contains("??", StringComparison.Ordinal)
        || template.Contains("wow", StringComparison.OrdinalIgnoreCase)
        || template.Contains("idare", StringComparison.OrdinalIgnoreCase)
        || template.Contains("ya bu ne", StringComparison.OrdinalIgnoreCase)
        || template.Contains("mısır", StringComparison.OrdinalIgnoreCase)
        || template.Contains("watchlist", StringComparison.OrdinalIgnoreCase)
        || template.Contains("yumuşadım", StringComparison.OrdinalIgnoreCase)
        || template.Contains("hızlandırdım", StringComparison.OrdinalIgnoreCase)
        || template.Contains("CGI", StringComparison.Ordinal)
        || template.Contains("korkudan", StringComparison.OrdinalIgnoreCase)
        || template.Contains("telefonu", StringComparison.OrdinalIgnoreCase)
        || template.Contains("bu ne şimdi", StringComparison.OrdinalIgnoreCase)
        || template.Contains("komedi mi", StringComparison.OrdinalIgnoreCase)
        || template.Contains("kötü çeviri", StringComparison.OrdinalIgnoreCase)
        || template.Contains("kötü puan", StringComparison.OrdinalIgnoreCase)
        || template.Contains("sessiz film", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void StripLeadingTitle_RemovesTitlePrefix()
    {
        var cleaned = SyntheticContentGenerator.StripLeadingTitle(
            "The Invisible Man için: görsel olarak doyuruyor ama hikaye ortalama.",
            "The Invisible Man");
        Assert.Equal("görsel olarak doyuruyor ama hikaye ortalama.", cleaned);
        Assert.DoesNotContain("The Invisible Man", cleaned, StringComparison.Ordinal);
    }

    [Fact]
    public void PickBio_IsStablePerSlug()
    {
        var first = SyntheticContentSnippetBank.PickBio("tr-TR", "enessahin");
        var second = SyntheticContentSnippetBank.PickBio("tr-TR", "enessahin");
        Assert.Equal(first, second);
    }

    [Fact]
    public void PickBio_SpreadsAcrossActiveTurkishSlugs()
    {
        var slugs = new[]
        {
            "enessahin", "merth", "denizgece", "aylinotes2", "safalfidan27",
            "caneyup", "varyata", "seda_ozgur", "ali3rsan", "yusuftapci",
            "ahmet35", "chaplinkubrick", "kemalguler", "berkenk", "ufukbasuslu",
            "serkancelik", "ismailg", "mehmetvarol", "turgaybugda", "dolares",
            "creadigol", "greyfurthasan", "korkukolik", "sinematalebesi", "jackryantr",
        };

        var bios = slugs
            .Select(slug => SyntheticContentSnippetBank.PickBio("tr-TR", slug))
            .Where(bio => !string.IsNullOrWhiteSpace(bio))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(bios.Count >= 12, $"expected diverse bios, got {bios.Count}: {string.Join(" | ", bios)}");
        Assert.DoesNotContain(bios, bio => bio!.Contains("IMAX >", StringComparison.Ordinal));
    }
}
