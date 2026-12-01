namespace MovieApp.Application.Abstractions.Social;

/// <summary>What happens to a shared room result after the room itself may be gone.</summary>
public interface ISocialWatchTogetherService
{
    /// <summary>The sharer removes the post. Repeating it succeeds.</summary>
    Task DeletePostAsync(Guid activityId, CancellationToken cancellationToken = default);

    /// <summary>Someone named in the post takes their name out. Repeating it succeeds.</summary>
    Task RemoveMyNameAsync(Guid activityId, CancellationToken cancellationToken = default);
}
