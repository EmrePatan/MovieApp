using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class ImportFileParserTests
{
    private static readonly DateOnly Today = new(2026, 11, 28);

    private const string ImdbRatingsHeader =
        "Const,Your Rating,Date Rated,Title,Original Title,URL,Title Type,IMDb Rating,Runtime (mins),Year,Genres,Num Votes,Release Date,Directors";

    private static ImportParseResult Parse(string content, string name = "ratings.csv", bool dayFirst = false) =>
        ImportFileParser.Parse([new ImportFile(name, content)], dayFirst, Today);

    [Fact]
    public void ImdbRatingDateBecomesWatchDateForMoviesAndEpisodes()
    {
        var result = Parse(string.Join(
            "\r\n",
            ImdbRatingsHeader,
            "tt0133093,9,2020-03-14,The Matrix,The Matrix,u,Movie,8.7,136,1999,\"Action, Sci-Fi\",1,1999-03-31,x",
            "tt0959621,8,2021-01-02,\"Breaking Bad: Pilot\",Pilot,u,TV Episode,9,58,2008,Drama,1,2008-01-20,x"));

        Assert.Equal([ImportSource.ImdbRatings], result.Sources);
        var movie = result.Items[0];
        Assert.Equal(ImportItemKind.Movie, movie.Kind);
        Assert.Equal(9, movie.Rating);
        Assert.True(movie.Watched);
        Assert.Equal(new DateOnly(2020, 3, 14), movie.WatchedOn);
        var episode = result.Items[1];
        Assert.Equal(ImportItemKind.Episode, episode.Kind);
        Assert.Equal(new DateOnly(2021, 1, 2), episode.WatchedOn);
    }

    [Fact]
    public void ImdbSeriesRatingNeverMarksTheShowWatched()
    {
        var result = Parse(
            $"{ImdbRatingsHeader}\n tt0903747,10,2019-05-05,Breaking Bad,Breaking Bad,u,tvSeries,9.5,49,2008,Drama,1,2008-01-20,x"
                .Replace("\n ", "\n", StringComparison.Ordinal));

        var show = Assert.Single(result.Items);
        Assert.Equal(ImportItemKind.Show, show.Kind);
        Assert.Equal(10, show.Rating);
        Assert.False(show.Watched);
        Assert.Null(show.WatchedOn);
    }

    [Fact]
    public void ImdbWatchlistIsDetectedAndUnsupportedTypesAreCounted()
    {
        var result = Parse(string.Join(
            "\n",
            "Position,Const,Created,Modified,Description,Title,Original Title,URL,Title Type,IMDb Rating,Runtime (mins),Year,Genres,Num Votes,Release Date,Directors,Your Rating,Date Rated",
            "1,tt0816692,2024-01-01,2024-01-01,,Interstellar,Interstellar,u,Movie,8.7,169,2014,Drama,1,2014-11-07,x,,",
            "2,tt7000000,2024-01-01,2024-01-01,,A Game,A Game,u,Video Game,8,0,2014,Drama,1,2014-11-07,x,,"));

        Assert.Equal([ImportSource.ImdbWatchlist], result.Sources);
        Assert.True(Assert.Single(result.Items).Watchlist);
        Assert.Equal(1, result.SkippedUnsupported);
    }

    [Fact]
    public void LetterboxdHalfStarsScaleToTenAndRewatchesKeepTheFirstDate()
    {
        var result = Parse(
            string.Join(
                "\n",
                "Date,Name,Year,Letterboxd URI,Rating,Rewatch,Tags,Watched Date",
                "2023-02-02,Heat,1995,u,4.5,,,2023-02-01",
                "2022-02-02,Heat,1995,u,,Yes,,2022-02-01"),
            "diary.csv");

        var item = Assert.Single(result.Items);
        Assert.Equal(9, item.Rating);
        Assert.Equal(new DateOnly(2022, 2, 1), item.WatchedOn);
    }

    [Fact]
    public void LetterboxdWatchedAndWatchlistDifferOnlyByFileName()
    {
        const string content = "Date,Name,Year,Letterboxd URI\n2023-02-02,Heat,1995,u";

        var watched = Assert.Single(Parse(content, "watched.csv").Items);
        var listed = Assert.Single(Parse(content, "watchlist.csv").Items);

        Assert.True(watched.Watched);
        Assert.Null(watched.WatchedOn);
        Assert.True(listed.Watchlist);
        Assert.False(listed.Watched);
    }

    [Fact]
    public void LaterWatchedFileRemovesTheTitleFromTheWatchlist()
    {
        var result = ImportFileParser.Parse(
            [
                new ImportFile("watchlist.csv", "Date,Name,Year,Letterboxd URI\n2023-02-02,Heat,1995,u"),
                new ImportFile("watched.csv", "Date,Name,Year,Letterboxd URI\n2023-03-02,Heat,1995,u"),
            ],
            netflixDayFirstHint: false,
            Today);

        var item = Assert.Single(result.Items);
        Assert.True(item.Watched);
        Assert.False(item.Watchlist);
    }

    [Theory]
    [InlineData("Dark: 1. Sezon: Sırlar", "Dark", 1, "Sırlar")]
    [InlineData("Dark: Season 2: Beginnings and Endings", "Dark", 2, "Beginnings and Endings")]
    [InlineData("Star Trek: Picard: Season 1: Remembrance", "Star Trek: Picard", 1, "Remembrance")]
    [InlineData("Chernobyl: Limited Series: 1:23:45", "Chernobyl", 1, "1: 23: 45")]
    public void NetflixEpisodeTitlesAreSplit(string raw, string show, int season, string episode)
    {
        var item = Assert.Single(Parse($"Title,Date\n\"{raw}\",\"1/2/24\"").Items);

        Assert.Equal(ImportItemKind.Episode, item.Kind);
        Assert.Equal(show, item.Title);
        Assert.Equal(season, item.SeasonNumber);
        Assert.Equal(episode, item.EpisodeTitle);
    }

    [Fact]
    public void NetflixMovieWithColonStaysOneTitle()
    {
        var item = Assert.Single(Parse("Title,Date\n\"Mission: Impossible\",\"1/2/24\"").Items);

        Assert.Equal(ImportItemKind.Movie, item.Kind);
        Assert.Equal("Mission: Impossible", item.Title);
    }

    [Fact]
    public void NetflixDateOrderIsInferredFromTheWholeFile()
    {
        var dayFirst = Parse("Title,Date\nA,\"3/4/24\"\nB,\"25/4/24\"");
        var monthFirst = Parse("Title,Date\nA,\"3/4/24\"\nB,\"4/25/24\"", dayFirst: true);
        var ambiguous = Parse("Title,Date\nA,\"3/4/24\"", dayFirst: true);

        Assert.Equal(new DateOnly(2024, 4, 3), dayFirst.Items[0].WatchedOn);
        Assert.Equal(new DateOnly(2024, 3, 4), monthFirst.Items[0].WatchedOn);
        Assert.Equal(new DateOnly(2024, 4, 3), ambiguous.Items[0].WatchedOn);
    }

    [Fact]
    public void FutureAndImpossibleDatesAreDropped()
    {
        var result = Parse("Title,Date\nA,\"2/31/24\"\nB,\"1/1/30\"");

        Assert.All(result.Items, item => Assert.Null(item.WatchedOn));
    }

    [Fact]
    public void OverlongTitlesAreCountedAsInvalid()
    {
        var result = Parse($"Title,Date\n{new string('a', 501)},1/1/20\nShort,1/1/20");

        Assert.Equal("Short", Assert.Single(result.Items).Title);
        Assert.Equal(1, result.SkippedInvalid);
    }

    [Fact]
    public void UnknownFilesAreRejected()
    {
        var error = Assert.Throws<ValidationException>(() => Parse("a,b,c\n1,2,3"));
        Assert.Throws<ValidationException>(() => Parse(string.Empty));
        Assert.Contains("TV Time", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void QuotedFieldsKeepQuotesCommasAndLineBreaks()
    {
        var item = Assert.Single(Parse("﻿Title,Date\n\"The \"\"Best\"\", Of\nAll\",\"1/2/24\"").Items);

        Assert.Equal("The \"Best\", Of\nAll", item.Title);
    }
}
