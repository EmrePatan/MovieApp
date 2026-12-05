namespace MovieApp.Domain.Entities;

/// <summary>"Completed" is not stored: it is derived from the votes, so it cannot go stale.</summary>
public enum WatchRoomStatus
{
    Lobby = 0,
    Voting = 1,
}

/// <summary>A short-lived room where 2-4 people swipe the same films to find one they all like.</summary>
public sealed class WatchRoom
{
    public Guid Id { get; set; }

    public Guid HostUserId { get; set; }

    public string InviteTokenHash { get; set; } = string.Empty;

    public string Region { get; set; } = string.Empty;

    public WatchRoomStatus Status { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public User HostUser { get; set; } = null!;

    public List<WatchRoomParticipant> Participants { get; set; } = [];

    public List<WatchRoomCandidate> Candidates { get; set; } = [];
}

public sealed class WatchRoomParticipant
{
    public Guid Id { get; set; }

    public Guid RoomId { get; set; }

    /// <summary>0-3. Slot 0 is the host. Unique per room, which also caps the room size.</summary>
    public int Slot { get; set; }

    public Guid? UserId { get; set; }

    /// <summary>Hash of the secret the participant's device generated.</summary>
    public string KeyHash { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public List<int> ProviderIds { get; set; } = [];

    /// <summary>The participant's own consent to be named if the result is shared to the feed.</summary>
    public bool ShowNameInPost { get; set; }

    public DateTime JoinedAtUtc { get; set; }

    public WatchRoom Room { get; set; } = null!;

    public User? User { get; set; }

    public List<WatchRoomVote> Votes { get; set; } = [];
}

/// <summary>A copy of the film as it was when the deck was dealt.</summary>
public sealed class WatchRoomCandidate
{
    public Guid RoomId { get; set; }

    public int Position { get; set; }

    public Guid MovieId { get; set; }

    public string Title { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string? PosterUrl { get; set; }

    public decimal VoteAverage { get; set; }

    public string? Overview { get; set; }

    public WatchRoom Room { get; set; } = null!;
}

public sealed class WatchRoomVote
{
    public Guid ParticipantId { get; set; }

    public int Position { get; set; }

    public bool Liked { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public WatchRoomParticipant Participant { get; set; } = null!;
}
