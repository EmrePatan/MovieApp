using MovieApp.Application.Models.Watchlists;

namespace MovieApp.Application.Abstractions.Watchlists;

/// <summary>Invitations and membership of shared watchlists, for the current user.</summary>
public interface IWatchlistCollaborationService
{
    /// <summary>Owner and members. Pending invites are listed to the owner only.</summary>
    Task<WatchlistMembersResult> GetMembersAsync(Guid watchlistId, CancellationToken cancellationToken = default);

    /// <summary>Owner only. The invitee must follow the owner; blocks either way look like "user not found".</summary>
    Task InviteAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The owner removes a member or cancels an invite; a member passing their own id leaves the list.
    /// Idempotent: removing someone who is not there succeeds.
    /// </summary>
    Task RemoveMemberAsync(Guid watchlistId, Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WatchlistInvitationResult>> GetInvitationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Idempotent: accepting an invite already accepted succeeds.</summary>
    Task AcceptInvitationAsync(Guid watchlistId, CancellationToken cancellationToken = default);

    /// <summary>Idempotent: declining an invite that no longer exists succeeds.</summary>
    Task DeclineInvitationAsync(Guid watchlistId, CancellationToken cancellationToken = default);
}

/// <summary>Collaboration hooks the existing list services call. Implementations never throw for notification failures.</summary>
public interface IWatchlistCollaborationSupport
{
    /// <summary>Tells the other people on a shared list that <paramref name="actorUserId"/> added a title.</summary>
    Task NotifyItemAddedAsync(Guid watchlistId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Adder details keyed by user id, masked for users the viewer has a block with either way.</summary>
    Task<IReadOnlyDictionary<Guid, WatchlistItemAdderResult>> GetItemAddersAsync(
        Guid viewerUserId,
        IReadOnlyCollection<Guid> adderUserIds,
        CancellationToken cancellationToken = default);

    /// <summary>Owner of each list, keyed by list id.</summary>
    Task<IReadOnlyDictionary<Guid, WatchlistPersonResult>> GetOwnersAsync(
        IReadOnlyCollection<Guid> watchlistIds,
        CancellationToken cancellationToken = default);
}
