using MovieApp.Application.Models.Discovery;

namespace MovieApp.Application.Services.WatchRooms;

public sealed record WatchRoomCandidateView(
    int Position,
    Guid MovieId,
    string Title,
    int? Year,
    string? PosterUrl,
    decimal VoteAverage,
    string? Overview);

/// <summary><paramref name="Id"/> is only filled for the host, who may remove people in the lobby.</summary>
public sealed record WatchRoomParticipantView(
    Guid? Id,
    string DisplayName,
    bool IsHost,
    bool IsYou,
    int VotedCount);

public sealed record WatchRoomVoteView(int Position, bool Liked);

public sealed record WatchRoomNearMatchView(int Position, int Likes);

/// <summary>
/// What one viewer may see. Someone who has not joined gets the status and head count only.
/// Nobody ever receives another participant's votes or platforms.
/// </summary>
public sealed record WatchRoomView(
    string Status,
    string Region,
    DateTime ExpiresAtUtc,
    int ParticipantCount,
    bool IsFull,
    bool IsMember,
    Guid? HostRoomId,
    bool HasPlatformFilter,
    IReadOnlyList<WatchRoomParticipantView> Participants,
    IReadOnlyList<WatchRoomCandidateView> Candidates,
    IReadOnlyList<WatchRoomVoteView> MyVotes,
    IReadOnlyList<int> Matches,
    IReadOnlyList<WatchRoomNearMatchView> NearMatches,
    WatchRoomPostView? Post = null);

/// <summary>
/// Filled for a signed-in participant only. <paramref name="ActivityId"/> is empty when the post is
/// deleted or this viewer may not open it. <paramref name="NamedOthers"/> is who else would appear by
/// name if the viewer shared now.
/// </summary>
public sealed record WatchRoomPostView(
    bool ShowMyName,
    bool CanShare,
    bool IsShared,
    Guid? ActivityId,
    IReadOnlyList<string> NamedOthers);

public sealed record WatchRoomPostShared(Guid ActivityId);

public sealed record WatchRoomCreated(Guid RoomId, string InviteToken, string InviteUrl, WatchRoomView Room);

public sealed record WatchRoomSummary(
    Guid RoomId,
    string Status,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    int ParticipantCount);

public interface IWatchRoomService
{
    Task<WatchRoomCreated> CreateAsync(
        string region,
        string participantKey,
        string? displayName,
        IReadOnlyList<int>? providerIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WatchRoomSummary>> ListMineAsync(CancellationToken cancellationToken = default);

    Task<WatchRoomView> StartAsync(
        Guid roomId,
        string contentLocale,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid roomId, CancellationToken cancellationToken = default);

    Task RemoveParticipantAsync(Guid roomId, Guid participantId, CancellationToken cancellationToken = default);

    Task<WatchRoomView> GetAsync(
        string inviteToken,
        string? participantKey,
        CancellationToken cancellationToken = default);

    Task<WatchRoomView> JoinAsync(
        string inviteToken,
        string participantKey,
        string? displayName,
        IReadOnlyList<int>? providerIds,
        CancellationToken cancellationToken = default);

    Task LeaveAsync(string inviteToken, string participantKey, CancellationToken cancellationToken = default);

    Task<WatchRoomView> VoteAsync(
        string inviteToken,
        string participantKey,
        int position,
        bool liked,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiscoveryWatchProviderItem>> GetProvidersAsync(
        string inviteToken,
        CancellationToken cancellationToken = default);

    Task<WatchRoomView> SetPostConsentAsync(
        string inviteToken,
        string participantKey,
        bool showName,
        CancellationToken cancellationToken = default);

    Task<WatchRoomPostShared> SharePostAsync(
        string inviteToken,
        string participantKey,
        CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}
