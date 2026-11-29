using Microsoft.EntityFrameworkCore;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Social;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class BotNotificationGuardTests
{
    [Fact]
    public async Task IsBotActorAsync_ReturnsTrueForBotUser()
    {
        await using var context = CreateContext();
        var botId = Guid.NewGuid();
        context.Users.Add(CreateUser(botId, isBot: true));
        await context.SaveChangesAsync();

        Assert.True(await BotNotificationGuard.IsBotActorAsync(context, botId, CancellationToken.None));
    }

    [Fact]
    public async Task IsBotActorAsync_ReturnsFalseForHumanUser()
    {
        await using var context = CreateContext();
        var humanId = Guid.NewGuid();
        context.Users.Add(CreateUser(humanId, isBot: false));
        await context.SaveChangesAsync();

        Assert.False(await BotNotificationGuard.IsBotActorAsync(context, humanId, CancellationToken.None));
    }

    [Fact]
    public async Task IsBotActorAsync_ReturnsFalseForEmptyGuid()
    {
        await using var context = CreateContext();
        Assert.False(await BotNotificationGuard.IsBotActorAsync(context, Guid.Empty, CancellationToken.None));
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"bot-notify-{Guid.NewGuid()}")
            .Options;
        return new ApplicationDbContext(options);
    }

    private static User CreateUser(Guid id, bool isBot)
    {
        var user = User.Create(id, $"{id:N}@example.com", "hash", "Bot Or Human", DateTime.UtcNow);
        user.IsBot = isBot;
        return user;
    }
}
