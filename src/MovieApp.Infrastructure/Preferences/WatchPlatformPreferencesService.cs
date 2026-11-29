using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Preferences;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Validation;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Preferences;

public sealed class WatchPlatformPreferencesService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser) : IWatchPlatformPreferencesService
{
    public async Task<WatchPlatformPreferencesResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var preference = await dbContext.UserWatchPlatformPreferences.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        return new WatchPlatformPreferencesResult(preference?.ProviderIds ?? [], preference?.Region);
    }

    public async Task<WatchPlatformPreferencesResult> UpdateAsync(
        IReadOnlyList<int> providerIds,
        string? region = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();

        // Same limits as the discover filter, so a saved selection can always be used there.
        var validation = AdvancedDiscoverValidator.ValidateWatchProviderIds(providerIds);
        if (!validation.IsValid)
        {
            throw new ValidationException(validation.ErrorMessage!);
        }

        var normalizedRegion = region?.Trim().ToUpperInvariant();
        if (normalizedRegion is not null
            && (normalizedRegion.Length != 2 || !normalizedRegion.All(char.IsAsciiLetterUpper)))
        {
            throw new ValidationException("Region must be a two-letter country code.");
        }

        var preference = await dbContext.UserWatchPlatformPreferences
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (preference is null)
        {
            preference = new UserWatchPlatformPreference { UserId = userId };
            dbContext.UserWatchPlatformPreferences.Add(preference);
        }

        preference.ProviderIds = providerIds.Order().ToList();
        // Older app versions do not send a region; they must not erase a stored one.
        preference.Region = normalizedRegion ?? preference.Region;
        preference.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new WatchPlatformPreferencesResult(preference.ProviderIds, preference.Region);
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
