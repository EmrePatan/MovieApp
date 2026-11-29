using MovieApp.Application.Models.MediaConnections;

namespace MovieApp.Application.Services.MediaConnections;

public interface IMediaConnectionService
{
    Task<IReadOnlyList<MediaConnectionSummaryResult>> ListAsync(CancellationToken cancellationToken = default);

    Task<MediaConnectionCredentialsResult> ConnectAsync(
        string provider,
        CancellationToken cancellationToken = default);

    Task<MediaConnectionCredentialsResult> RotateAsync(
        string provider,
        CancellationToken cancellationToken = default);

    Task DisconnectAsync(string provider, CancellationToken cancellationToken = default);
}
