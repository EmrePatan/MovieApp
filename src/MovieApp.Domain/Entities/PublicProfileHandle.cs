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

    /// <summary>
    /// Handles a member may not take: they read as the app, its staff or one of its own web paths.
    /// Compared after normalization and with underscores removed, so "Mod_erator" is caught too.
    /// </summary>
    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
    {
        "about", "account", "admin", "administrator", "anonymous", "api", "app", "apps", "billing",
        "blog", "contact", "daily", "deleted", "dev", "download", "help", "info", "legal", "login",
        "logout", "mail", "mod", "moderator", "movie", "movies", "news", "noreply", "null", "official",
        "owner", "press", "privacy", "register", "report", "root", "security", "settings", "signin",
        "signup", "staff", "status", "support", "system", "team", "terms", "test", "undefined", "user",
        "users", "verified", "watch", "watchlist", "web", "www",
    };

    /// <summary>Brand words that may not appear anywhere in a handle.</summary>
    private static readonly string[] ReservedFragments = ["moviecave", "movieapp"];

    /// <summary>True for a normalized handle that is kept back for the app itself.</summary>
    public static bool IsReserved(string normalizedHandle)
    {
        var compact = normalizedHandle.Replace("_", string.Empty, StringComparison.Ordinal);
        return ReservedNames.Contains(normalizedHandle)
            || ReservedNames.Contains(compact)
            || ReservedFragments.Any(fragment => compact.Contains(fragment, StringComparison.Ordinal));
    }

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
