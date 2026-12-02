namespace MovieApp.Application.Services.DailyGuess;

public interface IDailyGuessService
{
    Task<DailyGuessState> GetStateAsync(
        string? dateText,
        string? playerKey,
        CancellationToken cancellationToken = default);

    Task<DailyGuessState> GuessAsync(
        string? dateText,
        string? playerKey,
        Guid? movieId,
        CancellationToken cancellationToken = default);

    Task<DailyGuessState> SkipAsync(
        string? dateText,
        string? playerKey,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DailyGuessSearchItem>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default);
}
