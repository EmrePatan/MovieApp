namespace MovieApp.Application.Exceptions;

/// <summary>No film qualifies for the requested day yet, for example on a catalog that is still empty.</summary>
public sealed class DailyPuzzleUnavailableException(string message) : Exception(message);
