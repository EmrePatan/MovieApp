using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Repositories;

public sealed class MediaConnectionRepository(ApplicationDbContext dbContext) : IMediaConnectionRepository
{
    public async Task<MediaConnection?> GetByUserAndProviderAsync(
        Guid userId,
        string provider,
        CancellationToken cancellationToken = default) =>
        await dbContext.MediaConnections
            .FirstOrDefaultAsync(
                connection => connection.UserId == userId && connection.Provider == provider,
                cancellationToken);

    public async Task<MediaConnection?> GetActiveByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default) =>
        await dbContext.MediaConnections
            .AsNoTracking()
            .FirstOrDefaultAsync(
                connection => connection.IsActive && connection.WebhookTokenHash == tokenHash,
                cancellationToken);

    public async Task<IReadOnlyList<MediaConnection>> ListByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await dbContext.MediaConnections
            .AsNoTracking()
            .Where(connection => connection.UserId == userId && connection.IsActive)
            .OrderBy(connection => connection.Provider)
            .ToListAsync(cancellationToken);

    public async Task<MediaConnection> AddAsync(
        MediaConnection connection,
        CancellationToken cancellationToken = default)
    {
        dbContext.MediaConnections.Add(connection);
        await dbContext.SaveChangesAsync(cancellationToken);
        return connection;
    }

    public async Task UpdateAsync(MediaConnection connection, CancellationToken cancellationToken = default)
    {
        dbContext.MediaConnections.Update(connection);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
