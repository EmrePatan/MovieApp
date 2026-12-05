using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Models.Recommendations;
using MovieApp.Application.Recommendations;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;
using MovieApp.IntegrationTests.Persistence;

namespace MovieApp.IntegrationTests.Recommendations;

[Collection("CatalogPersistence")]
public sealed class UserRecommendationContextPreflightIntegrationTests
{
    private const int PersonalizationThreshold = 3;

    [Fact]
    public async Task PreflightShortCircuitsZeroInteractionUsersWithoutSnapshotQueries()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        await SeedUserAsync(context, userId);

        var recommendationContext = await LoadWithThresholdAsync(context, userId);

        Assert.Equal(0, recommendationContext.MeaningfulInteractionCount);
        Assert.Empty(recommendationContext.Signals);
        Assert.Empty(recommendationContext.ExcludedMovieIds);
        Assert.Empty(recommendationContext.ExcludedTvShowIds);
    }

    [Fact]
    public async Task PreflightShortCircuitsTwoDistinctMeaningfulInteractions()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        await SeedUserAsync(context, userId);

        foreach (var title in new[] { "Alpha", "Beta" })
        {
            var movie = CreateMovie(tmdbId: NextTmdbId(), title);
            context.Movies.Add(movie);
            context.Favorites.Add(new Favorite
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movie.Id,
                CreatedAt = utcNow
            });
        }

        await context.SaveChangesAsync();

        var recommendationContext = await LoadWithThresholdAsync(context, userId);

        Assert.Equal(2, recommendationContext.MeaningfulInteractionCount);
        Assert.Empty(recommendationContext.Signals);
    }

    [Fact]
    public async Task PreflightKeepsExclusionsForUsersBelowThreshold()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        var (tvShowId, episodeIds) = await SeedTvShowEpisodeIdsAsync(context, episodeCount: 1);
        await SeedUserAsync(context, userId);
        var watched = CreateMovie(tmdbId: NextTmdbId(), title: "Watched And Saved");
        var saved = CreateMovie(tmdbId: NextTmdbId(), title: "Saved");
        var lowRated = CreateMovie(tmdbId: NextTmdbId(), title: "Low Rated");
        var dismissed = CreateMovie(tmdbId: NextTmdbId(), title: "Dismissed");
        var followed = CreateMovie(tmdbId: NextTmdbId(), title: "Followed");
        context.Movies.AddRange(watched, saved, lowRated, dismissed, followed);

        var watchlist = new Watchlist
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = "Later",
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
        context.Watchlists.Add(watchlist);
        foreach (var movie in new[] { watched, saved })
        {
            context.WatchlistItems.Add(new WatchlistItem
            {
                Id = Guid.NewGuid(),
                WatchlistId = watchlist.Id,
                MovieId = movie.Id,
                CreatedAt = utcNow
            });
        }

        context.WatchedMovies.Add(new WatchedMovie
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = watched.Id,
            WatchedAt = utcNow,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        context.Ratings.Add(new Rating
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = lowRated.Id,
            Score = 2,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        context.RecommendationDismissals.Add(
            RecommendationDismissal.CreateForMovie(userId, dismissed.Id, utcNow));
        context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(userId, followed.Id, utcNow));
        await context.SaveChangesAsync();
        await SeedWatchedEpisodeAsync(context, userId, episodeIds[0], utcNow);

        // Watched movie, saved movie, and started show are three meaningful interactions.
        var repository = new RecommendationRepository(context);
        var belowThreshold = await repository.GetUserRecommendationContextAsync(
            userId,
            minimumInteractionsForEnrichment: PersonalizationThreshold + 1);
        var fullLoad = await repository.GetUserRecommendationContextAsync(userId);

        Assert.Equal(PersonalizationThreshold, belowThreshold.MeaningfulInteractionCount);
        Assert.Empty(belowThreshold.Signals);
        Assert.Equal(
            new[] { watched.Id, saved.Id, lowRated.Id, dismissed.Id, followed.Id }.Order(),
            belowThreshold.ExcludedMovieIds.Order());
        Assert.Equal([tvShowId], belowThreshold.ExcludedTvShowIds);
        Assert.Equal([saved.Id], belowThreshold.PendingWatchlistMovieIds);
        Assert.Equal(fullLoad.ExcludedMovieIds.Order(), belowThreshold.ExcludedMovieIds.Order());
        Assert.Equal(fullLoad.ExcludedTvShowIds.Order(), belowThreshold.ExcludedTvShowIds.Order());
        Assert.Equal(fullLoad.PendingWatchlistMovieIds, belowThreshold.PendingWatchlistMovieIds);
    }

    [Fact]
    public async Task PreflightAllowsFullLoadForThreeDistinctMeaningfulInteractions()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        await SeedUserAsync(context, userId);

        foreach (var title in new[] { "One", "Two", "Three" })
        {
            var movie = CreateMovie(tmdbId: NextTmdbId(), title);
            context.Movies.Add(movie);
            context.Favorites.Add(new Favorite
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movie.Id,
                CreatedAt = utcNow
            });
        }

        await context.SaveChangesAsync();

        var recommendationContext = await LoadWithThresholdAsync(context, userId);

        Assert.Equal(3, recommendationContext.MeaningfulInteractionCount);
        Assert.Equal(3, recommendationContext.Signals.Count);
        Assert.Equal(3, recommendationContext.ExcludedMovieIds.Count);
    }

    [Fact]
    public async Task PreflightCollapsesCrossSourceDuplicatesToOneMeaningfulInteraction()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        var movie = CreateMovie(tmdbId: NextTmdbId());
        context.Movies.Add(movie);
        await SeedUserAsync(context, userId);

        context.Favorites.Add(new Favorite
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movie.Id,
            CreatedAt = utcNow
        });
        context.Ratings.Add(new Rating
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movie.Id,
            Score = 9,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        await context.SaveChangesAsync();

        var recommendationContext = await LoadWithThresholdAsync(context, userId);

        Assert.Equal(1, recommendationContext.MeaningfulInteractionCount);
        Assert.Empty(recommendationContext.Signals);
    }

    [Fact]
    public async Task PreflightCountsMultipleWatchedEpisodesAsOneTvShow()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var (tvShowId, episodeIds) = await SeedTvShowEpisodeIdsAsync(context, episodeCount: 3);
        await SeedUserAsync(context, userId);

        foreach (var episodeId in episodeIds)
        {
            await SeedWatchedEpisodeAsync(context, userId, episodeId, DateTime.UtcNow);
        }

        var recommendationContext = await LoadWithThresholdAsync(context, userId);

        Assert.Equal(1, recommendationContext.MeaningfulInteractionCount);
        Assert.Empty(recommendationContext.Signals);
    }

    [Fact]
    public async Task PreflightProbeMatchesLoaderCountSemanticsWithoutThreshold()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        var followedMovie = CreateMovie(tmdbId: NextTmdbId(), title: "Sample Movie");
        var searchedMovie = CreateMovie(tmdbId: NextTmdbId(), title: "Inception Trail");
        context.Movies.AddRange(followedMovie, searchedMovie);
        await SeedUserAsync(context, userId);

        context.Favorites.Add(new Favorite
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = followedMovie.Id,
            CreatedAt = utcNow
        });
        context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(userId, followedMovie.Id, utcNow));
        context.SearchHistories.Add(SearchHistory.Create(
            userId,
            searchedMovie.Title,
            searchedMovie.Title.ToLowerInvariant(),
            utcNow));
        await context.SaveChangesAsync();

        var probeCount = await UserRecommendationContextInteractionProbe.CountDistinctMeaningfulInteractionsAsync(
            context,
            userId,
            CancellationToken.None);

        var repository = new RecommendationRepository(context);
        var recommendationContext = await repository.GetUserRecommendationContextAsync(userId);

        Assert.Equal(probeCount, recommendationContext.MeaningfulInteractionCount);
        Assert.Equal(1, probeCount);
        Assert.Contains(
            recommendationContext.Signals,
            signal =>
                signal.SignalType == UserBehaviorSignalTypes.Search &&
                signal.ContentId == searchedMovie.Id);
        Assert.Contains(followedMovie.Id, recommendationContext.ExcludedMovieIds);
    }

    [Fact]
    public async Task SearchOnlyUsersStillLoadSearchSignalsWhenThresholdIsZero()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var movie = CreateMovie(tmdbId: NextTmdbId(), title: "Inception Search Match");
        context.Movies.Add(movie);
        await SeedUserAsync(context, userId);

        context.SearchHistories.Add(SearchHistory.Create(
            userId,
            "Inception",
            "inception",
            DateTime.UtcNow));
        await context.SaveChangesAsync();

        var repository = new RecommendationRepository(context);
        var recommendationContext = await repository.GetUserRecommendationContextAsync(userId);

        Assert.Equal(0, recommendationContext.MeaningfulInteractionCount);
        Assert.Contains(
            recommendationContext.Signals,
            signal => signal.SignalType == UserBehaviorSignalTypes.Search);
    }

    [Fact]
    public async Task MovieFollowExclusionsRemainAvailableWhenThresholdIsZero()
    {
        await using var context = CatalogPersistenceFixture.CreateContext();
        var userId = Guid.NewGuid();
        var movie = CreateMovie(tmdbId: NextTmdbId());
        context.Movies.Add(movie);
        await SeedUserAsync(context, userId);

        context.CatalogFollows.Add(CatalogFollow.CreateMovieFollow(userId, movie.Id, DateTime.UtcNow));
        await context.SaveChangesAsync();

        var repository = new RecommendationRepository(context);
        var recommendationContext = await repository.GetUserRecommendationContextAsync(userId);

        Assert.Equal(0, recommendationContext.MeaningfulInteractionCount);
        Assert.Contains(movie.Id, recommendationContext.ExcludedMovieIds);
        Assert.DoesNotContain(
            recommendationContext.Signals,
            signal => signal.ContentId == movie.Id);
    }

    private static async Task<UserRecommendationContext> LoadWithThresholdAsync(
        ApplicationDbContext context,
        Guid userId)
    {
        var repository = new RecommendationRepository(context);
        return await repository.GetUserRecommendationContextAsync(
            userId,
            minimumInteractionsForEnrichment: PersonalizationThreshold);
    }

    private static int _nextTmdbId = 100_000;

    private static int NextTmdbId() => Interlocked.Increment(ref _nextTmdbId);

    private static Movie CreateMovie(int tmdbId, string title = "Sample Movie")
    {
        var utcNow = DateTime.UtcNow;

        return new Movie
        {
            Id = Guid.NewGuid(),
            TmdbId = tmdbId,
            Title = title,
            OriginalTitle = title,
            Overview = "Overview",
            ReleaseDate = new DateOnly(2020, 1, 1),
            VoteAverage = 7.5m,
            VoteCount = 1000,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    private static async Task SeedUserAsync(ApplicationDbContext context, Guid userId)
    {
        var utcNow = DateTime.UtcNow;
        var email = $"user-{userId:N}@example.com";
        context.Users.Add(new User
        {
            Id = userId,
            UserName = $"user-{userId:N}",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        await context.SaveChangesAsync();
    }

    private static async Task<(Guid TvShowId, IReadOnlyList<Guid> EpisodeIds)> SeedTvShowEpisodeIdsAsync(
        ApplicationDbContext context,
        int episodeCount)
    {
        var utcNow = DateTime.UtcNow;
        var tvShowId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var episodeIds = new List<Guid>();

        context.TvShows.Add(new TvShow
        {
            Id = tvShowId,
            TmdbId = NextTmdbId(),
            Title = "Watched Show",
            Overview = "Overview",
            FirstAirDate = new DateOnly(2020, 1, 1),
            Status = TvShowStatus.ReturningSeries,
            VoteAverage = 8m,
            VoteCount = 500,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        context.Seasons.Add(new Season
        {
            Id = seasonId,
            TvShowId = tvShowId,
            TmdbId = NextTmdbId(),
            SeasonNumber = 1,
            Name = "Season 1",
            EpisodeCount = episodeCount,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });

        for (var index = 0; index < episodeCount; index++)
        {
            var episodeId = Guid.NewGuid();
            episodeIds.Add(episodeId);
            context.Episodes.Add(new Episode
            {
                Id = episodeId,
                SeasonId = seasonId,
                TmdbId = NextTmdbId(),
                EpisodeNumber = index + 1,
                Name = $"Episode {index + 1}",
                AirDate = new DateOnly(2020, 1, index + 1),
                VoteAverage = 8m,
                VoteCount = 100,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            });
        }

        await context.SaveChangesAsync();
        return (tvShowId, episodeIds);
    }

    private static async Task SeedWatchedEpisodeAsync(
        ApplicationDbContext context,
        Guid userId,
        Guid episodeId,
        DateTime watchedAt)
    {
        context.WatchedEpisodes.Add(new WatchedEpisode
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EpisodeId = episodeId,
            WatchedAt = watchedAt,
            CreatedAt = watchedAt,
            UpdatedAt = watchedAt
        });
        await context.SaveChangesAsync();
    }
}
