using MovieApp.Domain.Entities;

namespace MovieApp.Application.Abstractions.Persistence;

public interface IMediaConnectionRepository
{
    Task<MediaConnection?> GetByUserAndProviderAsync(
        Guid userId,
        string provider,
        CancellationToken cancellationToken = default);

    Task<MediaConnection?> GetActiveByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MediaConnection>> ListByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<MediaConnection> AddAsync(
        MediaConnection connection,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(
        MediaConnection connection,
        CancellationToken cancellationToken = default);
}
