using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.AwardLeague;

namespace MovieApp.UnitTests.AwardLeague;

public sealed class AwardLeagueRulesTests
{
    private static readonly DateTime Now = new(2027, 3, 14, 20, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(AwardEventStatus.Open, 1, AwardEventStatusWire.Open)]
    [InlineData(AwardEventStatus.Open, 0, AwardEventStatusWire.Locked)]
    [InlineData(AwardEventStatus.Open, -1, AwardEventStatusWire.Locked)]
    [InlineData(AwardEventStatus.Locked, 60, AwardEventStatusWire.Locked)]
    [InlineData(AwardEventStatus.Scored, 60, AwardEventStatusWire.Scored)]
    public void OpenEventReadsLockedFromTheLockInstantOn(AwardEventStatus status, int minutesToLock, string expected) =>
        Assert.Equal(expected, AwardLeagueService.EffectiveStatus(status, Now.AddMinutes(minutesToLock), Now));

    [Theory]
    [InlineData(" Oscars-2027 ", "oscars-2027")]
    [InlineData("oscars_2027", null)]
    [InlineData("../etc", null)]
    [InlineData("", null)]
    public void SlugsAreLowerCaseLettersDigitsAndDashes(string raw, string? expected) =>
        Assert.Equal(expected, AwardLeagueService.NormalizeSlug(raw));

    [Fact]
    public void NomineeKeyPrefersFileKeyThenPersonAndWorkThenFilmThenName()
    {
        Assert.Equal("custom", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { Key = " Custom ", TmdbMovieId = 1 }));
        Assert.Equal("tmdb-person-5-movie-9", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { TmdbPersonId = 5, ForWorkTmdbMovieId = 9 }));
        Assert.Equal("tmdb-person-5-tv-7", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { TmdbPersonId = 5, ForWorkTmdbTvId = 7 }));
        Assert.Equal("tmdb-movie-9", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { TmdbMovieId = 9 }));
        Assert.Equal("tmdb-tv-7", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { TmdbTvId = 7 }));
        Assert.Equal("name-timothee-chalamet", AwardDefinitionJson.NomineeKey(new AwardNomineeDefinition { DisplayName = "Timothée Chalamet" }));
    }

    [Fact]
    public void ValidDefinitionPassesAndNormalizesKeys()
    {
        var definition = Definition();
        definition.Categories[0].Key = " Best-Picture ";

        Assert.Equal("oscars-2027", AwardEventAdminService.Validate(definition));
        Assert.Equal("best-picture", definition.Categories[0].Key);
    }

    [Fact]
    public void LockAfterCeremonyIsRejected()
    {
        var definition = Definition();
        definition.PredictionsLockAtUtc = definition.CeremonyAtUtc.AddMinutes(1);
        Assert.Throws<ValidationException>(() => AwardEventAdminService.Validate(definition));
    }

    [Fact]
    public void DuplicateCategoryOrNomineeKeysAreRejected()
    {
        var twoCategories = Definition();
        twoCategories.Categories.Add(new AwardCategoryDefinition { Key = "best-picture", Name = "Again" });
        Assert.Throws<ValidationException>(() => AwardEventAdminService.Validate(twoCategories));

        var twoNominees = Definition();
        twoNominees.Categories[0].Nominees.Add(new AwardNomineeDefinition { DisplayName = "Dup", TmdbMovieId = 1 });
        Assert.Throws<ValidationException>(() => AwardEventAdminService.Validate(twoNominees));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void PointsOutsideOneToHundredAreRejected(int points)
    {
        var definition = Definition();
        definition.Categories[0].Points = points;
        Assert.Throws<ValidationException>(() => AwardEventAdminService.Validate(definition));
    }

    [Fact]
    public void NomineeWithoutNameIsRejected()
    {
        var definition = Definition();
        definition.Categories[0].Nominees[0].DisplayName = " ";
        Assert.Throws<ValidationException>(() => AwardEventAdminService.Validate(definition));
    }

    private static AwardEventDefinition Definition() => new()
    {
        Slug = "oscars-2027",
        Name = "99th Academy Awards",
        CeremonyAtUtc = Now,
        PredictionsLockAtUtc = Now.AddHours(-1),
        Categories =
        [
            new AwardCategoryDefinition
            {
                Key = "best-picture",
                Name = "Best Picture",
                Nominees =
                [
                    new AwardNomineeDefinition { DisplayName = "Film A", TmdbMovieId = 1 },
                    new AwardNomineeDefinition { DisplayName = "Film B", TmdbMovieId = 2 },
                ],
            },
        ],
    };
}
