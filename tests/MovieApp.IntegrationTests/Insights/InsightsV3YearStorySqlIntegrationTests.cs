using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Models.Insights;
using MovieApp.Application.Services.Insights;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.IntegrationTests.Insights;

public sealed class InsightsV3YearStorySqlIntegrationTests
{
    private const string DatabaseName = "movieapp_insights_v3_year_story_tests";

    [Fact]
    public async Task YearStoryCountsOnlyDayDatedWatchesAndPicksADatedOutlier()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var utcNow = DateTime.UtcNow;
        var userId = Guid.NewGuid();
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"story-{userId:N}@example.com",
            NormalizedEmail = $"STORY-{userId:N}@EXAMPLE.COM",
            UserName = $"story-{userId:N}",
            DisplayName = "Story User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var tmdbBase = Random.Shared.Next(10_000_000, 80_000_000);
        var inYear = new DateTime(2026, 4, 10, 12, 0, 0, DateTimeKind.Utc);

        void Seed(
            int index,
            string title,
            int runtime,
            WatchDatePrecision precision,
            DateTime watchedAt,
            int score,
            decimal voteAverage,
            int voteCount)
        {
            var movieId = Guid.NewGuid();
            context.Movies.Add(new Movie
            {
                Id = movieId,
                TmdbId = tmdbBase + index,
                Title = title,
                RuntimeMinutes = runtime,
                VoteAverage = voteAverage,
                VoteCount = voteCount,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.WatchedMovies.Add(new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movieId,
                WatchedAt = watchedAt,
                WatchedAtPrecision = precision,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.Ratings.Add(Rating.CreateForMovie(userId, movieId, score, utcNow));
        }

        Seed(0, "Exact", 100, WatchDatePrecision.Exact, inYear, 7, 7.2m, 900);
        Seed(1, "Day pick", 90, WatchDatePrecision.Day, inYear.AddDays(1), 3, 8.1m, 900);
        // Bigger gaps than "Day pick", each disqualified for a different reason.
        Seed(2, "Year only", 500, WatchDatePrecision.Year, inYear, 1, 9.0m, 900);
        Seed(3, "Unknown", 700, WatchDatePrecision.Unknown, inYear, 1, 9.0m, 900);
        Seed(4, "Last year", 800, WatchDatePrecision.Exact, inYear.AddYears(-1), 1, 9.0m, 900);
        Seed(5, "Few votes", 60, WatchDatePrecision.Exact, inYear.AddDays(2), 1, 9.0m, 3);

        await context.SaveChangesAsync();

        var (raw, _) = await CreateRepository().GetV3RawDataAsync(userId, TimeZoneInfo.Utc, 2026);
        var yourYear = InsightsV3YourYearBuilder.Build(raw, 2026);
        var story = Assert.IsType<InsightsV3YearStoryResult>(yourYear.Story);

        Assert.Equal(3, story.DatedMovies);
        Assert.Equal(0, story.DatedEpisodes);
        Assert.Equal(250, story.DatedMinutes);
        Assert.Equal(1, story.UnknownDateCount);
        Assert.Equal(1, yourYear.YearOnlyCount);
        // The year total used elsewhere still includes the year-only watch.
        Assert.Equal(750, raw.YearActivity.YearMinutes);
        Assert.NotNull(story.RatingOutlier);
        Assert.Equal("Day pick", story.RatingOutlier.Title);
        Assert.Equal(3, story.RatingOutlier.Score);
        Assert.Equal(8.1m, story.RatingOutlier.CommunityAverage);
    }

    [Fact]
    public async Task YearStoryCountsDatedEpisodesAndCanPickATvOutlier()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var utcNow = DateTime.UtcNow;
        var userId = Guid.NewGuid();
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"story-tv-{userId:N}@example.com",
            NormalizedEmail = $"STORY-TV-{userId:N}@EXAMPLE.COM",
            UserName = $"story-tv-{userId:N}",
            DisplayName = "Tv User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var tmdbBase = Random.Shared.Next(10_000_000, 80_000_000);
        var inYear = new DateTime(2026, 5, 3, 12, 0, 0, DateTimeKind.Utc);

        void SeedShow(int index, string title, WatchDatePrecision precision, int score, decimal voteAverage)
        {
            var showId = Guid.NewGuid();
            var seasonId = Guid.NewGuid();
            var episodeId = Guid.NewGuid();
            context.TvShows.Add(new TvShow
            {
                Id = showId,
                TmdbId = tmdbBase + index,
                Title = title,
                FirstAirDate = new DateOnly(2019, 1, 1),
                PosterPath = $"/{index}.jpg",
                VoteAverage = voteAverage,
                VoteCount = 900,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.Seasons.Add(new Season
            {
                Id = seasonId,
                TvShowId = showId,
                SeasonNumber = 1,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.Episodes.Add(new Episode
            {
                Id = episodeId,
                SeasonId = seasonId,
                EpisodeNumber = 1,
                RuntimeMinutes = 45,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.WatchedEpisodes.Add(new WatchedEpisode
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                EpisodeId = episodeId,
                WatchedAt = inYear.AddDays(index),
                WatchedAtPrecision = precision,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.Ratings.Add(Rating.CreateForTvShow(userId, showId, score, utcNow));
        }

        SeedShow(0, "Dated show", WatchDatePrecision.Exact, 2, 8.4m);
        SeedShow(1, "Year only show", WatchDatePrecision.Year, 1, 9.5m);

        var movieId = Guid.NewGuid();
        context.Movies.Add(new Movie
        {
            Id = movieId,
            TmdbId = tmdbBase + 2,
            Title = "Smaller gap movie",
            RuntimeMinutes = 100,
            VoteAverage = 7.0m,
            VoteCount = 900,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.WatchedMovies.Add(new WatchedMovie
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movieId,
            WatchedAt = inYear,
            WatchedAtPrecision = WatchDatePrecision.Exact,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.Ratings.Add(Rating.CreateForMovie(userId, movieId, 4, utcNow));

        await context.SaveChangesAsync();

        var (raw, _) = await CreateRepository().GetV3RawDataAsync(userId, TimeZoneInfo.Utc, 2026);
        var story = Assert.IsType<InsightsV3YearStoryResult>(
            InsightsV3YourYearBuilder.Build(raw, 2026).Story);

        Assert.Equal(1, story.DatedMovies);
        Assert.Equal(1, story.DatedEpisodes);
        Assert.Equal(145, story.DatedMinutes);
        Assert.NotNull(story.RatingOutlier);
        Assert.Equal("tv", story.RatingOutlier.ContentType);
        Assert.Equal("Dated show", story.RatingOutlier.Title);
        Assert.Equal(2019, story.RatingOutlier.Year);
        Assert.Equal("/0.jpg", story.RatingOutlier.PosterPath);
        Assert.Equal(8.4m, story.RatingOutlier.CommunityAverage);
    }

    [Fact]
    public async Task YearStoryIsEmptyForAUserWithNoHistory()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"story-empty-{userId:N}@example.com",
            NormalizedEmail = $"STORY-EMPTY-{userId:N}@EXAMPLE.COM",
            UserName = $"story-empty-{userId:N}",
            DisplayName = "Empty User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        await context.SaveChangesAsync();

        var (raw, _) = await CreateRepository().GetV3RawDataAsync(userId, TimeZoneInfo.Utc, 2026);
        var story = InsightsV3YourYearBuilder.Build(raw, 2026).Story;

        Assert.NotNull(story);
        Assert.Equal(0, story.DatedMovies + story.DatedEpisodes + story.DatedMinutes + story.UnknownDateCount);
        Assert.Null(story.RatingOutlier);
    }

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString(DatabaseName))
            .Options);

    private static InsightsRepository CreateRepository()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(IntegrationTestDatabase.GetConnectionString(DatabaseName)));
        return new InsightsRepository(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}
