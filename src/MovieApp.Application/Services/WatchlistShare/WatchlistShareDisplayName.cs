using MovieApp.Domain.Entities;

namespace MovieApp.Application.Services.WatchlistShare;

public static class WatchlistShareDisplayName
{
    public static string? ResolvePublicDisplayName(User user)
    {
        var displayName = user.DisplayName?.Trim();
        if (string.IsNullOrEmpty(displayName))
        {
            return null;
        }

        if (displayName.Contains('@', StringComparison.Ordinal))
        {
            return null;
        }

        if (string.Equals(displayName, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return displayName;
    }
}
