using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.ProductMetrics;
using MovieApp.Application.Services.InviteCodes;
using MovieApp.Application.Services.ProductMetrics;
using MovieApp.Application.Services.Social;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Social;
using MovieApp.Application.Abstractions.Social;

namespace MovieApp.Infrastructure.InviteCodes;

public sealed partial class InviteCodeService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    ISocialPushNotifier pushNotifier,
    IIncrementProductMetricService metrics,
    ILogger<InviteCodeService> logger) : IInviteCodeService
{
    /// <summary>A list invite is a standing offer to join, so it lapses sooner than a "follow me".</summary>
    public static readonly TimeSpan WatchlistLifetime = TimeSpan.FromDays(14);

    public static readonly TimeSpan ProfileLifetime = TimeSpan.FromDays(60);

    private const int MaxCodeAttempts = 5;

    private const string NotFoundMessage = "Invite code not found.";

    public async Task<InviteCodeCreated> CreateAsync(
        InviteCodeKind kind,
        string? target,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;
        var (resolvedTarget, expiresAt) = await ResolveTargetAsync(userId, kind, target, now, cancellationToken);

        var existing = await dbContext.InviteCodes.AsNoTracking()
            .Where(code => code.InviterUserId == userId
                && code.Kind == kind
                && code.Target == resolvedTarget
                && code.ExpiresAtUtc > now)
            .OrderByDescending(code => code.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            return new InviteCodeCreated(existing.Code, InviteCodeKinds.ToWire(kind), existing.ExpiresAtUtc);
        }

        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var entity = new InviteCode
            {
                Id = Guid.NewGuid(),
                Code = InviteCode.Generate(),
                Kind = kind,
                InviterUserId = userId,
                Target = resolvedTarget,
                CreatedAtUtc = now,
                ExpiresAtUtc = expiresAt,
            };
            dbContext.InviteCodes.Add(entity);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return new InviteCodeCreated(entity.Code, InviteCodeKinds.ToWire(kind), expiresAt);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
            {
                // Same code twice: draw another one.
                dbContext.Entry(entity).State = EntityState.Detached;
            }
        }

        throw new ConflictException("Could not create an invite code. Try again.", "InviteCodeUnavailable");
    }

    public async Task<InviteCodePreview?> PreviewAsync(string rawCode, CancellationToken cancellationToken = default)
    {
        var row = await FindLiveAsync(rawCode, cancellationToken);
        return row is null ? null : ToPreview(row);
    }

    public async Task<InviteCodePreview?> RecordOpenedAsync(string rawCode, CancellationToken cancellationToken = default)
    {
        var row = await FindLiveAsync(rawCode, cancellationToken);
        if (row is null)
        {
            return null;
        }

        await dbContext.InviteCodes
            .Where(code => code.Id == row.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(code => code.OpenedCount, code => code.OpenedCount + 1), cancellationToken);
        await CountAsync(ProductMetricNames.Invite("opened", InviteCodeKinds.ToWire(row.Kind)), cancellationToken);
        return ToPreview(row);
    }

    public async Task<InviteCodeClaimed> ClaimAsync(string rawCode, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var row = await FindLiveAsync(rawCode, cancellationToken) ?? throw new NotFoundException(NotFoundMessage);
        var wire = InviteCodeKinds.ToWire(row.Kind);

        if (row.InviterUserId == userId)
        {
            return new InviteCodeClaimed(wire, row.Target, false);
        }

        if (await IsBlockedEitherWayAsync(userId, row.InviterUserId, cancellationToken))
        {
            throw new NotFoundException(NotFoundMessage);
        }

        var first = row.Kind == InviteCodeKind.Watchlist
            ? await ClaimWatchlistAsync(row, userId, cancellationToken)
            : await RecordClaimAsync(row.Id, userId, cancellationToken);

        if (first)
        {
            await CountAsync(ProductMetricNames.Invite("joined", wire), cancellationToken);
        }

        return new InviteCodeClaimed(wire, row.Target, first);
    }

    private async Task<(string Target, DateTime ExpiresAtUtc)> ResolveTargetAsync(
        Guid userId,
        InviteCodeKind kind,
        string? target,
        DateTime now,
        CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case InviteCodeKind.Room:
            {
                if (string.IsNullOrWhiteSpace(target) || target.Length > 128)
                {
                    throw new ValidationException("A room invite token is required.");
                }

                var hash = PasswordResetTokenHasher.HashToken(target.Trim());
                var expiresAt = await dbContext.WatchRooms.AsNoTracking()
                    .Where(room => room.InviteTokenHash == hash && room.HostUserId == userId && room.ExpiresAtUtc > now)
                    .Select(room => (DateTime?)room.ExpiresAtUtc)
                    .FirstOrDefaultAsync(cancellationToken);
                return expiresAt is null
                    ? throw new NotFoundException("Room not found.")
                    : (target.Trim(), expiresAt.Value);
            }

            case InviteCodeKind.Watchlist:
            {
                if (!Guid.TryParse(target, out var watchlistId) || watchlistId == Guid.Empty)
                {
                    throw new ValidationException("A watchlist id is required.");
                }

                var owned = await dbContext.Watchlists.AsNoTracking()
                    .AnyAsync(list => list.Id == watchlistId && list.UserId == userId, cancellationToken);
                return owned
                    ? (watchlistId.ToString("D"), now + WatchlistLifetime)
                    : throw new NotFoundException("Watchlist not found.");
            }

            case InviteCodeKind.Profile:
                return (userId.ToString("D"), now + ProfileLifetime);

            default:
                throw new ValidationException("Unknown invite kind.");
        }
    }

    private async Task<InviteCodeRow?> FindLiveAsync(string rawCode, CancellationToken cancellationToken)
    {
        if (!InviteCode.TryNormalize(rawCode, out var normalized))
        {
            return null;
        }

        var now = DateTime.UtcNow;
        return await dbContext.InviteCodes.AsNoTracking()
            .Where(code => code.Code == normalized
                && code.ExpiresAtUtc > now
                && code.InviterUser.IsActive
                && !code.InviterUser.IsBot)
            .Select(code => new InviteCodeRow(
                code.Id,
                code.Code,
                code.Kind,
                code.InviterUserId,
                code.Target,
                code.ExpiresAtUtc,
                code.InviterUser.DisplayName))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static InviteCodePreview ToPreview(InviteCodeRow row) => new(
        row.Code,
        InviteCodeKinds.ToWire(row.Kind),
        string.IsNullOrWhiteSpace(row.InviterDisplayName) ? null : row.InviterDisplayName.Trim(),
        row.ExpiresAtUtc,
        row.Kind == InviteCodeKind.Room ? row.Target : null);

    /// <summary>True only for the first claim by this person; a repeat changes nothing.</summary>
    private async Task<bool> RecordClaimAsync(Guid codeId, Guid userId, CancellationToken cancellationToken)
    {
        dbContext.InviteCodeClaims.Add(new InviteCodeClaim
        {
            InviteCodeId = codeId,
            UserId = userId,
            ClaimedAtUtc = DateTime.UtcNow,
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            dbContext.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>
    /// Joins the list as an active member without the "must follow the owner" rule of a direct invite:
    /// the owner chose to hand out this code. Blocks, the people cap and the list lock still apply.
    /// </summary>
    private async Task<bool> ClaimWatchlistAsync(InviteCodeRow row, Guid userId, CancellationToken cancellationToken)
    {
        var watchlistId = Guid.Parse(row.Target);
        SocialNotification? accepted = null;
        var joined = false;

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            accepted = null;
            joined = false;
            dbContext.ChangeTracker.Clear();

            var lockKey = $"watchlist-members:{watchlistId:N}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                ct);

            var ownerId = await dbContext.Watchlists.AsNoTracking()
                .Where(list => list.Id == watchlistId)
                .Select(list => (Guid?)list.UserId)
                .FirstOrDefaultAsync(ct);
            if (ownerId is null || ownerId != row.InviterUserId)
            {
                // Deleted, or the list changed hands: the code no longer vouches for anything.
                throw new NotFoundException(NotFoundMessage);
            }

            var membership = await dbContext.WatchlistMembers
                .FirstOrDefaultAsync(member => member.WatchlistId == watchlistId && member.UserId == userId, ct);
            if (membership?.Status == WatchlistMemberStatus.Active)
            {
                return;
            }

            var activeMemberIds = dbContext.WatchlistMembers
                .Where(member => member.WatchlistId == watchlistId && member.Status == WatchlistMemberStatus.Active)
                .Select(member => member.UserId);
            var blockedWithMember = await dbContext.UserBlocks.AnyAsync(
                block => (block.BlockerId == userId && activeMemberIds.Contains(block.BlockedUserId))
                    || (block.BlockedUserId == userId && activeMemberIds.Contains(block.BlockerId)),
                ct);
            if (blockedWithMember)
            {
                throw new NotFoundException(NotFoundMessage);
            }

            var now = DateTime.UtcNow;
            if (membership is null)
            {
                var people = 1 + await dbContext.WatchlistMembers.CountAsync(member => member.WatchlistId == watchlistId, ct);
                if (people >= WatchlistMember.MaxPeoplePerList)
                {
                    throw new ConflictException(
                        $"A shared list can have at most {WatchlistMember.MaxPeoplePerList} people.",
                        "WatchlistFull");
                }

                membership = WatchlistMember.Invite(watchlistId, userId, ownerId.Value, now);
                dbContext.WatchlistMembers.Add(membership);
            }

            membership.Accept(now);
            // Someone who left and comes back with the same code already has a claim row.
            if (!await dbContext.InviteCodeClaims.AnyAsync(
                    claim => claim.InviteCodeId == row.Id && claim.UserId == userId,
                    ct))
            {
                dbContext.InviteCodeClaims.Add(new InviteCodeClaim
                {
                    InviteCodeId = row.Id,
                    UserId = userId,
                    ClaimedAtUtc = now,
                });
            }

            accepted = SocialNotification.Create(
                ownerId.Value, userId, SocialPushText.WatchlistInviteAccepted, null, null, null, now, watchlistId);
            dbContext.SocialNotifications.Add(accepted);
            await dbContext.SaveChangesAsync(ct);
            joined = true;
        }, cancellationToken);

        if (accepted is not null)
        {
            await pushNotifier.NotifyAsync([accepted], cancellationToken);
        }

        return joined;
    }

    private Task<bool> IsBlockedEitherWayAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken) =>
        dbContext.UserBlocks.AnyAsync(
            block => (block.BlockerId == firstUserId && block.BlockedUserId == secondUserId)
                || (block.BlockerId == secondUserId && block.BlockedUserId == firstUserId),
            cancellationToken);

    /// <summary>A lost counter must never fail the invite itself.</summary>
    private async Task CountAsync(string metricName, CancellationToken cancellationToken)
    {
        try
        {
            await metrics.IncrementAsync(metricName, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMetricFailed(logger, exception, metricName);
        }
    }

    private Guid GetUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }

    private sealed record InviteCodeRow(
        Guid Id,
        string Code,
        InviteCodeKind Kind,
        Guid InviterUserId,
        string Target,
        DateTime ExpiresAtUtc,
        string InviterDisplayName);

    [LoggerMessage(
        EventId = 7441,
        Level = LogLevel.Warning,
        Message = "Invite metric {MetricName} could not be counted")]
    private static partial void LogMetricFailed(ILogger logger, Exception exception, string metricName);
}
