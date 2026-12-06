using MovieApp.Application.Services.WeeklyDigest;

namespace MovieApp.UnitTests.WeeklyDigest;

public sealed class WeeklyDigestScheduleTests
{
    private static TimeZoneInfo Zone(string id)
    {
        Assert.True(WeeklyDigestSchedule.TryGetZone(id, out var zone), $"zone {id} must exist");
        return zone;
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Theory]
    // Sunday 6 Dec 2026, Istanbul is UTC+3.
    [InlineData(15, 59, false)] // 18:59 local
    [InlineData(16, 0, true)] // 19:00 local
    [InlineData(18, 59, true)] // 21:59 local
    [InlineData(19, 0, false)] // 22:00 local
    public void WindowOpensAtSevenAndClosesAtTenLocal(int utcHour, int utcMinute, bool expected)
    {
        var now = Utc(2026, 12, 6, utcHour, utcMinute);

        Assert.Equal(expected, WeeklyDigestSchedule.IsSendWindow(now, Zone("Europe/Istanbul")));
    }

    [Fact]
    public void SaturdayEveningIsNotSundayEvening()
    {
        Assert.False(WeeklyDigestSchedule.IsSendWindow(Utc(2026, 12, 5, 16), Zone("Europe/Istanbul")));
    }

    [Fact]
    public void SundayEveningInLosAngelesFallsOnMondayUtc()
    {
        // 19:30 PST on Sunday is 03:30 UTC on Monday: the user's clock decides, not UTC.
        var now = Utc(2026, 12, 7, 3, 30);

        Assert.True(WeeklyDigestSchedule.IsSendWindow(now, Zone("America/Los_Angeles")));
        Assert.False(WeeklyDigestSchedule.IsSendWindow(now, Zone("Europe/Istanbul")));
    }

    [Fact]
    public void MidnightInTheUsersZoneIsQuietEvenWhenUtcIsEvening()
    {
        // 21:59 UTC is 00:59 in Istanbul.
        Assert.True(WeeklyDigestSchedule.IsQuietHours(Utc(2026, 12, 6, 21, 59), Zone("Europe/Istanbul")));
    }

    [Theory]
    [InlineData(5, 59, true)] // 08:59 local
    [InlineData(6, 0, false)] // 09:00 local
    [InlineData(18, 59, false)] // 21:59 local
    [InlineData(19, 0, true)] // 22:00 local
    public void QuietHoursEdges(int utcHour, int utcMinute, bool quiet)
    {
        Assert.Equal(
            quiet,
            WeeklyDigestSchedule.IsQuietHours(Utc(2026, 12, 6, utcHour, utcMinute), Zone("Europe/Istanbul")));
    }

    [Fact]
    public void WindowKeyIsStableInsideTheEveningAndChangesNextWeek()
    {
        var zone = Zone("Europe/Istanbul");

        var early = WeeklyDigestSchedule.WindowKey(Utc(2026, 12, 6, 16, 5), zone);
        var late = WeeklyDigestSchedule.WindowKey(Utc(2026, 12, 6, 18, 5), zone);
        var nextWeek = WeeklyDigestSchedule.WindowKey(Utc(2026, 12, 13, 16, 5), zone);

        Assert.Equal("digest:2026-W49", early);
        Assert.Equal(early, late);
        Assert.NotEqual(early, nextWeek);
    }

    [Fact]
    public void WindowKeyHandlesIsoYearBoundary()
    {
        // Sunday 3 Jan 2027 still belongs to ISO week 53 of 2026.
        var key = WeeklyDigestSchedule.WindowKey(Utc(2027, 1, 3, 16, 5), Zone("Europe/Istanbul"));

        Assert.Equal("digest:2026-W53", key);
    }

    [Theory]
    [InlineData("Europe/Istanbul", "Europe/Istanbul")]
    [InlineData("  America/New_York ", "America/New_York")]
    [InlineData("Not/AZone", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeTimeZoneKeepsOnlyKnownZones(string? input, string? expected)
    {
        Assert.Equal(expected, WeeklyDigestSchedule.NormalizeTimeZone(input));
    }

    [Fact]
    public void NormalizeTimeZoneRejectsOverlongInput()
    {
        Assert.Null(WeeklyDigestSchedule.NormalizeTimeZone(new string('a', WeeklyDigestSchedule.MaxTimeZoneLength + 1)));
    }
}
