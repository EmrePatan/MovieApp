using MovieApp.Api.Observability;

namespace MovieApp.UnitTests.Observability;

public sealed class RequestPathRedactionTests
{
    [Theory]
    [InlineData("/watchlist/secret", "/watchlist/***")]
    [InlineData("/WatchList/secret/", "/WatchList/***/")]
    [InlineData("//watchlist//secret/extra", "//watchlist//***/extra")]
    [InlineData("/api/public/watchlists/secret", "/api/public/watchlists/***")]
    [InlineData("/api//public/watchlists//secret?x=1", "/api//public/watchlists//***?x=1")]
    [InlineData("/api/webhooks/plex/secret", "/api/webhooks/plex/***")]
    [InlineData("/watch/secret", "/watch/***")]
    [InlineData("/watch-api/secret/votes", "/watch-api/***/votes")]
    [InlineData("/api/public/watch-rooms/secret/join", "/api/public/watch-rooms/***/join")]
    public void Redact_MasksTheSecretSegment(string path, string expected) =>
        Assert.Equal(expected, RequestPathRedaction.Redact(path));

    [Theory]
    [InlineData("/api/watchlists/0f8fad5b-d9cb-469f-a165-70867728950e/items")]
    [InlineData("/api/social/profiles/0f8fad5b-d9cb-469f-a165-70867728950e/watchlists")]
    [InlineData("/api/connections/plex")]
    [InlineData("/watchlist/")]
    [InlineData("/health/live")]
    public void Redact_LeavesOtherPathsAlone(string path) =>
        Assert.Equal(path, RequestPathRedaction.Redact(path));
}
