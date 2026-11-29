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
}
