using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.MediaConnections;
using MovieApp.Domain.Entities;
using MovieApp.Domain.MediaConnections;

namespace MovieApp.Application.Services.MediaConnections;

public sealed class MediaConnectionService(
    ICurrentUser currentUser,
    IMediaConnectionRepository connectionRepository) : IMediaConnectionService
{
    public async Task<IReadOnlyList<MediaConnectionSummaryResult>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var connections = await connectionRepository.ListByUserIdAsync(userId, cancellationToken);
        return connections
            .Select(connection => new MediaConnectionSummaryResult(
                connection.Provider,
                connection.LinkedAtUtc,
                connection.LastEventAtUtc))
            .ToList();
    }

    public async Task<MediaConnectionCredentialsResult> ConnectAsync(
        string provider,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var normalizedProvider = MediaConnectionProviders.Normalize(provider);
        if (!MediaConnectionProviders.SupportsWebhookScrobble(normalizedProvider))
        {
            throw new ValidationException($"Provider '{normalizedProvider}' does not support webhook scrobble yet.");
        }

        var existing = await connectionRepository.GetByUserAndProviderAsync(
            userId,
            normalizedProvider,
            cancellationToken);

        if (existing is { IsActive: true })
        {
            return await RotateAsync(normalizedProvider, cancellationToken);
        }

        var rawToken = PasswordResetTokenGenerator.GenerateToken();
        var tokenHash = PasswordResetTokenHasher.HashToken(rawToken);
        var utcNow = DateTime.UtcNow;

        if (existing is null)
        {
            await connectionRepository.AddAsync(
                MediaConnection.Create(Guid.NewGuid(), userId, normalizedProvider, tokenHash, utcNow),
                cancellationToken);
        }
        else
        {
            existing.RotateToken(tokenHash, utcNow);
            existing.LinkedAtUtc = utcNow;
            await connectionRepository.UpdateAsync(existing, cancellationToken);
        }

        return new MediaConnectionCredentialsResult(
            normalizedProvider,
            MediaConnectionWebhookPaths.BuildPath(normalizedProvider, rawToken),
            rawToken,
            utcNow);
    }

    public async Task<MediaConnectionCredentialsResult> RotateAsync(
        string provider,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var normalizedProvider = MediaConnectionProviders.Normalize(provider);
        var existing = await connectionRepository.GetByUserAndProviderAsync(
            userId,
            normalizedProvider,
            cancellationToken);

        if (existing is null || !existing.IsActive)
        {
            throw new NotFoundException($"No active {normalizedProvider} connection.");
        }

        var rawToken = PasswordResetTokenGenerator.GenerateToken();
        var utcNow = DateTime.UtcNow;
        existing.RotateToken(PasswordResetTokenHasher.HashToken(rawToken), utcNow);
        await connectionRepository.UpdateAsync(existing, cancellationToken);

        return new MediaConnectionCredentialsResult(
            normalizedProvider,
            MediaConnectionWebhookPaths.BuildPath(normalizedProvider, rawToken),
            rawToken,
            existing.LinkedAtUtc);
    }

    public async Task DisconnectAsync(string provider, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        var normalizedProvider = MediaConnectionProviders.Normalize(provider);
        var existing = await connectionRepository.GetByUserAndProviderAsync(
            userId,
            normalizedProvider,
            cancellationToken);

        if (existing is null || !existing.IsActive)
        {
            return;
        }

        existing.Disconnect(DateTime.UtcNow);
        await connectionRepository.UpdateAsync(existing, cancellationToken);
    }
}
