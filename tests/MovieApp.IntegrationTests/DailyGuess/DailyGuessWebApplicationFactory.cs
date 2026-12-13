using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Models.Credits;
using MovieApp.Application.Services.DailyGuess;

namespace MovieApp.IntegrationTests.DailyGuess;

public sealed class DailyGuessWebApplicationFactory : WebApplicationFactory<Program>
{
    internal const string DatabaseName = "movieapp_daily_guess_integration_tests";

    public const int ReadPermitLimit = 25;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        var connectionString = IntegrationTestDatabase.GetConnectionString(DatabaseName);
        Environment.SetEnvironmentVariable("PostgreSql__ConnectionString", connectionString);

        builder.ConfigureAppConfiguration((_, configurationBuilder) =>
        {
            var configuration = IntegrationTestJwtSettings.CreateConfiguration();
            configuration["PostgreSql:ConnectionString"] = connectionString;
            configuration["Redis:ConnectionString"] = string.Empty;
            configuration["Redis:InstanceName"] = "MovieApp:";
            configuration["MovieProviders:Provider"] = "Fake";
            configuration["MovieProviders:Tmdb:ApiKey"] = string.Empty;
            configuration["MovieProviders:Tmdb:ReadAccessToken"] = string.Empty;
            configuration["MovieProviders:Tvdb:ApiKey"] = string.Empty;
            configuration["CatalogShare:PublicWebBaseUrl"] = "https://moviecaveapp.test";
            configuration["CatalogShare:CustomUrlScheme"] = "movieapp";
            configuration["DailyGuess:MinPuzzleVoteCount"] = "1";
            configuration["DailyGuess:MinGuessVoteCount"] = "1";
            configuration["DailyGuess:RateLimit:ReadPermitLimit"] = ReadPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
            configurationBuilder.AddInMemoryCollection(configuration);
        });

        // The real service downloads the film's backdrop from the image CDN. Tests must not leave the machine.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDailyPuzzleImageService>();
            services.AddSingleton<IDailyPuzzleImageService, FakeSceneImageService>();
            services.RemoveAll<ICreditsProvider>();
            services.AddSingleton<ICreditsProvider, FakePuzzleCreditsProvider>();
        });
    }

    // The shared fake only knows one film; every puzzle film here needs a cast and a director.
    private sealed class FakePuzzleCreditsProvider : ICreditsProvider
    {
        private static readonly CreditsResult Credits = new(
            [new CastMemberResult(1, "Actor One", null, null, 0), new CastMemberResult(2, "Actor Two", null, null, 1)],
            [new CrewMemberResult(3, "Director One", "Directing", ["Director"], null)]);

        public Task<CreditsResult> GetMovieCreditsAsync(int tmdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Credits);

        public Task<CreditsResult> GetTvShowCreditsAsync(int tmdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Credits);
    }

    private sealed class FakeSceneImageService : IDailyPuzzleImageService
    {
        public Task<string?> GetObscuredSceneAsync(
            Guid movieId,
            string backdropPath,
            int level,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>($"data:image/jpeg;base64,AAAA{level}");
    }
}
