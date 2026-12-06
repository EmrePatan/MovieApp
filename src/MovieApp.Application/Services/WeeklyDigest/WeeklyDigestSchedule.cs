using System.Globalization;

namespace MovieApp.Application.Services.WeeklyDigest;

/// <summary>When the weekly recap may be created and sent, always in the user's own time zone.</summary>
public static class WeeklyDigestSchedule
{
    public const DayOfWeek SendDay = DayOfWeek.Sunday;

    /// <summary>First local hour a digest may be created.</summary>
    public const int WindowStartHour = 19;

    /// <summary>First local hour a digest may no longer be created.</summary>
    public const int WindowEndHour = 22;

    /// <summary>Nothing from the digest is pushed from this local hour on.</summary>
    public const int QuietStartHour = 22;

    /// <summary>Nothing from the digest is pushed before this local hour.</summary>
    public const int QuietEndHour = 9;

    /// <summary>A digest that waited longer than this is stale: the week moved on or it is late at night.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(3);

    public const int MaxTimeZoneLength = 64;

    /// <summary>Returns the trimmed zone id when this server knows it, otherwise null.</summary>
    public static string? NormalizeTimeZone(string? timeZoneId)
    {
        var trimmed = timeZoneId?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxTimeZoneLength)
        {
            return null;
        }

        return TryGetZone(trimmed, out _) ? trimmed : null;
    }

    public static bool TryGetZone(string? timeZoneId, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return false;
        }

        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    public static DateTime ToLocal(DateTime utcNow, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);

    public static bool IsSendWindow(DateTime utcNow, TimeZoneInfo zone)
    {
        var local = ToLocal(utcNow, zone);
        return local.DayOfWeek == SendDay
            && local.Hour >= WindowStartHour
            && local.Hour < WindowEndHour;
    }

    public static bool IsQuietHours(DateTime utcNow, TimeZoneInfo zone)
    {
        var hour = ToLocal(utcNow, zone).Hour;
        return hour >= QuietStartHour || hour < QuietEndHour;
    }

    /// <summary>One key per user and local ISO week, so a repeated run finds the digest already made.</summary>
    public static string WindowKey(DateTime utcNow, TimeZoneInfo zone)
    {
        var local = ToLocal(utcNow, zone);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"digest:{ISOWeek.GetYear(local)}-W{ISOWeek.GetWeekOfYear(local):00}");
    }
}
