using MovieApp.Application.Models.MediaConnections;

namespace MovieApp.Application.Services.MediaConnections;

public interface IPlexWebhookService
{
    Task<PlexWebhookHandleResult> HandleAsync(
        string rawToken,
        string? payloadJson,
        CancellationToken cancellationToken = default);
}
