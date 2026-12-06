using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.WeeklyDigest;

namespace MovieApp.UnitTests.WeeklyDigest;

public sealed class WeeklyDigestTextTests
{
    private static readonly Guid TitleId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static TheoryData<string> Locales => new()
    {
        ContentLocaleResolver.EnglishUnitedStates,
        ContentLocaleResolver.TurkishTurkey,
        ContentLocaleResolver.SpanishSpain,
        ContentLocaleResolver.GermanGermany,
        ContentLocaleResolver.FrenchFrance,
        ContentLocaleResolver.ItalianItaly,
        ContentLocaleResolver.PortugueseBrazil,
    };

    private static WeeklyDigestPayload Full() => new(
        Watched: 6,
        LeavingCount: 3,
        Leaving: new WeeklyDigestLeaving("Dune", "Netflix", 3, "movie", TitleId),
        EpisodeCount: 5,
        EpisodeShowCount: 2,
        Show: null);

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLocaleFillsEveryPlaceholder(string locale)
    {
        var body = WeeklyDigestText.Body(Full(), locale);

        Assert.DoesNotContain("{", body);
        Assert.Contains("Dune", body);
        Assert.Contains("2", body); // "more" count
        Assert.Contains("5", body); // new episodes
        Assert.Contains("6", body); // watched
        Assert.False(string.IsNullOrWhiteSpace(WeeklyDigestText.Title(locale)));
        Assert.True(body.Length <= 250, $"{locale} body is {body.Length} chars");
    }

    [Theory]
    [MemberData(nameof(Locales))]
    public void SingleLeavingTitleNamesServiceAndDays(string locale)
    {
        var payload = new WeeklyDigestPayload(
            0, 1, new WeeklyDigestLeaving("Dune", "Netflix", 3, "movie", TitleId), 0, 0, null);

        var body = WeeklyDigestText.Body(payload, locale);

        Assert.Contains("Dune", body);
        Assert.Contains("Netflix", body);
        Assert.Contains("3", body);
        Assert.DoesNotContain("{", body);
    }

    [Fact]
    public void TurkishMatchesTheApprovedSentence()
    {
        var payload = new WeeklyDigestPayload(
            0, 1, new WeeklyDigestLeaving("Dune", "Netflix", 3, "movie", TitleId), 0, 0, null);

        Assert.Equal(
            "Listendeki Dune, 3 gün içinde Netflix platformundan kalkıyor.",
            WeeklyDigestText.Body(payload, ContentLocaleResolver.TurkishTurkey));
    }

    [Fact]
    public void OneDayUsesTheSingularForm()
    {
        var payload = new WeeklyDigestPayload(
            0, 1, new WeeklyDigestLeaving("Dune", "Netflix", 1, "movie", TitleId), 0, 0, null);

        Assert.Contains("1 day", WeeklyDigestText.Body(payload, ContentLocaleResolver.EnglishUnitedStates));
    }

    [Fact]
    public void WatchedCountAloneIsLeftOutWhenItIsOne()
    {
        var payload = new WeeklyDigestPayload(1, 0, null, 2, 1, new WeeklyDigestShow("The Bear", TitleId));

        var body = WeeklyDigestText.Body(payload, ContentLocaleResolver.EnglishUnitedStates);

        Assert.Equal("The Bear has 2 new episodes.", body);
    }

    [Fact]
    public void UnknownLocaleFallsBackToEnglish()
    {
        Assert.Equal("Your weekly recap", WeeklyDigestText.Title("xx-XX"));
    }

    [Fact]
    public void WatchedOnlyDigestHasNoContent()
    {
        Assert.False(new WeeklyDigestPayload(9, 0, null, 0, 0, null).HasContent);
        Assert.True(new WeeklyDigestPayload(0, 0, null, 1, 1, null).HasContent);
    }

    [Fact]
    public void PayloadSurvivesStorageAndFitsTheBodyColumn()
    {
        var payload = new WeeklyDigestPayload(
            12,
            4,
            new WeeklyDigestLeaving(WeeklyDigestPayload.TrimName(new string('x', 200)), "Disney+", 9, "tv", TitleId),
            30,
            1,
            new WeeklyDigestShow(WeeklyDigestPayload.TrimName(new string('y', 200)), TitleId));

        var json = payload.ToJson();
        var parsed = WeeklyDigestPayload.TryParse(json);

        Assert.True(json.Length <= 500, $"json is {json.Length} chars");
        Assert.Equal(payload, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    public void BrokenBodyParsesToNull(string? body)
    {
        Assert.Null(WeeklyDigestPayload.TryParse(body));
    }

    [Fact]
    public void TapTargetFollowsTheApprovedOrder()
    {
        var one = new WeeklyDigestLeaving("Dune", "Netflix", 3, "movie", TitleId);
        var show = new WeeklyDigestShow("The Bear", TitleId);

        Assert.Equal(("movie", (Guid?)TitleId), WeeklyDigestText.Target(new(0, 1, one, 4, 1, show)));
        Assert.Equal(("tv", (Guid?)TitleId), WeeklyDigestText.Target(new(0, 1, one with { Type = "tv" }, 0, 0, null)));
        Assert.Equal(("leaving-soon", (Guid?)null), WeeklyDigestText.Target(new(0, 2, one, 4, 1, show)));
        Assert.Equal(("tv", (Guid?)TitleId), WeeklyDigestText.Target(new(0, 0, null, 3, 1, show)));
        Assert.Equal(("upcoming", (Guid?)null), WeeklyDigestText.Target(new(0, 0, null, 3, 2, null)));
    }
}
