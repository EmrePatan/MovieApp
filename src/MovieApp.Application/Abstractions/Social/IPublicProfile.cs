using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Social;

public sealed record PublicProfileShelfItem(
    Guid Id,
    string Type,
    string Title,
    int? Year,
    decimal VoteAverage,
    string? PosterPath);

public sealed record PublicProfileShelf(
    PublicProfileShelves Kind,
    IReadOnlyList<PublicProfileShelfItem> Items);

/// <summary>
/// Everything the public web profile may show, already filtered by the member's privacy
/// settings. <see cref="ShowWatched"/> is carried so the page layer can decide on Film DNA.
/// </summary>
public sealed record PublicProfileData(
    Guid UserId,
    string Handle,
    string DisplayName,
    string? AvatarUrl,
    int FollowersCount,
    int FollowingCount,
    bool ShowWatched,
    IReadOnlyList<PublicProfileShelf> Shelves);

public interface IPublicProfileReader
{
    /// <summary>
    /// Returns the profile only when the member switched the public web profile on, the account is
    /// not private, active and not a synthetic actor. Anything else is <c>null</c> (served as 404).
    /// </summary>
    Task<PublicProfileData?> FindByHandleAsync(string handle, CancellationToken cancellationToken = default);

    /// <summary>
    /// Same eligibility as <see cref="FindByHandleAsync"/>, but only resolves the member id (app deep links).
    /// A signed-in <paramref name="viewerId"/> blocked by, or blocking, the member gets <c>null</c>, like the
    /// in-app profile.
    /// </summary>
    Task<Guid?> ResolveUserIdAsync(string handle, Guid? viewerId, CancellationToken cancellationToken = default);
}

public sealed record PublicProfileSettingsResult(
    bool Enabled,
    string? Handle,
    IReadOnlyList<string> Shelves,
    bool AccountIsPrivate);

public sealed record UpdatePublicProfileSettingsRequest(
    bool Enabled,
    string? Handle,
    IReadOnlyList<string>? Shelves);

public interface IPublicProfileSettingsService
{
    Task<PublicProfileSettingsResult> GetAsync(CancellationToken cancellationToken = default);

    Task<PublicProfileSettingsResult> UpdateAsync(
        UpdatePublicProfileSettingsRequest request,
        CancellationToken cancellationToken = default);
}

public static class PublicProfileShelfNames
{
    public const string Watched = "watched";
    public const string Liked = "liked";
    public const string Watchlist = "watchlist";
    public const string Watching = "watching";

    public static readonly IReadOnlyList<(PublicProfileShelves Flag, string Name)> All =
    [
        (PublicProfileShelves.Liked, Liked),
        (PublicProfileShelves.Watched, Watched),
        (PublicProfileShelves.Watchlist, Watchlist),
        (PublicProfileShelves.Watching, Watching),
    ];

    public static PublicProfileShelves Parse(IEnumerable<string>? names)
    {
        var result = PublicProfileShelves.None;
        foreach (var name in names ?? [])
        {
            var match = All.FirstOrDefault(entry =>
                string.Equals(entry.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match.Name is null)
            {
                throw new Exceptions.ValidationException($"Unknown shelf '{name}'.", "public_profile_unknown_shelf");
            }

            result |= match.Flag;
        }

        return result;
    }

    public static IReadOnlyList<string> ToNames(int mask) =>
        All.Where(entry => (mask & (int)entry.Flag) != 0).Select(entry => entry.Name).ToList();
}
