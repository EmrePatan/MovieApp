namespace MovieApp.Application.Services.DailyGuess;

/// <summary>Stable error codes a client can branch on (the ProblemDetails <c>code</c> extension).</summary>
public static class DailyGuessErrorCodes
{
    public const string InvalidPlayerKey = "DAILY_GUESS_INVALID_PLAYER_KEY";
    public const string InvalidDate = "DAILY_GUESS_INVALID_DATE";
    public const string DateNotPlayable = "DAILY_GUESS_DATE_NOT_PLAYABLE";
    public const string UnknownMovie = "DAILY_GUESS_UNKNOWN_MOVIE";
    public const string DuplicateGuess = "DAILY_GUESS_DUPLICATE_GUESS";
}
