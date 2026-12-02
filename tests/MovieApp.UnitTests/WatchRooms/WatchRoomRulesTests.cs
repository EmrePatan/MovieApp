using MovieApp.Api.Observability;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.WatchRooms;

namespace MovieApp.UnitTests.WatchRooms;

public sealed class WatchRoomRulesTests
{
    [Theory]
    [InlineData("  Ada   Lovelace ", "Ada Lovelace")]
    [InlineData("A‮da\u0007", "Ada")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrst")]
    [InlineData("   ", null)]
    [InlineData("​‮", null)]
    [InlineData(null, null)]
    public void DisplayNamesAreCleaned(string? input, string? expected) =>
        Assert.Equal(expected, WatchRoomRules.SanitizeDisplayName(input));

    [Fact]
    public void DisplayNameNeverSplitsASurrogatePair()
    {
        var name = WatchRoomRules.SanitizeDisplayName(string.Concat(Enumerable.Repeat("🎬", 30)))!;

        Assert.Equal(string.Concat(Enumerable.Repeat("🎬", 20)), name);
    }

    [Fact]
    public void PlatformUnionKeepsTheHostFirstAndStopsAtTheDiscoverLimit()
    {
        var union = WatchRoomRules.UnionProviderIds(
        [
            [8, 119],
            [119, 337],
            Enumerable.Range(1000, 30).ToList(),
        ]);

        Assert.Equal(20, union.Count);
        Assert.Equal([8, 119, 337, 1000], union.Take(4));
    }

    [Fact]
    public void DeckIsOrderedByEveryonesTasteAndWatchlistKeepingPopularityOnTies()
    {
        var popularHorror = Item(1, "Horror");
        var drama = Item(2, "Drama");
        var otherDrama = Item(3, "Drama");
        var watchlisted = Item(4, "Horror");
        IReadOnlyDictionary<string, decimal>[] tastes =
        [
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["drama"] = 1m, ["Horror"] = -1m },
            new Dictionary<string, decimal> { ["Drama"] = 0.2m },
        ];

        var ranked = WatchRoomDeckBuilder.Rank(
            [popularHorror, drama, otherDrama, watchlisted], tastes, new HashSet<Guid> { watchlisted.Id });

        Assert.Equal([drama, otherDrama, watchlisted, popularHorror], ranked);
    }

    [Fact]
    public void WithoutTasteTheIncomingOrderStays()
    {
        var items = new[] { Item(1, "Horror"), Item(2, "Drama") };

        Assert.Equal(items, WatchRoomDeckBuilder.Rank(items, [], new HashSet<Guid>()));
    }

    [Theory]
    [InlineData("/watch/SECRET_token-1", "/watch/***")]
    [InlineData("/watch-api/SECRET_token-1/votes", "/watch-api/***/votes")]
    [InlineData("/api/public/watch-rooms/SECRET_token-1/join", "/api/public/watch-rooms/***/join")]
    [InlineData("/API/Public/Watch-Rooms/SECRET_token-1", "/API/Public/Watch-Rooms/***")]
    [InlineData("/api/watch-rooms/4f1c/start", "/api/watch-rooms/4f1c/start")]
    [InlineData("/watchlist/abc", "/watchlist/abc")]
    public void InviteTokensAreRemovedFromLoggedPaths(string path, string expected) =>
        Assert.Equal(expected, RequestPathRedaction.Redact(path));

    [Fact]
    public void EveryLogEventOfARequestHasItsPathRedacted()
    {
        var logEvent = new Serilog.Events.LogEvent(
            DateTimeOffset.UtcNow,
            Serilog.Events.LogEventLevel.Information,
            exception: null,
            new Serilog.Parsing.MessageTemplateParser().Parse("Executed DbCommand"),
            [new Serilog.Events.LogEventProperty(
                "RequestPath", new Serilog.Events.ScalarValue("/api/public/watch-rooms/SECRET/votes"))]);

        new RequestPathRedactionEnricher().Enrich(logEvent, new PropertyFactory());

        Assert.Equal(
            "\"/api/public/watch-rooms/***/votes\"", logEvent.Properties["RequestPath"].ToString());
    }

    private sealed class PropertyFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public Serilog.Events.LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) =>
            new(name, new Serilog.Events.ScalarValue(value));
    }

    private static SearchItem Item(int id, string genre) =>
        new(new Guid(id, 0, 0, new byte[8]), "movie", $"Film {id}", null, null, null, null, null, 7m, 500, 2020,
            Genres: [genre]);
}
