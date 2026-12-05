using MovieApp.Application.Services.DailyGuess;

namespace MovieApp.UnitTests.DailyGuess;

public sealed class DailyGuessRulesTests
{
    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void NumberFor_CountsFromTheFirstPuzzleDate()
    {
        Assert.Equal(1, DailyGuessRules.NumberFor(DailyGuessRules.FirstPuzzleDate));
        Assert.Equal(32, DailyGuessRules.NumberFor(new DateOnly(2027, 1, 1)));
    }

    [Theory]
    [InlineData("2026-12-02", true)]
    [InlineData("2026-12-2", false)]
    [InlineData("02/12/2026", false)]
    [InlineData("2026-13-01", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParseDate_AcceptsOnlyIsoDates(string? value, bool expected)
    {
        Assert.Equal(expected, DailyGuessRules.TryParseDate(value, out _));
    }

    [Fact]
    public void IsPlayable_AllowsEveryTimeZonesToday()
    {
        // 02 Dec 03:00 UTC: Honolulu (UTC-10) is still on 01 Dec, Auckland (UTC+13) is already on 02 Dec 16:00,
        // and Kiritimati (UTC+14) is on 02 Dec 17:00.
        var now = Utc(2026, 12, 2, 3);

        Assert.True(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 1), now));
        Assert.True(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 2), now));
        Assert.False(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 3), now));
    }

    [Fact]
    public void IsPlayable_OpensTomorrowOnlyWhereItHasStarted()
    {
        // 02 Dec 10:00 UTC is 03 Dec 00:00 at UTC+14: the first place on Earth to reach 03 Dec.
        Assert.False(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 3), Utc(2026, 12, 2, 9, 59)));
        Assert.True(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 3), Utc(2026, 12, 2, 10)));
    }

    [Fact]
    public void IsPlayable_ClosesYesterdayWhereItHasEnded()
    {
        // 02 Dec 12:00 UTC is 01 Dec 24:00 at UTC-12, the last place still on 01 Dec.
        Assert.True(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 1), Utc(2026, 12, 2, 11, 59)));
        Assert.False(DailyGuessRules.IsPlayable(new DateOnly(2026, 12, 1), Utc(2026, 12, 2, 12)));
    }

    [Fact]
    public void IsPlayable_RejectsDatesBeforeTheFirstPuzzle()
    {
        Assert.False(DailyGuessRules.IsPlayable(new DateOnly(2026, 11, 30), Utc(2026, 11, 30, 12)));
    }

    [Theory]
    [InlineData("abcdefghijklmnop", true)]
    [InlineData("abcdefghijklmno", false)]
    [InlineData("abcdefghijklmnop_-ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789", true)]
    [InlineData("has space 123456789", false)]
    [InlineData("héllo-héllo-héllo-héllo", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidPlayerKey_RequiresAShortUrlSafeToken(string? key, bool expected)
    {
        Assert.Equal(expected, DailyGuessRules.IsValidPlayerKey(key));
    }

    [Fact]
    public void HashPlayerKey_IsStableAndDoesNotContainTheKey()
    {
        var key = "abcdefghijklmnop";
        var hash = DailyGuessRules.HashPlayerKey(key);

        Assert.Equal(hash, DailyGuessRules.HashPlayerKey(key));
        Assert.NotEqual(hash, DailyGuessRules.HashPlayerKey(key + "x"));
        Assert.DoesNotContain(key, hash, StringComparison.Ordinal);
        Assert.Equal(64, hash.Length);
    }

    [Fact]
    public void SeedFor_IsStablePerDateAndDiffersAcrossDates()
    {
        var first = DailyGuessRules.SeedFor(new DateOnly(2026, 12, 2));

        Assert.Equal(first, DailyGuessRules.SeedFor(new DateOnly(2026, 12, 2)));
        Assert.NotEqual(first, DailyGuessRules.SeedFor(new DateOnly(2026, 12, 3)));
    }

    [Theory]
    [InlineData(1994, 1990)]
    [InlineData(2000, 2000)]
    [InlineData(2019, 2010)]
    public void DecadeStart_RoundsDown(int year, int expected)
    {
        Assert.Equal(expected, DailyGuessRules.DecadeStart(year));
    }

    [Fact]
    public void MaskTitle_HidesTheWholeTitleAndItsLongWords()
    {
        var masked = DailyGuessRules.MaskTitle(
            "Two imprisoned men bond. The Shawshank prison hides a redemption story.",
            "The Shawshank Redemption",
            null);

        Assert.DoesNotContain("Shawshank", masked, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("redemption", masked, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Two imprisoned men bond", masked, StringComparison.Ordinal);
        Assert.Contains("prison hides a", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskTitle_KeepsShortConnectingWordsOfAMultiWordTitle()
    {
        var masked = DailyGuessRules.MaskTitle("A man of the people rises.", "Man of the People");

        Assert.Contains("rises", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("people", masked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MaskTitle_MasksAShortSingleWordTitle()
    {
        var masked = DailyGuessRules.MaskTitle("Alien life stalks a crew. The alien wins.", "Alien");

        Assert.DoesNotContain("alien", masked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MaskTitle_MasksTheOriginalTitleToo()
    {
        var masked = DailyGuessRules.MaskTitle(
            "Les Évadés is about hope.",
            "Esaretin Bedeli",
            "Les Évadés");

        Assert.DoesNotContain("Évadés", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskTitle_DoesNotMaskInsideOtherWords()
    {
        var masked = DailyGuessRules.MaskTitle("The cat concatenates.", "Cat");

        Assert.Contains("concatenates", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("The cat", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskTitle_ToleratesRegexCharactersInTheTitle()
    {
        var masked = DailyGuessRules.MaskTitle("M*A*S*H follows surgeons (and M*A*S*H fans).", "M*A*S*H");

        Assert.Equal("▇▇▇▇ follows surgeons (and ▇▇▇▇ fans).", masked);
    }
}
