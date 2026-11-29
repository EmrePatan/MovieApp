using Microsoft.Extensions.Logging.Abstractions;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.MediaConnections;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.WatchHistory;
using MovieApp.Application.Services.MediaConnections;
using MovieApp.Application.Services.WatchHistory;
using MovieApp.Domain.Entities;
using MovieApp.Domain.MediaConnections;

namespace MovieApp.UnitTests.MediaConnections;

public sealed class PlexWebhookServiceTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid MovieId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid EpisodeId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private const string RawToken = "test-plex-webhook-token";

    [Fact]
    public async Task HandleAsync_EmptyPayload_Ignores()
    {
        var service = CreateService(out _, out _, out _);

        var result = await service.HandleAsync(RawToken, "  ");

        Assert.Equal(PlexWebhookHandleStatus.Ignored, result.Status);
    }

    [Fact]
    public async Task HandleAsync_UnknownToken_ThrowsNotFound()
    {
        var service = CreateService(out _, out _, out _);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.HandleAsync("unknown-token", ScrobblePayload("movie", "tmdb://603")));
    }

    [Fact]
    public async Task HandleAsync_NonScrobbleEvent_Ignores()
    {
        var service = CreateService(out var connections, out _, out var watchHistory);
        SeedActivePlexConnection(connections);

        var result = await service.HandleAsync(
            RawToken,
            """{"event":"media.play","Metadata":{"type":"movie","Guid":[{"id":"tmdb://603"}]}}""");

        Assert.Equal(PlexWebhookHandleStatus.Ignored, result.Status);
        Assert.Empty(watchHistory.MarkedMovies);
    }

    [Fact]
    public async Task HandleAsync_InvalidJson_Ignores()
    {
        var service = CreateService(out var connections, out _, out _);
        SeedActivePlexConnection(connections);

        var result = await service.HandleAsync(RawToken, "{not-json");

        Assert.Equal(PlexWebhookHandleStatus.Ignored, result.Status);
    }

    [Fact]
    public async Task HandleAsync_MovieScrobble_MarksWatchedViaTmdb()
    {
        var service = CreateService(out var connections, out var movies, out var watchHistory);
        SeedActivePlexConnection(connections);
        movies.ByTmdb[603] = new Movie { Id = MovieId, TmdbId = 603, Title = "The Matrix" };

        var result = await service.HandleAsync(RawToken, ScrobblePayload("movie", "tmdb://603"));

        Assert.Equal(PlexWebhookHandleStatus.MarkedMovieWatched, result.Status);
        Assert.Equal([MovieId], watchHistory.MarkedMovies);
        Assert.NotNull(connections.Items[0].LastEventAtUtc);
    }

    [Fact]
    public async Task HandleAsync_MovieScrobble_MarksWatchedViaImdb()
    {
        var service = CreateService(out var connections, out var movies, out var watchHistory);
        SeedActivePlexConnection(connections);
        movies.ByImdb["tt0133093"] = new Movie { Id = MovieId, ImdbId = "tt0133093", Title = "The Matrix" };

        var result = await service.HandleAsync(
            RawToken,
            ScrobblePayload("movie", "com.plexapp.agents.imdb://tt0133093?lang=en"));

        Assert.Equal(PlexWebhookHandleStatus.MarkedMovieWatched, result.Status);
        Assert.Equal([MovieId], watchHistory.MarkedMovies);
    }

    [Fact]
    public async Task HandleAsync_EpisodeScrobble_MarksWatched()
    {
        var service = CreateService(out var connections, out _, out var watchHistory, episodes: out var episodes);
        SeedActivePlexConnection(connections);
        episodes.ByTmdb[99901] = new Episode { Id = EpisodeId, TmdbId = 99901, Name = "Pilot" };

        var result = await service.HandleAsync(RawToken, ScrobblePayload("episode", "tmdb://99901"));

        Assert.Equal(PlexWebhookHandleStatus.MarkedEpisodeWatched, result.Status);
        Assert.Equal([EpisodeId], watchHistory.MarkedEpisodes);
    }

    [Fact]
    public async Task HandleAsync_UnresolvedGuid_ReturnsUnresolved()
    {
        var service = CreateService(out var connections, out _, out var watchHistory);
        SeedActivePlexConnection(connections);

        var result = await service.HandleAsync(RawToken, ScrobblePayload("movie", "tmdb://404404"));

        Assert.Equal(PlexWebhookHandleStatus.Unresolved, result.Status);
        Assert.Empty(watchHistory.MarkedMovies);
    }

    private static void SeedActivePlexConnection(FakeMediaConnectionRepository connections)
    {
        connections.Items.Add(MediaConnection.Create(
            Guid.NewGuid(),
            UserId,
            MediaConnectionProviders.Plex,
            PasswordResetTokenHasher.HashToken(RawToken),
            DateTime.UtcNow));
    }

    private static string ScrobblePayload(string type, string guid) =>
        $$"""
        {
          "event": "media.scrobble",
          "Metadata": {
            "type": "{{type}}",
            "Guid": [{ "id": "{{guid}}" }]
          }
        }
        """;

    private static PlexWebhookService CreateService(
        out FakeMediaConnectionRepository connections,
        out FakeMovieLookup movies,
        out FakeWatchHistory watchHistory) =>
        CreateService(out connections, out movies, out watchHistory, out _);

    private static PlexWebhookService CreateService(
        out FakeMediaConnectionRepository connections,
        out FakeMovieLookup movies,
        out FakeWatchHistory watchHistory,
        out FakeEpisodeLookup episodes)
    {
        connections = new FakeMediaConnectionRepository();
        movies = new FakeMovieLookup();
        episodes = new FakeEpisodeLookup();
        watchHistory = new FakeWatchHistory();
        return new PlexWebhookService(
            connections,
            movies,
            episodes,
            watchHistory,
            NullLogger<PlexWebhookService>.Instance);
    }

    private sealed class FakeMediaConnectionRepository : IMediaConnectionRepository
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

    private sealed class FakeMovieLookup : IMovieRepository
    {
        public Dictionary<int, Movie> ByTmdb { get; } = new();
        public Dictionary<string, Movie> ByImdb { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<Movie?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<Movie?>(null);

        public Task<Movie?> GetByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ByTmdb.GetValueOrDefault(tmdbId));

        public Task<Movie?> GetByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ByImdb.GetValueOrDefault(imdbId));

        public Task<Movie> UpsertFromProviderAsync(
            Application.Models.Providers.MovieProviderDetails details,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeEpisodeLookup : IEpisodeRepository
    {
        public Dictionary<int, Episode> ByTmdb { get; } = new();
        public Dictionary<string, Episode> ByImdb { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<Episode?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<Episode?>(null);

        public Task<Episode?> GetByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ByTmdb.GetValueOrDefault(tmdbId));

        public Task<Episode?> GetByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ByImdb.GetValueOrDefault(imdbId));

        public Task<int> CountByTvShowIdAsync(Guid tvShowId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<int> CountByTvShowIdAndSeasonNumberAsync(
            Guid tvShowId,
            int seasonNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<SeasonEpisodeCountResult>> GetEpisodeCountsBySeasonAsync(
            Guid tvShowId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SeasonEpisodeCountResult>>([]);

        public Task<Episode?> GetFirstUnwatchedForTvShowAsync(
            Guid tvShowId,
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Episode?>(null);

        public Task<Episode?> GetFirstUnwatchedForSeasonAsync(
            Guid tvShowId,
            int seasonNumber,
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Episode?>(null);

        public Task<Episode?> GetBySeasonIdAndEpisodeNumberAsync(
            Guid seasonId,
            int episodeNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Episode?>(null);

        public Task<Episode> UpsertFromProviderAsync(
            Guid seasonId,
            Application.Models.Providers.EpisodeProviderDetails details,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> GetEpisodeIdsBelongingToTvShowAsync(
            Guid tvShowId,
            IReadOnlyList<Guid> episodeIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<Guid>> GetEpisodeIdsForTvShowUpToEpisodeAsync(
            Guid tvShowId,
            Guid targetEpisodeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<Guid>> GetEpisodeIdsForSeasonAsync(
            Guid tvShowId,
            int seasonNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<Guid>> GetAiredEpisodeIdsForSeasonAsync(
            Guid tvShowId,
            int seasonNumber,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<Guid>> GetEpisodeIdsForTvShowAsync(
            Guid tvShowId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<IReadOnlyList<Guid>> GetEpisodeIdsForRegularSeasonsAsync(
            Guid tvShowId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private sealed class FakeWatchHistory : IWatchHistoryService
    {
        public List<Guid> MarkedMovies { get; } = [];
        public List<Guid> MarkedEpisodes { get; } = [];

        public Task<WatchMutationResult> MarkMovieWatchedAsync(
            Guid movieId,
            CancellationToken cancellationToken = default)
        {
            MarkedMovies.Add(movieId);
            return Task.FromResult(new WatchMutationResult(DateTime.UtcNow, Created: true));
        }

        public Task UnmarkMovieWatchedAsync(Guid movieId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<MovieWatchStatusResult> GetMovieWatchStatusAsync(
            Guid movieId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<WatchedMovieResult>> GetWatchedMoviesAsync(
            int page,
            int pageSize,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<WatchMutationResult> MarkEpisodeWatchedAsync(
            Guid episodeId,
            CancellationToken cancellationToken = default)
        {
            MarkedEpisodes.Add(episodeId);
            return Task.FromResult(new WatchMutationResult(DateTime.UtcNow, Created: true));
        }

        public Task UnmarkEpisodeWatchedAsync(Guid episodeId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<EpisodeWatchStatusResult> GetEpisodeWatchStatusAsync(
            Guid episodeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<WatchedEpisodeResult>> GetWatchedEpisodesAsync(
            int page,
            int pageSize,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PaginatedResult<RecentWatchHistoryItemResult>> GetRecentWatchHistoryAsync(
            int page,
            int pageSize,
            bool? undated = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TvShowWatchProgressResult> GetTvShowWatchProgressAsync(
            Guid tvShowId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SeasonWatchProgressResult> GetSeasonWatchProgressAsync(
            Guid tvShowId,
            int seasonNumber,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ContinueWatchingItemResult>> GetContinueWatchingAsync(
            int sectionSize,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SeasonWatchedEpisodesResult> GetSeasonWatchedEpisodesAsync(
            Guid tvShowId,
            int seasonNumber,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BulkUpdateEpisodeWatchStateResult> BulkUpdateEpisodeWatchStateAsync(
            Guid tvShowId,
            IReadOnlyList<Guid> episodeIds,
            bool watched,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<MarkThroughEpisodeResult> MarkThroughEpisodeAsync(
            Guid tvShowId,
            Guid episodeId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BulkUpdateEpisodeWatchStateResult> BulkUpdateSeasonWatchStateAsync(
            Guid tvShowId,
            int seasonNumber,
            bool watched,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BulkUpdateEpisodeWatchStateResult> BulkUpdateTvShowWatchStateAsync(
            Guid tvShowId,
            bool watched,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
