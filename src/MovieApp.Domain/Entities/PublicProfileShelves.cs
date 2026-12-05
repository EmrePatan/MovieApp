namespace MovieApp.Domain.Entities;

/// <summary>
/// Library shelves a member may show on their public web profile. Stored as a bit mask;
/// zero (the default) shows none. A shelf is only ever published when the matching
/// <see cref="UserPrivacySettings"/> flag (watched / favorites) also allows it.
/// </summary>
[Flags]
public enum PublicProfileShelves
{
    None = 0,
    Watched = 1,
    Liked = 2,
    Watchlist = 4,
    Watching = 8,
    All = Watched | Liked | Watchlist | Watching,
}
