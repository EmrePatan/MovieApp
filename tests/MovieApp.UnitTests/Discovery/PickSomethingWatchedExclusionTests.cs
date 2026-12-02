using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.Keywords;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.Discovery;
using MovieApp.Application.Recommendations;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.Recommendations;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Services.Discovery;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.Recommendations;
using MovieApp.Application.Services.Search;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;
using MovieApp.UnitTests.Search;

namespace MovieApp.UnitTests.Discovery;

/// <summary>
/// Runs Pick Something against the real recommendation repository, so the context loader's threshold
/// short-circuit and the service's exclusion handling are exercised together.
/// </summary>
public sealed class PickSomethingWatchedExclusionTests
{
    private const int PersonalizationThreshold = 3;

    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task PickAsyncDoesNotSuggestWatchedMovieToLowActivityUser()
    {
        await using var context = await CreateContextWithUserAsync();
        var watched = AddMovie(context, "Watched");
        AddWatched(context, watched.Id);
        await context.SaveChangesAsync();
        var service = CreateService(context, trending: [watched]);

        var pick = await PickMovieAsync(service);

        Assert.Null(pick);
    }

    [Fact]
    public async Task PickAsyncFallsBackToPopularWhenEveryTrendingMovieIsWatched()
    {
        await using var context = await CreateContextWithUserAsync();
        var watched = AddMovie(context, "Watched");
        var unseen = AddMovie(context, "Unseen");
        AddWatched(context, watched.Id);
        await context.SaveChangesAsync();
        var service = CreateService(context, trending: [watched], popular: [watched, unseen]);

        var pick = await PickMovieAsync(service);

        Assert.Equal(unseen.Id, pick?.Id);
    }

    [Fact]
    public async Task PickAsyncDoesNotSuggestWatchedMovieWhenEligibleUserFallsBackToColdStart()
    {
        await using var context = await CreateContextWithUserAsync();
        var watched = Enumerable.Range(0, PersonalizationThreshold)
            .Select(index => AddMovie(context, $"Watched {index}"))
            .ToList();
        watched.ForEach(movie => AddWatched(context, movie.Id));
        await context.SaveChangesAsync();
        var service = CreateService(context, trending: watched);

        var pick = await PickMovieAsync(service);

        Assert.Null(pick);
    }

    [Fact]
    public async Task PickAsyncDoesNotSuggestWatchedMovieThatIsStillOnTheWatchlist()
    {
        await using var context = await CreateContextWithUserAsync();
        var genre = new Genre { Id = Guid.NewGuid(), Name = "Science Fiction" };
        context.Genres.Add(genre);
        for (var index = 0; index < PersonalizationThreshold; index++)
        {
            var favorite = AddMovie(context, $"Favorite {index}", genre);
            context.Favorites.Add(new Favorite
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                MovieId = favorite.Id,
                CreatedAt = DateTime.UtcNow
            });
        }

        var watched = AddMovie(context, "Watched And Saved", genre);
        AddWatched(context, watched.Id);
        AddToWatchlist(context, watched.Id);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var pick = await PickMovieAsync(service);

