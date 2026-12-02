namespace MovieApp.Domain.Entities;

public sealed class UserPrivacySettings
{
    public Guid UserId { get; set; }

    public bool IsPrivate { get; set; }

    public bool ShowWatched { get; set; } = true;

    public bool ShowRatings { get; set; } = true;

    public bool ShowFavorites { get; set; } = true;

    public bool ShowReviews { get; set; } = true;

    /// <summary>
    /// Opt-in: the member's profile is served at <c>/u/&lt;handle&gt;</c> on the public web.
    /// Off by default; <see cref="IsPrivate"/> always wins over it.
    /// </summary>
    public bool PublicProfileEnabled { get; set; }

    /// <summary>Lower-case public handle; unique across members. Null until the member picks one.</summary>
    public string? PublicHandle { get; set; }

    /// <summary>Library shelves shown on the public web profile (<see cref="PublicProfileShelves"/> bit mask).</summary>
    public int PublicShelfMask { get; set; }

    public DateTime UpdatedAt { get; set; }

    public static UserPrivacySettings CreateDefault(Guid userId, DateTime utcNow)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        return new UserPrivacySettings
        {
            UserId = userId,
            IsPrivate = false,
            ShowWatched = true,
            ShowRatings = true,
            ShowFavorites = true,
            ShowReviews = true,
            UpdatedAt = utcNow
        };
    }

    public void Update(
        bool isPrivate,
        bool showWatched,
        bool showRatings,
        bool showFavorites,
        bool showReviews,
        DateTime utcNow)
    {
        IsPrivate = isPrivate;
        if (isPrivate)
        {
            // A private account must never stay on the public web. The member has to turn
            // the public profile on again on purpose after making the account public.
            PublicProfileEnabled = false;
        }

        ShowWatched = showWatched;
        ShowRatings = showRatings;
        ShowFavorites = showFavorites;
        ShowReviews = showReviews;
        UpdatedAt = utcNow;
    }

    public void EnablePublicProfile(string handle, PublicProfileShelves shelves, DateTime utcNow)
    {
        if (IsPrivate)
        {
            throw new InvalidOperationException("A private account cannot have a public web profile.");
        }

        PublicProfileEnabled = true;
        PublicHandle = handle;
        PublicShelfMask = (int)(shelves & PublicProfileShelves.All);
        UpdatedAt = utcNow;
    }

    public void DisablePublicProfile(DateTime utcNow)
    {
        PublicProfileEnabled = false;
        UpdatedAt = utcNow;
    }
}
