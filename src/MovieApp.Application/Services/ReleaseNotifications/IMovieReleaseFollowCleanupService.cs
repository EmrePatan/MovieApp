namespace MovieApp.Application.Services.ReleaseNotifications;

public interface IMovieReleaseFollowCleanupService
{
    Task CleanupAsync(
        IReadOnlyCollection<(Guid MovieId, string Region)> releases,
        CancellationToken cancellationToken = default);
}
