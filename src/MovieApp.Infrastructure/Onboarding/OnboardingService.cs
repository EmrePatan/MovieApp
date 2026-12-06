using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Onboarding;
using MovieApp.Application.Exceptions;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.Onboarding;

public sealed class OnboardingService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser) : IOnboardingService
{
    /// <summary>Accounts older than this never get the flow, even if it was never finished.</summary>
    public static readonly TimeSpan MaxAccountAge = TimeSpan.FromDays(7);

    public async Task<OnboardingStateResult> GetAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        return await BuildStateAsync(userId, DateTime.UtcNow, cancellationToken);
    }

    public async Task<OnboardingStateResult> StartAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;

        // A single conditional update keeps the first time when two starts race.
        await dbContext.Users
            .Where(user => user.Id == userId && user.OnboardingStartedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.OnboardingStartedAtUtc, now),
                cancellationToken);

        return await BuildStateAsync(userId, now, cancellationToken);
    }

    public async Task<OnboardingStateResult> FinishAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var now = DateTime.UtcNow;

        await dbContext.Users
            .Where(user => user.Id == userId && user.OnboardingFinishedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.OnboardingFinishedAtUtc, now),
                cancellationToken);

        return await BuildStateAsync(userId, now, cancellationToken);
    }

    private async Task<OnboardingStateResult> BuildStateAsync(
        Guid userId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new
            {
                item.CreatedAt,
                item.OnboardingStartedAtUtc,
                item.OnboardingFinishedAtUtc,
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new AuthenticationException("Authentication is required.");

        var eligible = user.OnboardingFinishedAtUtc is null
            && nowUtc - user.CreatedAt <= MaxAccountAge
            // A flow left half-way comes back even after the user rated a few titles in it.
            && (user.OnboardingStartedAtUtc is not null
                || await IsLibraryEmptyAsync(userId, cancellationToken));

        return new OnboardingStateResult(eligible, user.OnboardingStartedAtUtc, user.OnboardingFinishedAtUtc);
    }

    private async Task<bool> IsLibraryEmptyAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await dbContext.Ratings.AnyAsync(item => item.UserId == userId, cancellationToken)
            || await dbContext.WatchedMovies.AnyAsync(item => item.UserId == userId, cancellationToken)
            || await dbContext.WatchedEpisodes.AnyAsync(item => item.UserId == userId, cancellationToken)
            || await dbContext.Favorites.AnyAsync(item => item.UserId == userId, cancellationToken)
            || await dbContext.WatchlistItems.AnyAsync(item => item.Watchlist.UserId == userId, cancellationToken))
        {
            return false;
        }

        // An import started elsewhere will fill the library soon.
        return !await dbContext.LibraryImportJobs.AnyAsync(item => item.UserId == userId, cancellationToken);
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
