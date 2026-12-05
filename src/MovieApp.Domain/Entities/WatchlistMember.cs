namespace MovieApp.Domain.Entities;

public enum WatchlistMemberStatus
{
    Pending = 0,
    Active = 1,
}

/// <summary>
/// A user other than the owner who was invited to a watchlist. The owner is never stored here:
/// <see cref="Watchlist.UserId"/> stays the single owner. Declining, leaving or being removed deletes the row.
/// </summary>
public sealed class WatchlistMember
{
    /// <summary>Most people on one list, the owner included. Pending invites count too.</summary>
    public const int MaxPeoplePerList = 10;

    public Guid Id { get; set; }

    public Guid WatchlistId { get; set; }

    public Guid UserId { get; set; }

    public Guid InvitedByUserId { get; set; }

    public WatchlistMemberStatus Status { get; set; }

    public DateTime InvitedAtUtc { get; set; }

    public DateTime? JoinedAtUtc { get; set; }

    public Watchlist Watchlist { get; set; } = null!;

    public User User { get; set; } = null!;

    public static WatchlistMember Invite(Guid watchlistId, Guid userId, Guid invitedByUserId, DateTime utcNow)
    {
        if (watchlistId == Guid.Empty)
        {
            throw new ArgumentException("Watchlist id is required.", nameof(watchlistId));
        }

        if (userId == Guid.Empty || invitedByUserId == Guid.Empty)
        {
            throw new ArgumentException("User ids are required.");
        }

        if (userId == invitedByUserId)
        {
            throw new InvalidOperationException("Users cannot invite themselves.");
        }

        return new WatchlistMember
        {
            Id = Guid.NewGuid(),
            WatchlistId = watchlistId,
            UserId = userId,
            InvitedByUserId = invitedByUserId,
            Status = WatchlistMemberStatus.Pending,
            InvitedAtUtc = utcNow,
        };
    }

    public void Accept(DateTime utcNow)
    {
        if (Status != WatchlistMemberStatus.Pending)
        {
            throw new InvalidOperationException("Only pending invitations can be accepted.");
        }

        Status = WatchlistMemberStatus.Active;
        JoinedAtUtc = utcNow;
    }
}
