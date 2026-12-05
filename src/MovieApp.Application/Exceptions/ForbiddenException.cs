namespace MovieApp.Application.Exceptions;

/// <summary>The user can see the resource but may not perform this action on it (HTTP 403).</summary>
public sealed class ForbiddenException(string message) : Exception(message);
