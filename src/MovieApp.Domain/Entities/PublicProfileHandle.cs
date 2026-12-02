using System.Text.RegularExpressions;

namespace MovieApp.Domain.Entities;

/// <summary>
/// The handle in <c>moviecaveapp.com/u/&lt;handle&gt;</c>. It is chosen by the member and never
/// derived from the sign-in email, because <see cref="User.UserName"/> is the email local part
/// and is neither unique nor meant to be published.
/// </summary>
public static partial class PublicProfileHandle
{
    public const int MinLength = 3;
    public const int MaxLength = 30;

    [GeneratedRegex("^[a-z0-9][a-z0-9_]{2,29}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>Trims and lower-cases the input; returns false when it is not a valid handle.</summary>
    public static bool TryNormalize(string? raw, out string handle)
    {
        handle = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var candidate = raw.Trim().ToLowerInvariant();
        if (!Pattern().IsMatch(candidate))
        {
            return false;
        }

        handle = candidate;
        return true;
    }
}
