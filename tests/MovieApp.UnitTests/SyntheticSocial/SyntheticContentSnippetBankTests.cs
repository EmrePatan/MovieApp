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
    public void PickReviewTemplate_ContainsTitlePlaceholder()
    {
        var template = SyntheticContentSnippetBank.PickReviewTemplate("en-US", new Random(7));
        Assert.Contains("{title}", template, StringComparison.OrdinalIgnoreCase);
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
