using MovieApp.Application.Services.Localization;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SupportedContentLocalesArabicSwedishTests
{
    [Theory]
    [InlineData("ar", "ar-SA")]
    [InlineData("ar-SA", "ar-SA")]
    [InlineData("sv", "sv-SE")]
    [InlineData("sv-SE", "sv-SE")]
    public void Normalize_MapsArabicAndSwedish(string input, string expected)
    {
        Assert.Equal(expected, SupportedContentLocales.Normalize(input));
        Assert.True(SupportedContentLocales.IsSupported(expected));
    }
}
