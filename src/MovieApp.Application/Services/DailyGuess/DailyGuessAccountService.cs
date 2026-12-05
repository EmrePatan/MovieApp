using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;

namespace MovieApp.Application.Services.DailyGuess;

public interface IDailyGuessAccountService
{
    /// <summary>
    /// Counts the player's earlier anonymous results toward the signed-in account. Safe to repeat: rows
    /// already claimed are never moved. Returns how many rows were newly claimed.
    /// </summary>
    Task<int> LinkAsync(string? playerKey, CancellationToken cancellationToken = default);

    Task<DailyGuessPlayerStats> GetStatsAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class DailyGuessAccountService(
    IDailyPuzzleRepository repository,
    ICurrentUser currentUser,
    IUserAnalyticsCacheInvalidator analyticsCacheInvalidator,
    TimeProvider timeProvider) : IDailyGuessAccountService
{
    public async Task<int> LinkAsync(string? playerKey, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserGuard.RequireUserId(currentUser);
        if (!DailyGuessRules.IsValidPlayerKey(playerKey))
        {
            throw new ValidationException("A valid player key is required.", DailyGuessErrorCodes.InvalidPlayerKey);
        }

        var linked = await repository.LinkAttemptsToUserAsync(
            DailyGuessRules.HashPlayerKey(playerKey!),
            userId,
            cancellationToken);

        if (linked > 0)
        {
            // Achievements and streaks are cached with the insights; new wins must show up now.
            await analyticsCacheInvalidator.InvalidateForUserAsync(userId, cancellationToken);
        }

        return linked;
    }

    public async Task<DailyGuessPlayerStats> GetStatsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var won = await repository.GetWonDatesAsync(userId, cancellationToken);
        return DailyGuessStreaks.Calculate(won, DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime));
    }
}
