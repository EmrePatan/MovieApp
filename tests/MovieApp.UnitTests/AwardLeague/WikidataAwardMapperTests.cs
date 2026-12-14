using System.Text.Json;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Infrastructure.AwardLeague.Wikidata;

namespace MovieApp.UnitTests.AwardLeague;

/// <summary>
/// Runs against the saved Wikidata answer for the 98th Academy Awards (Q85315079), fetched 2026-12-11.
/// Wikidata files nominations per person, so these tests pin the grouping and the warnings.
/// </summary>
public sealed class WikidataAwardMapperTests
{
    private static readonly DateTime Ceremony = new(2026, 3, 15, 23, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<WikidataAwardStatement> Fixture(string name) =>
        WikidataSparqlResultParser.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AwardLeague", "Fixtures", name)));

    private static AwardEventDefinition Draft() => WikidataAwardMapper.MapNominations(
        "oscars-2026",
        "98th Academy Awards",
        "Q85315079",
        Ceremony,
        Ceremony.AddHours(-2),
        Fixture("oscars-98-nominations.json"));

    [Fact]
    public void ParserReadsOneRowPerStatementWithMulLabels()
    {
        var nominations = Fixture("oscars-98-nominations.json");

        Assert.Equal(236, nominations.Count);
        Assert.Equal(24, nominations.Select(row => row.AwardId).Distinct().Count());
        Assert.DoesNotContain(nominations, row => row.Subject.Label.StartsWith('Q') && row.Subject.Label[1..].All(char.IsAsciiDigit));
        Assert.Equal(35, Fixture("oscars-98-wins.json").Count);
    }

    [Fact]
    public void MapsTwentyFourCategoriesWithAppKeysInTelecastOrder()
    {
        var draft = Draft();

        Assert.Equal(24, draft.Categories.Count);
        Assert.Equal("best-picture", draft.Categories[0].Key);
        Assert.Equal("best-director", draft.Categories[1].Key);
        Assert.Contains(draft.Categories, category => category.Key == "best-adapted-screenplay");
        Assert.Contains(draft.Categories, category => category.Key == "best-casting");
        Assert.Contains(draft.Categories, category => category.Key == "best-documentary-short");
        Assert.All(draft.Categories, category => Assert.Equal(1, category.Points));
        Assert.Equal(AwardCategoryKinds.Person, Category(draft, "best-supporting-actress").Kind);
        Assert.Equal(AwardCategoryKinds.Work, Category(draft, "best-casting").Kind);
    }

    [Fact]
    public void BestPictureGroupsProducersIntoTenFilms()
    {
        var picture = Category(Draft(), "best-picture");

        Assert.Equal(10, picture.Nominees.Count);
        var battle = Assert.Single(picture.Nominees, nominee => nominee.TmdbMovieId == 1054867);
        Assert.Equal("One Battle After Another", battle.DisplayName);
        Assert.Contains("Paul Thomas Anderson", battle.Credits!);
        Assert.Equal("tmdb-movie-1054867", AwardDefinitionJson.NomineeKey(battle));
        Assert.All(picture.Nominees, nominee => Assert.NotNull(nominee.TmdbMovieId));
    }

    [Fact]
    public void PersonCategoryDropsTheFilmOnlyStatementAndKeepsFivePeople()
    {
        var draft = Draft();
        var actor = Category(draft, "best-actor");

        Assert.Equal(5, actor.Nominees.Count);
        Assert.All(actor.Nominees, nominee => Assert.NotNull(nominee.TmdbPersonId));
        var dicaprio = Assert.Single(actor.Nominees, nominee => nominee.TmdbPersonId == 6193);
        Assert.Equal(1054867, dicaprio.ForWorkTmdbMovieId);
        Assert.Equal("One Battle After Another", dicaprio.Subtitle);
        Assert.Equal("tmdb-person-6193-movie-1054867", AwardDefinitionJson.NomineeKey(dicaprio));
        Assert.DoesNotContain(draft.Warnings, warning => warning.StartsWith("best-actor:", StringComparison.Ordinal));
    }

    [Fact]
    public void SongsAreGroupedBySongNotByTheFilmAgain()
    {
        var song = Category(Draft(), "best-original-song");

        Assert.Equal(5, song.Nominees.Count);
        var golden = Assert.Single(song.Nominees, nominee => nominee.DisplayName == "Golden");
        Assert.Null(golden.TmdbMovieId);
        Assert.DoesNotContain(song.Nominees, nominee => nominee.DisplayName == "Train Dreams" && nominee.TmdbMovieId is not null);
    }

    [Fact]
    public void EveryCategoryOffTheUsualFiveNomineesHasAWarning()
    {
        var draft = Draft();

        // Cinematography lacks "Sinners" on Wikidata; two categories carry a wrongly linked old film.
        Assert.Equal(4, Category(draft, "best-cinematography").Nominees.Count);
        // Best Picture may have ten and is not flagged for it.
        Assert.DoesNotContain(draft.Warnings, warning => warning.StartsWith("best-picture:", StringComparison.Ordinal));
        foreach (var category in draft.Categories.Where(category => category.Nominees.Count != 5 && category.Key != "best-picture"))
        {
            Assert.Contains(draft.Warnings, warning => warning.StartsWith(category.Key + ":", StringComparison.Ordinal));
        }

        Assert.All(draft.Categories, category =>
            Assert.Equal(category.Nominees.Count, category.Nominees.Select(AwardDefinitionJson.NomineeKey).Distinct().Count()));
    }

    [Fact]
    public void WronglyLinkedOldFilmIsFlagged()
    {
        // Wikidata links the 1996 "The Secret Agent" (Q2975672) instead of the 2025 film.
        Assert.Contains(Draft().Warnings, warning => warning.Contains("Q2975672", StringComparison.Ordinal) && warning.Contains("1996", StringComparison.Ordinal));
    }

    [Fact]
    public void WinnersMatchTwentyTwoCategoriesAndNameTheTwoMissing()
    {
        var draft = Draft();
        var winners = WikidataAwardMapper.MapWinners(draft, Fixture("oscars-98-wins.json"));

        Assert.Equal("tmdb-movie-1054867", Assert.Single(Winner(winners, "best-picture")));
        Assert.Equal("tmdb-person-135651-movie-1233413", Assert.Single(Winner(winners, "best-actor")));
        Assert.Equal("tmdb-person-1498158-movie-858024", Assert.Single(Winner(winners, "best-actress")));
        Assert.Equal("tmdb-movie-1124566", Assert.Single(Winner(winners, "best-international-feature")));
        Assert.Single(Winner(winners, "best-original-song"));
        Assert.DoesNotContain(winners.Categories, category => category.Key == "best-live-action-short");
        Assert.Contains(winners.Warnings, warning => warning.StartsWith("best-live-action-short:", StringComparison.Ordinal));
        // The cinematography winner was never recorded as a nominee, so it cannot be matched.
        Assert.Contains(winners.Warnings, warning => warning.StartsWith("best-cinematography: could not match", StringComparison.Ordinal));
        Assert.Equal(22, winners.Categories.Count);
    }

    [Fact]
    public void DraftSurvivesAJsonRoundTripWithTheSameKeys()
    {
        var draft = Draft();
        var json = JsonSerializer.Serialize(draft, AwardDefinitionJson.Options);
        var back = JsonSerializer.Deserialize<AwardEventDefinition>(json, AwardDefinitionJson.Options)!;

        Assert.Equal(
            draft.Categories.SelectMany(category => category.Nominees).Select(AwardDefinitionJson.NomineeKey),
            back.Categories.SelectMany(category => category.Nominees).Select(AwardDefinitionJson.NomineeKey));
        Assert.Contains("\"ceremonyAtUtc\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Academy Award for Best Writing, Adapted Screenplay", "best-adapted-screenplay")]
    [InlineData("Academy Award for Achievement in Casting", "best-casting")]
    [InlineData("Golden Globe Award for Best Actor – Motion Picture Drama", "best-actor-motion-picture-drama")]
    [InlineData("BAFTA Award for Best Film", "best-film")]
    [InlineData("Academy Award for Best Documentary (Short Subject)", "best-documentary-short")]
    public void CategoryKeysAreStableSlugs(string label, string key) =>
        Assert.Equal(key, WikidataAwardMapper.CategoryKey(label));

    [Theory]
    [InlineData("best-actor-motion-picture-drama", AwardCategoryKinds.Person)]
    [InlineData("best-director", AwardCategoryKinds.Person)]
    [InlineData("best-casting", AwardCategoryKinds.Work)]
    [InlineData("best-film", AwardCategoryKinds.Work)]
    public void PersonCategoriesAreRecognised(string key, string kind) =>
        Assert.Equal(kind, WikidataAwardMapper.CategoryKind(key));

    private static AwardCategoryDefinition Category(AwardEventDefinition draft, string key) =>
        Assert.Single(draft.Categories, category => category.Key == key);

    private static List<string> Winner(AwardWinnersDefinition winners, string key) =>
        Assert.Single(winners.Categories, category => category.Key == key).Nominees;
}
