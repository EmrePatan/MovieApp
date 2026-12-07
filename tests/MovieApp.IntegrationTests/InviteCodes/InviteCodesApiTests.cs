using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.IntegrationTests.Auth;

namespace MovieApp.IntegrationTests.InviteCodes;

public sealed class InviteCodesApiFixture : IAsyncLifetime
{
    internal const string DatabaseName = "movieapp_invite_codes_integration_tests";

    public InviteCodesWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public static async Task ResetAsync()
    {
        await using var context = CreateContext();
        await context.Users.ExecuteDeleteAsync();
        await context.Set<ProductMetricDaily>().ExecuteDeleteAsync();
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

public sealed class InviteCodesWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var connectionString = IntegrationTestDatabase.GetConnectionString(InviteCodesApiFixture.DatabaseName);

        Environment.SetEnvironmentVariable("PostgreSql__ConnectionString", connectionString);
        Environment.SetEnvironmentVariable("Authentication__Jwt__SigningKey", IntegrationTestJwtSettings.SigningKey);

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
    }
}

public sealed class InviteCodesApiTests(InviteCodesApiFixture fixture) : IClassFixture<InviteCodesApiFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string BrowserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Safari/604.1";

    [Fact]
    public async Task ProfileCodeIsStableAndGivesTheInviterToTheNewMemberOnceOnly()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (inviter, inviterId) = await MemberAsync("Ayse");
        var (friend, _) = await MemberAsync("Can");

        var first = await CreateAsync(inviter, "profile", null);
        var second = await CreateAsync(inviter, "profile", null);
        Assert.Equal(first.Code, second.Code);
        Assert.Equal(8, first.Code.Length);

        var preview = await ReadAsync<Preview>(await Anonymous().GetAsync($"/api/public/invite-codes/{Dashed(first.Code)}"));
        Assert.Equal("profile", preview.Kind);
        Assert.Equal("Ayse", preview.InviterDisplayName);
        Assert.Null(preview.RoomToken);

        var claimed = await ReadAsync<Claimed>(await friend.PostAsync($"/api/invite-codes/{first.Code}/claim", null));
        Assert.Equal(inviterId.ToString("D"), claimed.Target);
        Assert.True(claimed.IsFirstClaim);

        var again = await ReadAsync<Claimed>(await friend.PostAsync($"/api/invite-codes/{first.Code}/claim", null));
        Assert.False(again.IsFirstClaim);

        var own = await ReadAsync<Claimed>(await inviter.PostAsync($"/api/invite-codes/{first.Code}/claim", null));
        Assert.False(own.IsFirstClaim);

        Assert.Equal(1, await MetricAsync("invite_joined_profile"));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await context.InviteCodeClaims.CountAsync());
    }

    [Fact]
    public async Task UnknownMalformedAndExpiredCodesAreNotFound()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (inviter, _) = await MemberAsync("Ayse");
        var (friend, _) = await MemberAsync("Can");

        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync("/api/public/invite-codes/ABCD2345")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync("/api/public/invite-codes/short")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await friend.PostAsync("/api/invite-codes/ABCD2345/claim", null)).StatusCode);

        var created = await CreateAsync(inviter, "profile", null);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.InviteCodes
                .Where(code => code.Code == created.Code)
                .ExecuteUpdateAsync(set => set.SetProperty(code => code.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(-1)));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/api/public/invite-codes/{created.Code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await friend.PostAsync($"/api/invite-codes/{created.Code}/claim", null)).StatusCode);
    }

    [Fact]
    public async Task OnlyTheHostMayMakeARoomCodeAndThePreviewCarriesTheRoomToken()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (host, _) = await MemberAsync("Host");
        var (other, _) = await MemberAsync("Other");
        var token = await CreateRoomAsync(host);

        Assert.Equal(HttpStatusCode.NotFound, (await PostCodeAsync(other, "room", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostCodeAsync(host, "room", new string('a', 40))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCodeAsync(host, "room", null)).StatusCode);

        var created = await CreateAsync(host, "room", token);
        var preview = await ReadAsync<Preview>(await Anonymous().GetAsync($"/api/public/invite-codes/{created.Code}"));
        Assert.Equal(token, preview.RoomToken);

        var claimed = await ReadAsync<Claimed>(await other.PostAsync($"/api/invite-codes/{created.Code}/claim", null));
        Assert.Equal(token, claimed.Target);
    }

    [Fact]
    public async Task WatchlistCodeAddsAnActiveMemberWithoutFollowingAndOnlyTheOwnerMakesIt()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (owner, ownerId) = await MemberAsync("Owner");
        var (friend, friendId) = await MemberAsync("Friend");
        var listId = await CreateWatchlistAsync(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await PostCodeAsync(friend, "watchlist", listId.ToString("D"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCodeAsync(owner, "watchlist", "not-a-guid")).StatusCode);

        var created = await CreateAsync(owner, "watchlist", listId.ToString("D"));
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => friend.PostAsync($"/api/invite-codes/{created.Code}/claim", null)));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var member = await context.WatchlistMembers.SingleAsync(row => row.WatchlistId == listId);
        Assert.Equal(friendId, member.UserId);
        Assert.Equal(ownerId, member.InvitedByUserId);
        Assert.Equal(WatchlistMemberStatus.Active, member.Status);
        Assert.False(await context.UserFollows.AnyAsync());
        Assert.Equal(1, await MetricAsync("invite_joined_watchlist"));
    }

    [Fact]
    public async Task WatchlistCodeRespectsThePeopleCap()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (owner, _) = await MemberAsync("Owner");
        var listId = await CreateWatchlistAsync(owner);
        var created = await CreateAsync(owner, "watchlist", listId.ToString("D"));

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < WatchlistMember.MaxPeoplePerList + 1; i++)
        {
            var (joiner, _) = await MemberAsync($"Joiner{i}");
            statuses.Add((await joiner.PostAsync($"/api/invite-codes/{created.Code}/claim", null)).StatusCode);
        }

        Assert.Equal(WatchlistMember.MaxPeoplePerList - 1, statuses.Count(status => status == HttpStatusCode.OK));
        Assert.Equal(2, statuses.Count(status => status == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task LandingPageShowsTheCodeAndCountsPeopleButNotLinkPreviewBots()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (inviter, _) = await MemberAsync("Ayse");
        var created = await CreateAsync(inviter, "profile", null);

        var bot = await GetPageAsync($"/join/{created.Code}", "WhatsApp/2.23.20");
        Assert.Equal(HttpStatusCode.OK, bot.StatusCode);
        Assert.Equal(0, await MetricAsync("invite_opened_profile"));

        var page = await GetPageAsync($"/join/{Dashed(created.Code).ToLowerInvariant()}", BrowserAgent);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains($"{created.Code[..4]}-{created.Code[4..]}", html, StringComparison.Ordinal);
        Assert.Contains("Ayse", html, StringComparison.Ordinal);
        Assert.DoesNotContain("@example.com", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-store", page.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(1, await MetricAsync("invite_opened_profile"));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await context.InviteCodes.Where(code => code.Code == created.Code).Select(code => code.OpenedCount).SingleAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await GetPageAsync("/join/ZZZZZZZZ", BrowserAgent)).StatusCode);
    }

    [Fact]
    public async Task RoomPageShowsItsCodeOnlyForTheMatchingRoom()
    {
        await InviteCodesApiFixture.ResetAsync();
        var (host, _) = await MemberAsync("Host");
        var token = await CreateRoomAsync(host);
        var otherToken = await CreateRoomAsync((await MemberAsync("Else")).Client);
        var created = await CreateAsync(host, "room", token);

        var own = await (await GetPageAsync($"/watch/{token}?c={created.Code}", BrowserAgent)).Content.ReadAsStringAsync();
        var foreign = await (await GetPageAsync($"/watch/{otherToken}?c={created.Code}", BrowserAgent)).Content.ReadAsStringAsync();

        Assert.Contains("invite-code", own, StringComparison.Ordinal);
        Assert.Contains(created.Code[..4], own, StringComparison.Ordinal);
        Assert.DoesNotContain(created.Code[..4] + "-", foreign, StringComparison.Ordinal);

        // A code of another kind in ?c= must not be counted as opened.
        var profileCode = await CreateAsync(host, "profile", null);
        await GetPageAsync($"/watch/{token}?c={profileCode.Code}", BrowserAgent);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await context.InviteCodes.Where(code => code.Code == profileCode.Code).Select(code => code.OpenedCount).SingleAsync());
        Assert.Equal(1, await context.InviteCodes.Where(code => code.Code == created.Code).Select(code => code.OpenedCount).SingleAsync());
    }

    [Fact]
    public void CodesUseOnlyUnambiguousLettersAndNormalizeTypedInput()
    {
        for (var i = 0; i < 200; i++)
        {
            Assert.True(InviteCode.TryNormalize(InviteCode.Generate(), out _));
        }

        Assert.True(InviteCode.TryNormalize(" abcd-2345 ", out var normalized));
        Assert.Equal("ABCD2345", normalized);
        Assert.False(InviteCode.TryNormalize("ABCD-234O", out _));
        Assert.False(InviteCode.TryNormalize("ABCD2345X", out _));
        Assert.False(InviteCode.TryNormalize(null, out _));
    }

    private async Task<(HttpClient Client, Guid UserId)> MemberAsync(string name)
    {
        var client = fixture.Factory.CreateClient();
        var accessToken = await AuthIntegrationHelpers.RegisterVerifyAndGetAccessTokenAsync(
            client, fixture.Factory.Services, $"invite-{Guid.NewGuid():N}@example.com", name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = await context.Users.Where(user => user.DisplayName == name).OrderByDescending(user => user.CreatedAt)
            .Select(user => user.Id).FirstAsync();
        return (client, userId);
    }

    private HttpClient Anonymous() => fixture.Factory.CreateClient();

    private async Task<HttpResponseMessage> GetPageAsync(string path, string userAgent)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        request.Headers.TryAddWithoutValidation("Accept-Language", "en");
        return await Anonymous().SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostCodeAsync(HttpClient client, string kind, string? target) =>
        client.PostAsJsonAsync("/api/invite-codes", new { kind, target });

    private static async Task<Created> CreateAsync(HttpClient client, string kind, string? target) =>
        await ReadAsync<Created>(await PostCodeAsync(client, kind, target));

    private static string Dashed(string code) => $"{code[..4]}-{code[4..]}";

    private static async Task<string> CreateRoomAsync(HttpClient host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/watch-rooms")
        {
            Content = JsonContent.Create(new { region = "tr" }),
        };
        request.Headers.Add("X-Watch-Participant", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var created = await ReadAsync<RoomCreated>(await host.SendAsync(request));
        return created.InviteToken;
    }

    private static async Task<Guid> CreateWatchlistAsync(HttpClient owner)
    {
        var response = await owner.PostAsJsonAsync("/api/watchlists", new { name = "Friday night" });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<long> MetricAsync(string name)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.Set<ProductMetricDaily>().Where(row => row.MetricName == name).SumAsync(row => row.Count);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private sealed record Created(string Code, string Kind, DateTime ExpiresAtUtc);

    private sealed record Preview(string Code, string Kind, string? InviterDisplayName, DateTime ExpiresAtUtc, string? RoomToken);

    private sealed record Claimed(string Kind, string Target, bool IsFirstClaim);

    private sealed record RoomCreated(Guid RoomId, string InviteToken);
}
