using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.Discovery;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Discovery;
using MovieApp.Application.Services.WatchlistShare;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Application.Validation;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.WatchRooms;

/// <summary>
/// Every change to a room locks its row first, so joins, start, removal and votes are serialised.
/// </summary>
public sealed partial class WatchRoomService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IWatchRoomDeckBuilder deckBuilder,
    IDiscoveryWatchProvidersService watchProvidersService,
    ISocialPushNotifier pushNotifier,
    IOptions<CatalogShareOptions> catalogShareOptions) : IWatchRoomService
{
    private const string NotFoundMessage = "This room does not exist or has expired.";

    public async Task<WatchRoomCreated> CreateAsync(
        string region,
        string participantKey,
        string? displayName,
        IReadOnlyList<int>? providerIds,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var normalizedRegion = NormalizeRegion(region);
        var keyHash = HashKey(participantKey);
        var name = await ResolveNameAsync(displayName, userId, cancellationToken);
        var providers = await ResolveProviderIdsAsync(providerIds, userId, cancellationToken);
        var token = PasswordResetTokenGenerator.GenerateToken();
        var tokenHash = PasswordResetTokenHasher.HashToken(token);

        var roomId = await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            var lockKey = $"watch-room-host:{userId:N}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);

            var now = DateTime.UtcNow;
            var active = await dbContext.WatchRooms
                .Include(room => room.Participants)
                .Where(room => room.HostUserId == userId && room.ExpiresAtUtc > now)
                .ToListAsync(ct);

            // The same device asking again (double tap, lost response) gets its room back. Only the
            // hash of the old link is stored, so a new link replaces it.
            var repeated = active.FirstOrDefault(room => room.Status == WatchRoomStatus.Lobby
                && room.Participants.Any(p => p.Slot == 0 && p.KeyHash == keyHash));
            if (repeated is not null)
            {
                repeated.InviteTokenHash = tokenHash;
                await dbContext.SaveChangesAsync(ct);
                return repeated.Id;
            }

            if (active.Count >= WatchRoomRules.MaxActiveRoomsPerHost)
            {
                throw new ConflictException(
                    "You already have the maximum number of open rooms. Close one first.",
                    "watch_room_limit");
            }

            var room = new WatchRoom
            {
                Id = Guid.NewGuid(),
                HostUserId = userId,
                InviteTokenHash = tokenHash,
                Region = normalizedRegion,
                Status = WatchRoomStatus.Lobby,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.Add(WatchRoomRules.Lifetime),
            };
            room.Participants.Add(new WatchRoomParticipant
            {
                Id = Guid.NewGuid(),
                RoomId = room.Id,
                Slot = 0,
                UserId = userId,
                KeyHash = keyHash,
                DisplayName = name ?? "Host",
                ProviderIds = providers,
                JoinedAtUtc = now,
            });
            dbContext.WatchRooms.Add(room);
            await dbContext.SaveChangesAsync(ct);
            return room.Id;
        }, cancellationToken);

        var created = await LoadByIdAsync(roomId, cancellationToken);
        return new WatchRoomCreated(
            roomId,
            token,
            $"{catalogShareOptions.Value.PublicWebBaseUrl.TrimEnd('/')}/watch/{token}",
            ToView(created, created.Participants.Single(p => p.Slot == 0)));
    }

    public async Task<IReadOnlyList<WatchRoomSummary>> ListMineAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;
        var rooms = await dbContext.WatchRooms.AsNoTracking()
            .Where(room => room.HostUserId == userId && room.ExpiresAtUtc > now)
            .OrderByDescending(room => room.CreatedAtUtc)
            .Select(room => new
            {
                room.Id,
                room.Status,
                room.CreatedAtUtc,
                room.ExpiresAtUtc,
                Count = room.Participants.Count,
            })
            .ToListAsync(cancellationToken);

        return rooms
            .Select(room => new WatchRoomSummary(
                room.Id,
                room.Status.ToString(),
                room.CreatedAtUtc,
                room.ExpiresAtUtc,
                room.Count))
            .ToList();
    }

    public async Task<WatchRoomView> StartAsync(
        Guid roomId,
        string contentLocale,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var room = await LoadHostedAsync(roomId, userId, cancellationToken);
        if (room.Status != WatchRoomStatus.Lobby)
        {
            return ToView(room, room.Participants.FirstOrDefault(p => p.Slot == 0));
        }

        EnsureEnoughParticipants(room);
        var signature = Signature(room.Participants);
        var members = room.Participants
            .OrderBy(p => p.Slot)
            .Select(p => new WatchRoomDeckMember(p.UserId, p.ProviderIds.ToList()))
            .ToList();

        // Provider calls happen without a lock; the room is checked again before the deck is stored.
        var deck = await deckBuilder.BuildAsync(room.Region, members, contentLocale, cancellationToken);
        if (deck.Count < WatchRoomRules.MinDeckSize)
        {
            throw new ConflictException(
                "Not enough films were found for these platforms. Add more platforms and try again.",
                "watch_room_too_few_candidates");
        }

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var current = await dbContext.WatchRooms
                .Include(item => item.Participants)
                .FirstOrDefaultAsync(item => item.Id == roomId, ct)
                ?? throw new NotFoundException(NotFoundMessage);
            if (current.Status != WatchRoomStatus.Lobby)
            {
                return;
            }

            if (Signature(current.Participants) != signature)
            {
                throw new ConflictException(
                    "The people in the room changed while starting. Try again.",
                    "watch_room_changed");
            }

            current.Status = WatchRoomStatus.Voting;
            current.StartedAtUtc = DateTime.UtcNow;
            dbContext.WatchRoomCandidates.AddRange(deck.Select((item, position) => ToCandidate(roomId, position, item)));
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        var started = await LoadByIdAsync(roomId, cancellationToken);
        return ToView(started, started.Participants.FirstOrDefault(p => p.Slot == 0));
    }

    public async Task DeleteAsync(Guid roomId, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        // Deleting a room that is already gone succeeds, so a retry is harmless.
        await dbContext.WatchRooms
            .Where(room => room.Id == roomId && room.HostUserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task RemoveParticipantAsync(
        Guid roomId,
        Guid participantId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var room = await LoadHostedAsync(roomId, userId, ct);
            EnsureLobby(room);
            await dbContext.WatchRoomParticipants
                .Where(p => p.RoomId == roomId && p.Id == participantId && p.Slot != 0)
                .ExecuteDeleteAsync(ct);
        }, cancellationToken);
    }

    public async Task<WatchRoomView> GetAsync(
        string inviteToken,
        string? participantKey,
        CancellationToken cancellationToken = default)
    {
        var room = await LoadByTokenAsync(inviteToken, cancellationToken);
        return await ToViewWithPostAsync(room, FindViewer(room, participantKey), cancellationToken);
    }

    public async Task<WatchRoomView> JoinAsync(
        string inviteToken,
        string participantKey,
        string? displayName,
        IReadOnlyList<int>? providerIds,
        CancellationToken cancellationToken = default)
    {
        var keyHash = HashKey(participantKey);
        var userId = currentUser.IsAuthenticated ? currentUser.UserId : null;
        var roomId = (await LoadByTokenAsync(inviteToken, cancellationToken)).Id;
        var name = await ResolveNameAsync(displayName, userId, cancellationToken);
        var providers = await ResolveProviderIdsAsync(providerIds, userId, cancellationToken);

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var room = await dbContext.WatchRooms
                .Include(item => item.Participants)
                .FirstOrDefaultAsync(item => item.Id == roomId, ct)
                ?? throw new NotFoundException(NotFoundMessage);

            var sameKey = room.Participants.FirstOrDefault(p => p.KeyHash == keyHash);
            if (sameKey is not null)
            {
                return;
            }

            // The same account on another device takes over its own seat.
            var sameAccount = userId is null ? null : room.Participants.FirstOrDefault(p => p.UserId == userId);
            if (sameAccount is not null)
            {
                sameAccount.KeyHash = keyHash;
                await dbContext.SaveChangesAsync(ct);
                return;
            }

            EnsureLobby(room);
            if (name is null)
            {
                throw new ValidationException("A name is required.");
            }

            var slot = Enumerable.Range(0, WatchRoomRules.MaxParticipants)
                .Except(room.Participants.Select(p => p.Slot))
                .Select(value => (int?)value)
                .FirstOrDefault()
                ?? throw new ConflictException("This room is full.", "watch_room_full");

            dbContext.WatchRoomParticipants.Add(new WatchRoomParticipant
            {
                Id = Guid.NewGuid(),
                RoomId = roomId,
                Slot = slot,
                UserId = userId,
                KeyHash = keyHash,
                DisplayName = name,
                ProviderIds = providers,
                JoinedAtUtc = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        var joined = await LoadByIdAsync(roomId, cancellationToken);
        return ToView(joined, FindViewer(joined, participantKey));
    }

    public async Task LeaveAsync(
        string inviteToken,
        string participantKey,
        CancellationToken cancellationToken = default)
    {
        var keyHash = HashKey(participantKey);
        var roomId = (await LoadByTokenAsync(inviteToken, cancellationToken)).Id;

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var room = await dbContext.WatchRooms
                .Include(item => item.Participants)
                .FirstOrDefaultAsync(item => item.Id == roomId, ct)
                ?? throw new NotFoundException(NotFoundMessage);

            var participant = room.Participants.FirstOrDefault(p => p.KeyHash == keyHash);
            if (participant is null)
            {
                return;
            }

            EnsureLobby(room);
            if (participant.Slot == 0)
            {
                throw new ConflictException("The host closes the room instead of leaving it.", "watch_room_host");
            }

            dbContext.WatchRoomParticipants.Remove(participant);
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);
    }

    public async Task<WatchRoomView> VoteAsync(
        string inviteToken,
        string participantKey,
        int position,
        bool liked,
        CancellationToken cancellationToken = default)
    {
        var keyHash = HashKey(participantKey);
        var roomId = (await LoadByTokenAsync(inviteToken, cancellationToken)).Id;

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await LockRoomAsync(roomId, ct);
            var status = await dbContext.WatchRooms
                .Where(item => item.Id == roomId)
                .Select(item => (WatchRoomStatus?)item.Status)
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException(NotFoundMessage);

            var participantId = await dbContext.WatchRoomParticipants
                .Where(p => p.RoomId == roomId && p.KeyHash == keyHash)
                .Select(p => (Guid?)p.Id)
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("You are not in this room.");

            if (status != WatchRoomStatus.Voting)
            {
                throw new ConflictException("Voting has not started yet.", "watch_room_not_started");
            }

            if (!await dbContext.WatchRoomCandidates.AnyAsync(c => c.RoomId == roomId && c.Position == position, ct))
            {
                throw new ValidationException("Unknown film position.");
            }

            // The first vote stands; sending it again is a harmless retry.
            if (await dbContext.WatchRoomVotes.AnyAsync(
                    v => v.ParticipantId == participantId && v.Position == position, ct))
            {
                return;
            }

            dbContext.WatchRoomVotes.Add(new WatchRoomVote
            {
                ParticipantId = participantId,
                Position = position,
                Liked = liked,
                CreatedAtUtc = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync(ct);
        }, cancellationToken);

        var room = await LoadByIdAsync(roomId, cancellationToken);
        return await ToViewWithPostAsync(room, FindViewer(room, participantKey), cancellationToken);
    }

    public async Task<IReadOnlyList<DiscoveryWatchProviderItem>> GetProvidersAsync(
        string inviteToken,
        CancellationToken cancellationToken = default)
    {
        var room = await LoadByTokenAsync(inviteToken, cancellationToken);
        return await watchProvidersService.GetWatchProvidersAsync(
            SearchContentType.Movie, room.Region, cancellationToken);
    }

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        // Participants, candidates and votes go with the room through cascading keys.
        return dbContext.WatchRooms
            .Where(room => room.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static WatchRoomView ToView(WatchRoom room, WatchRoomParticipant? viewer)
    {
        var participants = room.Participants.OrderBy(p => p.Slot).ToList();
        var deckSize = room.Candidates.Count;
        var voting = room.Status == WatchRoomStatus.Voting;
        var completed = voting && participants.All(p => p.Votes.Count >= deckSize);
        var status = completed ? "Completed" : room.Status.ToString();
        var isMember = viewer is not null;
        var isHost = viewer?.Slot == 0;

        var likes = participants
            .SelectMany(p => p.Votes)
            .Where(v => v.Liked)
            .GroupBy(v => v.Position)
            .ToDictionary(group => group.Key, group => group.Count());

        // Matches are the finale: nobody gets them until everyone has finished the deck.
        // One person cannot match alone, which can happen if everyone else deletes their account.
        var matches = isMember && completed && participants.Count >= WatchRoomRules.MinParticipantsToStart
            ? likes.Where(pair => pair.Value == participants.Count).Select(pair => pair.Key).Order().ToList()
            : [];

        var nearMatches = isMember && completed && matches.Count == 0
            ? likes
                .Where(pair => pair.Value >= 2)
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key)
                .Select(pair => new WatchRoomNearMatchView(pair.Key, pair.Value))
                .ToList()
            : [];

        return new WatchRoomView(
            status,
            room.Region,
            room.ExpiresAtUtc,
            participants.Count,
            participants.Count >= WatchRoomRules.MaxParticipants,
            isMember,
            isHost ? room.Id : null,
            participants.Any(p => p.ProviderIds.Count > 0),
            !isMember
                ? []
                : participants.Select(p => new WatchRoomParticipantView(
                    isHost ? p.Id : null,
                    p.DisplayName,
                    p.Slot == 0,
                    p.Id == viewer!.Id,
                    p.Votes.Count)).ToList(),
            !isMember
                ? []
                : room.Candidates
                    .OrderBy(c => c.Position)
                    .Select(c => new WatchRoomCandidateView(
                        c.Position, c.MovieId, c.Title, c.Year, c.PosterUrl, c.VoteAverage, c.Overview))
                    .ToList(),
            viewer is null
                ? []
                : viewer.Votes
                    .OrderBy(v => v.Position)
                    .Select(v => new WatchRoomVoteView(v.Position, v.Liked))
                    .ToList(),
            matches,
            nearMatches);
    }

    private static WatchRoomCandidate ToCandidate(Guid roomId, int position, SearchItem item) => new()
    {
        RoomId = roomId,
        Position = position,
        MovieId = item.Id,
        Title = Truncate(item.Title, 300)!,
        Year = item.Year ?? item.ReleaseDate?.Year,
        PosterUrl = Truncate(item.PosterUrl, 500),
        VoteAverage = item.VoteAverage,
        Overview = Truncate(item.Overview, 600),
    };

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..(char.IsHighSurrogate(value[length - 1]) ? length - 1 : length)];

    private static WatchRoomParticipant? FindViewer(WatchRoom room, string? participantKey)
    {
        if (!WatchlistShareTokenParser.IsValidPublicToken(participantKey))
        {
            return null;
        }

        var keyHash = PasswordResetTokenHasher.HashToken(participantKey!.Trim());
        return room.Participants.FirstOrDefault(p => p.KeyHash == keyHash);
    }

    private static string Signature(IEnumerable<WatchRoomParticipant> participants) =>
        string.Join(';', participants
            .OrderBy(p => p.Slot)
            .Select(p => $"{p.Id:N}:{string.Join(',', p.ProviderIds)}"));

    private static void EnsureEnoughParticipants(WatchRoom room)
    {
        if (room.Participants.Count < WatchRoomRules.MinParticipantsToStart)
        {
            throw new ConflictException("At least two people are needed to start.", "watch_room_needs_participants");
        }
    }

    private static void EnsureLobby(WatchRoom room)
    {
        if (room.Status != WatchRoomStatus.Lobby)
        {
            throw new ConflictException("Voting has already started.", "watch_room_started");
        }
    }

    private static string HashKey(string? participantKey) =>
        WatchlistShareTokenParser.IsValidPublicToken(participantKey)
            ? PasswordResetTokenHasher.HashToken(participantKey!.Trim())
            : throw new ValidationException("A valid participant key is required.");

    private static string NormalizeRegion(string? region)
    {
        var validation = AdvancedDiscoverValidator.ValidateWatchRegion(region, required: true);
        return validation.IsValid
            ? WatchProviderRegionValidator.Normalize(region!)
            : throw new ValidationException(validation.ErrorMessage!);
    }

    private async Task<string?> ResolveNameAsync(string? requested, Guid? userId, CancellationToken cancellationToken)
    {
        var name = WatchRoomRules.SanitizeDisplayName(requested);
        if (name is not null || userId is null)
        {
            return name;
        }

        var user = await dbContext.Users.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        return user is null
            ? null
            : WatchRoomRules.SanitizeDisplayName(WatchlistShareDisplayName.ResolvePublicDisplayName(user));
    }

    /// <summary>Null means "not sent": a signed-in user then brings their saved platforms.</summary>
    private async Task<List<int>> ResolveProviderIdsAsync(
        IReadOnlyList<int>? requested,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (requested is null)
        {
            if (userId is null)
            {
                return [];
            }

            var saved = await dbContext.UserWatchPlatformPreferences.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
            return saved?.ProviderIds.ToList() ?? [];
        }

        var validation = AdvancedDiscoverValidator.ValidateWatchProviderIds(requested);
        return validation.IsValid
            ? requested.Distinct().Order().ToList()
            : throw new ValidationException(validation.ErrorMessage!);
    }

    private Task<int> LockRoomAsync(Guid roomId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM watch_rooms WHERE "Id" = {roomId} FOR UPDATE""", cancellationToken);

    private IQueryable<WatchRoom> RoomGraph() =>
        dbContext.WatchRooms
            .AsNoTracking()
            .AsSplitQuery()
            .Include(room => room.Participants)
            .ThenInclude(participant => participant.Votes)
            .Include(room => room.Candidates);

    private async Task<WatchRoom> LoadByTokenAsync(string inviteToken, CancellationToken cancellationToken)
    {
        if (!WatchlistShareTokenParser.IsValidPublicToken(inviteToken))
        {
            throw new NotFoundException(NotFoundMessage);
        }

        var tokenHash = PasswordResetTokenHasher.HashToken(inviteToken.Trim());
        var now = DateTime.UtcNow;
        return await RoomGraph().FirstOrDefaultAsync(
                room => room.InviteTokenHash == tokenHash && room.ExpiresAtUtc > now, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
    }

    private async Task<WatchRoom> LoadByIdAsync(Guid roomId, CancellationToken cancellationToken) =>
        await RoomGraph().FirstOrDefaultAsync(room => room.Id == roomId, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);

    private async Task<WatchRoom> LoadHostedAsync(Guid roomId, Guid userId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await RoomGraph().FirstOrDefaultAsync(
                room => room.Id == roomId && room.HostUserId == userId && room.ExpiresAtUtc > now,
                cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);
    }

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }
}
