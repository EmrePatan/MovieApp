using System.Globalization;
using System.Text;
using MovieApp.Application.Validation;

namespace MovieApp.Application.Services.WatchRooms;

public static class WatchRoomRules
{
    public const int MaxParticipants = 4;
    public const int MinParticipantsToStart = 2;
    public const int DeckSize = 20;
    public const int MinDeckSize = 5;
    public const int MaxActiveRoomsPerHost = 3;
    public const int MaxDisplayNameLength = 20;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>Returns null when nothing printable is left.</summary>
    public static string? SanitizeDisplayName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder();
        var pendingSpace = false;
        var length = 0;
        foreach (var rune in value.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            // Control and format characters include the bidi overrides that can disguise a name.
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
            {
                continue;
            }

            if (length + (pendingSpace ? 2 : 1) > MaxDisplayNameLength)
            {
                break;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                length++;
                pendingSpace = false;
            }

            builder.Append(rune.ToString());
            length++;
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    /// <summary>
    /// Any participant's subscription is enough. The list is capped at the discover limit, in the order
    /// the participants are given (host first).
    /// </summary>
    public static IReadOnlyList<int> UnionProviderIds(IEnumerable<IReadOnlyList<int>> perParticipant) =>
        perParticipant
            .SelectMany(ids => ids)
            .Distinct()
            .Take(AdvancedDiscoverValidator.MaximumWatchProviders)
            .ToList();
}
