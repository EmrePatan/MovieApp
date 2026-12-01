using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Search;
using MovieApp.Application.Services.WatchRooms;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.IntegrationTests.WatchRooms;

public sealed class WatchRoomsApiFixture : IAsyncLifetime
{
    internal const string DatabaseName = "movieapp_watch_rooms_integration_tests";

    public WatchRoomsWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task ResetAsync()
    {
        Factory.Deck.Reset();
        await using var context = CreateContext();
        // Rooms go with their hosts through the cascading keys.
        await context.Users.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        Factory.Dispose();
    }

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString(DatabaseName))
            .Options);
}

/// <summary>
/// The fake catalog has too few films for a deck, so flows use fixed films. Tests that need the real
/// builder switch it back on.
/// </summary>
public sealed class DeckControl
{
    public static readonly IReadOnlyList<Guid> MovieIds =
        Enumerable.Range(1, 6).Select(i => new Guid(i, 0, 0, new byte[8])).ToList();

    public bool UseRealBuilder { get; set; }

    /// <summary>Runs while the deck is being built, outside any room lock.</summary>
    public Func<Task>? WhileBuilding { get; set; }

    public IReadOnlyList<WatchRoomDeckMember> LastMembers { get; set; } = [];

    public void Reset()
    {
        UseRealBuilder = false;
        WhileBuilding = null;
        LastMembers = [];
    }
}

internal sealed class ControlledDeckBuilder(DeckControl control, WatchRoomDeckBuilder real) : IWatchRoomDeckBuilder
{
    public async Task<IReadOnlyList<SearchItem>> BuildAsync(
        string region,
        IReadOnlyList<WatchRoomDeckMember> members,
        string contentLocale,
        CancellationToken cancellationToken = default)
    {
        control.LastMembers = members;
        if (control.WhileBuilding is { } hook)
        {
            await hook();
        }

        if (control.UseRealBuilder)
        {
            return await real.BuildAsync(region, members, contentLocale, cancellationToken);
        }

        return DeckControl.MovieIds
            .Select((id, index) => new SearchItem(
                id, "movie", $"Film {index}", null, "Overview", null, null, null, 7.5m, 1000, 2020))
            .ToList();
    }
}

public sealed class WatchRoomsWebApplicationFactory : WebApplicationFactory<Program>
{
    public DeckControl Deck { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var connectionString = IntegrationTestDatabase.GetConnectionString(WatchRoomsApiFixture.DatabaseName);

        Environment.SetEnvironmentVariable("PostgreSql__ConnectionString", connectionString);
        Environment.SetEnvironmentVariable(
            "Authentication__Jwt__SigningKey",
            IntegrationTestJwtSettings.SigningKey);

        builder.ConfigureAppConfiguration((_, configurationBuilder) =>
        {
            var configuration = IntegrationTestJwtSettings.CreateConfiguration();
            configuration["PostgreSql:ConnectionString"] = connectionString;
            configuration["Redis:ConnectionString"] = string.Empty;
            configuration["Redis:InstanceName"] = "MovieApp:";
            configuration["MovieProviders:Provider"] = "Fake";
            configuration["CatalogShare:PublicWebBaseUrl"] = "https://moviecaveapp.test";
            configuration["CatalogShare:IosTeamId"] = "TEAM123456";
            configurationBuilder.AddInMemoryCollection(configuration);
        });

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Deck);
            services.AddScoped(provider => new WatchRoomDeckBuilder(
                provider.GetRequiredService<IAdvancedDiscoverService>(),
                provider.GetRequiredService<MovieApp.Application.Abstractions.Persistence.IRecommendationRepository>(),
                provider.GetRequiredService<MovieApp.Application.Abstractions.AiRecommendations.IAiTasteProfileDataSource>(),
                provider.GetRequiredService<MovieApp.Application.Services.Localization.ISummaryLocalizationOverlayService>(),
                provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MovieApp.Application.Configuration.RecommendationOptions>>()));
            services.AddScoped<IWatchRoomDeckBuilder, ControlledDeckBuilder>();
        });
    }
}
