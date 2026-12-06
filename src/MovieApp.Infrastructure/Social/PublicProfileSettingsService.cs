using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Exceptions;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Social;

public sealed class PublicProfileSettingsService(ApplicationDbContext dbContext, ICurrentUser currentUser)
    : IPublicProfileSettingsService
{
    public async Task<PublicProfileSettingsResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var settings = await dbContext.UserPrivacySettings.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        return settings is null
            ? new PublicProfileSettingsResult(false, null, [], false)
            : ToResult(settings);
    }

    public async Task<PublicProfileSettingsResult> UpdateAsync(
        UpdatePublicProfileSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var settings = await dbContext.UserPrivacySettings.FirstOrDefaultAsync(
            item => item.UserId == userId, cancellationToken);
        if (settings is null)
        {
            settings = UserPrivacySettings.CreateDefault(userId, DateTime.UtcNow);
            dbContext.UserPrivacySettings.Add(settings);
        }

        if (request.Enabled)
        {
            if (settings.IsPrivate)
            {
                throw new ValidationException(
                    "Make your account public before sharing a public profile.",
                    "public_profile_account_private");
            }

            if (!PublicProfileHandle.TryNormalize(request.Handle, out var handle))
            {
                throw new ValidationException(
                    $"Handle must be {PublicProfileHandle.MinLength}-{PublicProfileHandle.MaxLength} characters: letters, digits or underscore.",
                    "public_profile_invalid_handle");
            }

            // A member who already holds a handle keeps it, so saving shelves never locks them out.
            if (PublicProfileHandle.IsReserved(handle) && settings.PublicHandle != handle)
            {
                throw new ValidationException(
                    "That handle is reserved. Please choose another.",
                    "public_profile_handle_reserved");
            }

            var shelves = PublicProfileShelfNames.Parse(request.Shelves);
            var taken = await dbContext.UserPrivacySettings.AsNoTracking().AnyAsync(
                item => item.PublicHandle == handle && item.UserId != userId, cancellationToken);
            if (taken)
            {
                throw new ConflictException("That handle is already taken.", "public_profile_handle_taken");
            }

            settings.EnablePublicProfile(handle, shelves, DateTime.UtcNow);
        }
        else
        {
            settings.DisablePublicProfile(DateTime.UtcNow);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbUpdateExceptionExtensions.IsUniqueConstraintViolation(exception))
        {
            // Two members racing for the same handle: the unique index decides.
            throw new ConflictException("That handle is already taken.", "public_profile_handle_taken");
        }

        return ToResult(settings);
    }

    private Guid RequireUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new AuthenticationException("Authentication is required.");
        }

        return userId;
    }

    private static PublicProfileSettingsResult ToResult(UserPrivacySettings settings) =>
        new(
            settings.PublicProfileEnabled && !settings.IsPrivate,
            settings.PublicHandle,
            PublicProfileShelfNames.ToNames(settings.PublicShelfMask),
            settings.IsPrivate);
}
