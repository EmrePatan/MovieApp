namespace MovieApp.Application.Services.AwardLeague;

public sealed record AwardPickPostShared(Guid ActivityId);

/// <summary>Shares my award predictions to the social feed. Only ever called on the member's own request.</summary>
public interface IAwardPickPostService
{
    /// <summary>
    /// Creates my post for this event, or refreshes it with my current picks. One post per member per
    /// event; sharing again after deleting brings it back. Conflict without a single pick.
    /// </summary>
    Task<AwardPickPostShared> ShareAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>Takes my post down. Not found for anyone else's.</summary>
    Task DeleteAsync(Guid activityId, CancellationToken cancellationToken = default);
}
