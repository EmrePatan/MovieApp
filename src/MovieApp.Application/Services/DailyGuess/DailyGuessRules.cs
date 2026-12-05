using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MovieApp.Application.Services.DailyGuess;

/// <summary>The pure rules of the daily puzzle: dates, numbering, keys and spoiler masking.</summary>
public static class DailyGuessRules
{
    public const int MaxGuesses = 6;

    /// <summary>Puzzle number 1.</summary>
    public static readonly DateOnly FirstPuzzleDate = new(2026, 12, 1);

    private const string MaskText = "▇▇▇▇";
    private const int MinMaskedWordLength = 5;
    private const int MinMaskedSingleWordTitleLength = 3;

    private static readonly Regex PlayerKeyPattern = new("^[A-Za-z0-9_-]{16,64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static int NumberFor(DateOnly date) => date.DayNumber - FirstPuzzleDate.DayNumber + 1;

    public static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>
    /// A date label is playable while it is "today" somewhere on Earth: between the date at UTC-12 and the
    /// date at UTC+14. That lets every time zone play its own day, and keeps tomorrow's film from being read
    /// a day early or yesterday's replayed after the fact.
    /// </summary>
    public static bool IsPlayable(DateOnly date, DateTimeOffset nowUtc)
    {
        var earliest = DateOnly.FromDateTime(nowUtc.UtcDateTime.AddHours(-12));
        var latest = DateOnly.FromDateTime(nowUtc.UtcDateTime.AddHours(14));
        return date >= FirstPuzzleDate && date >= earliest && date <= latest;
    }

    public static bool IsValidPlayerKey(string? playerKey) =>
        playerKey is not null && PlayerKeyPattern.IsMatch(playerKey);

    public static string HashPlayerKey(string playerKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(playerKey)));

    /// <summary>The same date always produces the same seed, so every server instance picks the same film.</summary>
    public static ulong SeedFor(DateOnly date)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"daily-guess:{date:yyyy-MM-dd}"));
        return BitConverter.ToUInt64(digest, 0);
    }

    public static int DecadeStart(int year) => year - (year % 10);

    /// <summary>
    /// Hides the film's title from its own synopsis: the whole title first, then any long word from it, so a
    /// plot hint cannot simply name the answer.
    /// </summary>
    public static string MaskTitle(string text, params string?[] titles)
    {
        var masked = text;
        var words = new List<string>();

        foreach (var title in titles)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var trimmed = title.Trim();
            masked = ReplaceWholeWord(masked, trimmed);

            var titleWords = Regex.Matches(trimmed, @"[\p{L}\p{N}]+")
                .Select(match => match.Value)
                .ToList();
            var minLength = titleWords.Count == 1 ? MinMaskedSingleWordTitleLength : MinMaskedWordLength;
            words.AddRange(titleWords.Where(word => word.Length >= minLength));
        }

        foreach (var word in words.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            masked = ReplaceWholeWord(masked, word);
        }

        return masked;
    }

    private static string ReplaceWholeWord(string text, string value) =>
        Regex.Replace(
            text,
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(value)}(?![\p{{L}}\p{{N}}])",
            MaskText,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
