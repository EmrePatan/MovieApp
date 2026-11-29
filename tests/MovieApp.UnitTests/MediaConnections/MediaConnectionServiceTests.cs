using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Services.MediaConnections;
using MovieApp.Domain.Entities;
using MovieApp.Domain.MediaConnections;

namespace MovieApp.UnitTests.MediaConnections;

public sealed class MediaConnectionServiceTests
{
    private static readonly Guid UserId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public async Task ConnectAsync_CreatesActivePlexConnectionWithToken()
    {
        var repo = new FakeRepo();
        var service = CreateService(repo);

        var result = await service.ConnectAsync(MediaConnectionProviders.Plex);

        Assert.Equal(MediaConnectionProviders.Plex, result.Provider);
        Assert.False(string.IsNullOrWhiteSpace(result.WebhookToken));
        Assert.Contains(result.WebhookToken, result.WebhookPath, StringComparison.Ordinal);
        Assert.StartsWith("/api/webhooks/plex/", result.WebhookPath, StringComparison.Ordinal);
        Assert.Single(repo.Items);
        Assert.True(repo.Items[0].IsActive);
        Assert.Equal(PasswordResetTokenHasher.HashToken(result.WebhookToken), repo.Items[0].WebhookTokenHash);
    }

    [Fact]
    public async Task RotateAsync_InvalidatesPreviousToken()
    {
        var repo = new FakeRepo();
        var service = CreateService(repo);

        var first = await service.ConnectAsync(MediaConnectionProviders.Plex);
        var second = await service.RotateAsync(MediaConnectionProviders.Plex);

        Assert.NotEqual(first.WebhookToken, second.WebhookToken);
        Assert.Single(repo.Items);
        Assert.Equal(PasswordResetTokenHasher.HashToken(second.WebhookToken), repo.Items[0].WebhookTokenHash);
        Assert.NotEqual(PasswordResetTokenHasher.HashToken(first.WebhookToken), repo.Items[0].WebhookTokenHash);
    }

    [Fact]
    public async Task DisconnectAsync_DeactivatesConnection()
    {
        var repo = new FakeRepo();
        var service = CreateService(repo);

        await service.ConnectAsync(MediaConnectionProviders.Plex);
        await service.DisconnectAsync(MediaConnectionProviders.Plex);

        Assert.False(repo.Items[0].IsActive);
        Assert.Empty(await service.ListAsync());
    }

    [Fact]
    public async Task RotateAsync_WhenDisconnected_ThrowsNotFound()
    {
        var repo = new FakeRepo();
        var service = CreateService(repo);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.RotateAsync(MediaConnectionProviders.Plex));
    }

    private static MediaConnectionService CreateService(FakeRepo repo) =>
        new(new FakeCurrentUser(UserId), repo);

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }

    private sealed class FakeRepo : IMediaConnectionRepository
    {
        public List<MediaConnection> Items { get; } = [];

        public Task<MediaConnection?> GetByUserAndProviderAsync(
            Guid userId,
            string provider,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(item =>
                item.UserId == userId && item.Provider == provider));

        public Task<MediaConnection?> GetActiveByTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(item =>
                item.IsActive && item.WebhookTokenHash == tokenHash));

        public Task<IReadOnlyList<MediaConnection>> ListByUserIdAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaConnection>>(
                Items.Where(item => item.UserId == userId && item.IsActive).ToList());

        public Task<MediaConnection> AddAsync(
            MediaConnection connection,
            CancellationToken cancellationToken = default)
        {
            Items.Add(connection);
            return Task.FromResult(connection);
        }

        public Task UpdateAsync(MediaConnection connection, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
