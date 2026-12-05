namespace MovieApp.Application.Services.DailyGuess;

public interface IDailyPuzzleImageService
{
    /// <summary>
    /// A scene from the film, degraded on the server so that no clear copy ever reaches the player's device.
    /// Returns a data URI, or null when the picture cannot be produced.
    /// </summary>
    /// <param name="level">1 is the hardest to read; higher levels show more.</param>
    Task<string?> GetObscuredSceneAsync(
        Guid movieId,
        string backdropPath,
        int level,
        CancellationToken cancellationToken = default);
}