        Assert.NotEqual(watched.Id, pick?.Id);
    }

    [Fact]
    public async Task PickAsyncKeepsUnwatchedWatchlistMovieEligibleForLowActivityUser()
    {
        await using var context = await CreateContextWithUserAsync();
        var saved = AddMovie(context, "Saved");
        AddToWatchlist(context, saved.Id);
        await context.SaveChangesAsync();
        var service = CreateService(context, trending: [saved]);

        var pick = await PickMovieAsync(service);

        Assert.Equal(saved.Id, pick?.Id);
    }

    private static Task<RecommendationItem?> PickMovieAsync(PickSomethingService service) =>
        service.PickAsync(
            new PickSomethingCriteria(RecommendationContentType.Movie, new HashSet<Guid>()),
            ContentLocaleResolver.EnglishUnitedStates);

    private static PickSomethingService CreateService(
        ApplicationDbContext context,
        IReadOnlyList<Movie>? trending = null,
        IReadOnlyList<Movie>? popular = null) =>
        new(
            new RecommendationRepository(context),
            new FixedDiscoveryService(ToSearchItems(trending), ToSearchItems(popular)),
            new SearchTestDoubles.PassthroughSummaryLocalizationOverlayService(),
            new KeywordAffinityPreferenceBuilder(
                new EmptyKeywordCatalogStatisticsProvider(),
                Options.Create(new KeywordCatalogStatisticsOptions { Enabled = false })),
            new AuthenticatedCurrentUser(),
            Options.Create(new RecommendationOptions
            {
                MinimumPersonalizationInteractions = PersonalizationThreshold,
                MaximumCandidates = 50
            }));

    private static List<SearchItem> ToSearchItems(IReadOnlyList<Movie>? movies) =>
        (movies ?? [])
            .Select(movie => new SearchItem(
                movie.Id, "movie", movie.Title, null, null, null, null, null, 8m, 500, 2024))
            .ToList();

    private static async Task<ApplicationDbContext> CreateContextWithUserAsync()
    {
        var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"pick-something-exclusions-{Guid.NewGuid()}")
            .Options);
        context.Users.Add(User.Create(UserId, "pick@example.com", "hash", "Pick User", DateTime.UtcNow));
        await context.SaveChangesAsync();
        return context;
    }

    private static Movie AddMovie(ApplicationDbContext context, string title, Genre? genre = null)
    {
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            Title = title,
            VoteAverage = 8m,
            VoteCount = 500,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Movies.Add(movie);
        if (genre is not null)
        {
            context.Set<MovieGenre>().Add(new MovieGenre { MovieId = movie.Id, GenreId = genre.Id });
        }

        return movie;
    }

    private static void AddWatched(ApplicationDbContext context, Guid movieId) =>
        context.WatchedMovies.Add(new WatchedMovie
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            MovieId = movieId,
            WatchedAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

    private static void AddToWatchlist(ApplicationDbContext context, Guid movieId)
    {
        var watchlist = new Watchlist
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Name = "Later",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Watchlists.Add(watchlist);
        context.WatchlistItems.Add(new WatchlistItem
        {
            Id = Guid.NewGuid(),
            WatchlistId = watchlist.Id,
            MovieId = movieId,
            CreatedAt = DateTime.UtcNow
        });
    }

    private sealed class AuthenticatedCurrentUser : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => PickSomethingWatchedExclusionTests.UserId;
    }

    private sealed class EmptyKeywordCatalogStatisticsProvider : IKeywordCatalogStatisticsProvider
    {
        public IKeywordCatalogStatisticsSnapshot Current => KeywordCatalogStatisticsSnapshot.Empty;

        public bool IsFrequencyAwareActive => false;
    }

    private sealed class FixedDiscoveryService(List<SearchItem> trending, List<SearchItem> popular)
        : IDiscoveryService
    {
        public Task<PaginatedResult<SearchItem>> GetTrendingAsync(DiscoveryCriteria criteria, string contentLocale, CancellationToken cancellationToken = default) =>
            Result(trending, criteria);

        public Task<PaginatedResult<SearchItem>> GetPopularAsync(DiscoveryCriteria criteria, string contentLocale, CancellationToken cancellationToken = default) =>
            Result(popular, criteria);

        public Task<PaginatedResult<SearchItem>> GetNewReleasesAsync(DiscoveryCriteria criteria, string contentLocale, CancellationToken cancellationToken = default) =>
            Result([], criteria);

        public Task<PaginatedResult<SearchItem>> GetTopRatedAsync(DiscoveryCriteria criteria, string contentLocale, CancellationToken cancellationToken = default) =>
            Result([], criteria);

        public Task<PaginatedResult<SearchItem>> GetByGenreAsync(string genreName, DiscoveryCriteria criteria, string contentLocale, CancellationToken cancellationToken = default) =>
            Result([], criteria);

        private static Task<PaginatedResult<SearchItem>> Result(List<SearchItem> items, DiscoveryCriteria criteria) =>
            Task.FromResult(new PaginatedResult<SearchItem>(
                items, criteria.Page, criteria.PageSize, items.Count, items.Count == 0 ? 0 : 1));
    }
}
