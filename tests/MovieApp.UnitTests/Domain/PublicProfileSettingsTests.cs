using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Domain.Entities;

namespace MovieApp.UnitTests.Domain;

public sealed class PublicProfileSettingsTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NewSettingsKeepThePublicProfileOffWithNoHandleAndNoShelves()
    {
        var settings = UserPrivacySettings.CreateDefault(Guid.NewGuid(), Now);

        Assert.False(settings.PublicProfileEnabled);
        Assert.Null(settings.PublicHandle);
        Assert.Equal(0, settings.PublicShelfMask);
    }

    [Theory]
    [InlineData("Ayse_D", "ayse_d")]
    [InlineData("  movie_fan  ", "movie_fan")]
    [InlineData("abc", "abc")]
    public void HandleIsTrimmedAndLowerCased(string raw, string expected)
    {
        Assert.True(PublicProfileHandle.TryNormalize(raw, out var handle));
        Assert.Equal(expected, handle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("_leading")]
    [InlineData("has space")]
    [InlineData("dot.ted")]
    [InlineData("slash/er")]
    [InlineData("someone@example.com")]
    [InlineData("çok_güzel")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void InvalidHandlesAreRejected(string? raw)
    {
        Assert.False(PublicProfileHandle.TryNormalize(raw, out _));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("support")]
    [InlineData("mod_erator")]
    [InlineData("moviecave")]
    [InlineData("movie_cave")]
    [InlineData("official_moviecave_tr")]
    [InlineData("movieapp")]
    [InlineData("www")]
    public void ReservedHandlesAreRecognisedAfterNormalizing(string raw)
    {
        Assert.True(PublicProfileHandle.TryNormalize(raw, out var handle));
        Assert.True(PublicProfileHandle.IsReserved(handle));
    }

    [Theory]
    [InlineData("ayse_d")]
    [InlineData("movie_fan")]
    [InlineData("cave_dweller")]
    [InlineData("admin_ayse")]
    public void OrdinaryHandlesAreNotReserved(string raw)
    {
        Assert.True(PublicProfileHandle.TryNormalize(raw, out var handle));
        Assert.False(PublicProfileHandle.IsReserved(handle));
    }

    [Fact]
    public void EnablingStoresHandleAndOnlyKnownShelves()
    {
        var settings = UserPrivacySettings.CreateDefault(Guid.NewGuid(), Now);

        settings.EnablePublicProfile("fan", PublicProfileShelves.Liked | PublicProfileShelves.Watchlist, Now);

        Assert.True(settings.PublicProfileEnabled);
        Assert.Equal("fan", settings.PublicHandle);
        Assert.Equal((int)(PublicProfileShelves.Liked | PublicProfileShelves.Watchlist), settings.PublicShelfMask);
    }

    [Fact]
    public void DisablingKeepsTheHandleButTurnsThePageOff()
    {
        var settings = UserPrivacySettings.CreateDefault(Guid.NewGuid(), Now);
        settings.EnablePublicProfile("fan", PublicProfileShelves.Liked, Now);

        settings.DisablePublicProfile(Now);

        Assert.False(settings.PublicProfileEnabled);
        Assert.Equal("fan", settings.PublicHandle);
    }

    [Fact]
    public void MakingTheAccountPrivateTurnsThePublicProfileOffForGood()
    {
        var settings = UserPrivacySettings.CreateDefault(Guid.NewGuid(), Now);
        settings.EnablePublicProfile("fan", PublicProfileShelves.Liked, Now);

        settings.Update(true, true, true, true, true, Now);
        Assert.False(settings.PublicProfileEnabled);

        settings.Update(false, true, true, true, true, Now);
        Assert.False(settings.PublicProfileEnabled);
    }

    [Fact]
    public void PrivateAccountCannotEnablePublicProfile()
    {
        var settings = UserPrivacySettings.CreateDefault(Guid.NewGuid(), Now);
        settings.Update(true, true, true, true, true, Now);

        Assert.Throws<InvalidOperationException>(
            () => settings.EnablePublicProfile("fan", PublicProfileShelves.None, Now));
    }

    [Fact]
    public void ShelfNamesRoundTripAndRejectUnknownNames()
    {
        var mask = PublicProfileShelfNames.Parse(["Liked", "watched"]);

        Assert.Equal(PublicProfileShelves.Liked | PublicProfileShelves.Watched, mask);
        Assert.Equal(["liked", "watched"], PublicProfileShelfNames.ToNames((int)mask));
        Assert.Equal(PublicProfileShelves.None, PublicProfileShelfNames.Parse(null));
        Assert.Throws<ValidationException>(() => PublicProfileShelfNames.Parse(["secret"]));
    }
}
