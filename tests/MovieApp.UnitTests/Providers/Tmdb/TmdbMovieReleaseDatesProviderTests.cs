using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Providers.Tmdb;

namespace MovieApp.UnitTests.Providers.Tmdb;

public sealed class TmdbMovieReleaseDatesProviderTests
{
    /// <summary>The country code was silently lost once, which turned every regional date into "not found".</summary>
    [Fact]
    public async Task ReadsTheCountryOfEachReleaseDateFromTmdbJson()
    {
        var handler = new MockHttpMessageHandler();
        handler.EnqueueResponse(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                { "id": 1, "results": [
                  { "iso_3166_1": "TR", "release_dates": [
                    { "certification": "13+", "iso_639_1": "", "release_date": "2026-12-18T00:00:00.000Z", "type": 3 } ] }
                ] }
                """,
                Encoding.UTF8,
                "application/json")
        });
        var provider = new TmdbMovieReleaseDatesProvider(new TmdbApiClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") },
            Options.Create(new TmdbOptions { ApiKey = "test-api-key" }),
            NullLogger<TmdbApiClient>.Instance));

        var entry = Assert.Single(await provider.GetMovieReleaseDatesAsync(1));

        Assert.Equal("TR", entry.Region);
        Assert.Equal(new DateOnly(2026, 12, 18), entry.ReleaseDate);
        Assert.Equal(TmdbReleaseType.Theatrical, entry.Type);
    }
}
