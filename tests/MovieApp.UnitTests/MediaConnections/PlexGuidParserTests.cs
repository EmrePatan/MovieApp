using MovieApp.Application.Services.MediaConnections;

namespace MovieApp.UnitTests.MediaConnections;

public sealed class PlexGuidParserTests
{
    [Theory]
    [InlineData("tmdb://603", PlexExternalIdKind.Tmdb, "603")]
    [InlineData("com.plexapp.agents.themoviedb://603?lang=en", PlexExternalIdKind.Tmdb, "603")]
    [InlineData("imdb://tt0133093", PlexExternalIdKind.Imdb, "tt0133093")]
    [InlineData("com.plexapp.agents.imdb://tt0133093?lang=en", PlexExternalIdKind.Imdb, "tt0133093")]
    public void TryParseOne_known_agents_succeed(string raw, PlexExternalIdKind kind, string value)
    {
        var ok = PlexGuidParser.TryParseOne(raw, out var id);

        Assert.True(ok);
        Assert.Equal(kind, id.Kind);
        Assert.Equal(value, id.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plex://movie/5d77683")]
    [InlineData("tvdb://12345")]
    public void TryParseOne_unknown_or_empty_fails(string? raw)
    {
        Assert.False(PlexGuidParser.TryParseOne(raw, out _));
    }

    [Fact]
    public void Parse_collects_multiple_ids()
    {
        var ids = PlexGuidParser.Parse(
        [
            "plex://movie/abc",
            "tmdb://603",
            "imdb://tt0133093",
        ]);

        Assert.Equal(2, ids.Count);
        Assert.Contains(ids, id => id.Kind == PlexExternalIdKind.Tmdb && id.Value == "603");
        Assert.Contains(ids, id => id.Kind == PlexExternalIdKind.Imdb && id.Value == "tt0133093");
    }
}
