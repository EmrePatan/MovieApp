using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Configuration;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.SyntheticSocial;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticSocialBootstrapServiceTests
{
    [Fact]
    public async Task EnsureBootstrapAsync_CreatesBotsPersonasAndFollows_Idempotent()
    {
        await using var context = CreateContext();
        var options = Options.Create(new SyntheticSocialOptions
        {
            ActiveBotTarget = 5,
            LurkerBotTarget = 8,
        });
        var service = new SyntheticSocialBootstrapService(
            context,
            new StubPasswordHasher(),
            options,
            NullLogger<SyntheticSocialBootstrapService>.Instance);

        var first = await service.EnsureBootstrapAsync();
        var second = await service.EnsureBootstrapAsync();

        Assert.Equal(5, first.ActiveBots);
        Assert.Equal(8, first.LurkerBots);
        Assert.True(first.FollowEdgesCreated > 0);

        Assert.Equal(5, second.ActiveBots);
        Assert.Equal(8, second.LurkerBots);
        Assert.Equal(0, second.FollowEdgesCreated);

        Assert.Equal(13, await context.Users.CountAsync(u => u.IsBot));
        Assert.Equal(13, await context.SyntheticSocialPersonas.CountAsync());
        Assert.True(await context.UserFollows.AnyAsync());
    }

    [Fact]
    public async Task EnsureBootstrapAsync_SecondRun_DoesNotRewriteUnchangedBotProfiles()
    {
        await using var context = CreateContext();
        var service = new SyntheticSocialBootstrapService(
            context,
            new StubPasswordHasher(),
            Options.Create(new SyntheticSocialOptions { ActiveBotTarget = 5, LurkerBotTarget = 8 }),
            NullLogger<SyntheticSocialBootstrapService>.Instance);

        await service.EnsureBootstrapAsync();
        var firstUpdatedAt = await context.Users.AsNoTracking()
            .Where(u => u.IsBot)
            .ToDictionaryAsync(u => u.Id, u => u.UpdatedAt);

        await Task.Delay(20);
        await service.EnsureBootstrapAsync();
        var secondUpdatedAt = await context.Users.AsNoTracking()
            .Where(u => u.IsBot)
            .ToDictionaryAsync(u => u.Id, u => u.UpdatedAt);

        Assert.Equal(firstUpdatedAt, secondUpdatedAt);
    }

    [Fact]
    public async Task EnsureBootstrapAsync_RestoresBotProfileThatDrifted()
    {
        await using var context = CreateContext();
        var service = new SyntheticSocialBootstrapService(
            context,
            new StubPasswordHasher(),
            Options.Create(new SyntheticSocialOptions { ActiveBotTarget = 1, LurkerBotTarget = 0 }),
            NullLogger<SyntheticSocialBootstrapService>.Instance);

        await service.EnsureBootstrapAsync();
        var bot = await context.Users.SingleAsync(u => u.IsBot);
        var expectedDisplayName = bot.DisplayName;
        var expectedBio = bot.Bio;
        bot.UpdateProfile("Drifted Name", "drifted bio", "someone", null, null, null, null, null, null, null, DateTime.UtcNow);
        await context.SaveChangesAsync();

        await service.EnsureBootstrapAsync();

        var restored = await context.Users.AsNoTracking().SingleAsync(u => u.IsBot);
        Assert.Equal(expectedDisplayName, restored.DisplayName);
        Assert.Equal(expectedBio, restored.Bio);
        Assert.Null(restored.SocialX);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"synthetic-bootstrap-{Guid.NewGuid()}")
            .Options;
        return new ApplicationDbContext(options);
    }

    private sealed class StubPasswordHasher : IPasswordHasher
    {
        public string HashPassword(string password) => "hashed-" + password.Length;

        public bool VerifyPassword(string password, string passwordHash) => false;
    }
}
