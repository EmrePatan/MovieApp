using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Services.Insights;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Repositories;

namespace MovieApp.IntegrationTests.Insights;

public sealed class InsightsV3RecordsSqlIntegrationTests
{
    [Fact]
    public async Task GetRecordsAsyncCalculatesStreakAndWeeklyPeaksInIstanbulTimeZone()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var tmdbIdBase = Random.Shared.Next(10_000_000, 90_000_000);
        var utcNow = DateTime.UtcNow;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"records-{userId:N}@example.com",
            NormalizedEmail = $"records-{userId:N}@example.com".ToUpperInvariant(),
            UserName = $"records-{userId:N}",
            DisplayName = "Records User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var movieIds = new[]
        {
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
        };
        for (var index = 0; index < movieIds.Length; index++)
        {
            context.Movies.Add(new Movie
            {
                Id = movieIds[index],
                TmdbId = tmdbIdBase + index,
                Title = $"Record Movie {index + 1}",
                RuntimeMinutes = 100,
                VoteAverage = 7,
                VoteCount = 1,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
        }

        var tvShowId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var episodeId = Guid.NewGuid();
        context.TvShows.Add(new TvShow
        {
            Id = tvShowId,
            TmdbId = tmdbIdBase + 100,
            Title = "Record Show",
            Status = TvShowStatus.Ended,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.Seasons.Add(new Season
        {
            Id = seasonId,
            TvShowId = tvShowId,
            SeasonNumber = 1,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.Episodes.Add(new Episode
        {
            Id = episodeId,
            SeasonId = seasonId,
            EpisodeNumber = 1,
            Name = "Pilot",
            RuntimeMinutes = 45,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        context.WatchedMovies.AddRange(
            new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movieIds[0],
                WatchedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            },
            new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movieIds[1],
                WatchedAt = new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            },
            new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movieIds[2],
                WatchedAt = new DateTime(2026, 1, 3, 12, 0, 0, DateTimeKind.Utc),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });

        context.WatchedEpisodes.Add(new WatchedEpisode
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EpisodeId = episodeId,
            WatchedAt = new DateTime(2026, 1, 4, 12, 0, 0, DateTimeKind.Utc),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        await context.SaveChangesAsync();

        var records = await InsightsV3SqlQueries.GetRecordsAsync(
            context,
            userId,
            "Europe/Istanbul",
            CancellationToken.None);

        Assert.Equal(4, records.LongestStreakDays);
        Assert.Equal(3, records.BestMovieWeek?.Count);
        Assert.Equal(1, records.BestEpisodeWeek?.Count);
    }

    [Theory]
    [InlineData(new[] { 0, 1, 2 }, 3)]
    [InlineData(new[] { 1, 2 }, 2)]
    [InlineData(new[] { 2, 3 }, null)]
    [InlineData(new[] { 0, 2, 3 }, 1)]
    public async Task GetRecordsAsyncReportsTheCurrentStreakOnlyWhileItIsAlive(int[] daysAgo, int? expectedCurrent)
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        var today = utcNow.Date;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"current-streak-{userId:N}@example.com",
            NormalizedEmail = $"current-streak-{userId:N}@example.com".ToUpperInvariant(),
            UserName = $"current-streak-{userId:N}",
            DisplayName = "Streak User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var tmdbIdBase = Random.Shared.Next(10_000_000, 90_000_000);
        for (var index = 0; index < daysAgo.Length; index++)
        {
            var movie = new Movie
            {
                Id = Guid.NewGuid(),
                TmdbId = tmdbIdBase + index,
                Title = $"Streak Movie {index + 1}",
                RuntimeMinutes = 100,
                VoteAverage = 7,
                VoteCount = 1,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            };
            context.Movies.Add(movie);
            context.WatchedMovies.Add(new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movie.Id,
                WatchedAt = DateTime.SpecifyKind(today.AddDays(-daysAgo[index]).AddHours(1), DateTimeKind.Utc),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
        }

        await context.SaveChangesAsync();

        var records = await InsightsV3SqlQueries.GetRecordsAsync(context, userId, "UTC", CancellationToken.None);

        Assert.Equal(expectedCurrent, records.CurrentStreakDays);
    }

    [Fact]
    public async Task GetRecordsAsyncListsEveryDayTheUserWatchedRatedOrPlayedThePuzzle()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        var today = utcNow.Date;
        foreach (var id in new[] { userId, otherUserId })
        {
            context.Users.Add(new User
            {
                Id = id,
                Email = $"activity-{id:N}@example.com",
                NormalizedEmail = $"activity-{id:N}@example.com".ToUpperInvariant(),
                UserName = $"activity-{id:N}",
                DisplayName = "Activity User",
                PasswordHash = "hash",
                SecurityStamp = Guid.NewGuid(),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
        }

        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            TmdbId = Random.Shared.Next(10_000_000, 90_000_000),
            Title = "Activity Movie",
            RuntimeMinutes = 100,
            VoteAverage = 7,
            VoteCount = 1,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };
        context.Movies.Add(movie);
        context.WatchedMovies.Add(new WatchedMovie
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movie.Id,
            WatchedAt = DateTime.SpecifyKind(today.AddDays(-4).AddHours(1), DateTimeKind.Utc),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.Ratings.Add(new Rating
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MovieId = movie.Id,
            Score = 8,
            CreatedAt = DateTime.SpecifyKind(today.AddDays(-2).AddHours(1), DateTimeKind.Utc),
            UpdatedAt = utcNow,
        });
        context.DailyPuzzleAttempts.AddRange(
            NewAttempt(userId, today.AddDays(-1), DailyPuzzleStatus.Lost, utcNow),
            NewAttempt(userId, today.AddDays(-4), DailyPuzzleStatus.Won, utcNow),
            NewAttempt(otherUserId, today.AddDays(-3), DailyPuzzleStatus.Won, utcNow),
            NewAttempt(null, today.AddDays(-5), DailyPuzzleStatus.Won, utcNow));
        await context.SaveChangesAsync();

        var records = await InsightsV3SqlQueries.GetRecordsAsync(context, userId, "UTC", CancellationToken.None);

        // Day -4 is both a watch and a puzzle win and appears once; other users' and anonymous rows stay out.
        Assert.Equal(
            [
                DateOnly.FromDateTime(today.AddDays(-4)),
                DateOnly.FromDateTime(today.AddDays(-2)),
                DateOnly.FromDateTime(today.AddDays(-1)),
            ],
            records.ActivityDates);
    }

    private static DailyPuzzleAttempt NewAttempt(Guid? userId, DateTime date, DailyPuzzleStatus status, DateTime utcNow) =>
        new()
        {
            Id = Guid.NewGuid(),
            PuzzleDate = DateOnly.FromDateTime(date),
            PlayerKeyHash = Guid.NewGuid().ToString("N"),
            UserId = userId,
            Status = status,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

    [Fact]
    public async Task GetMilestoneTimestampsAsyncUsesRowNumberSemantics()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"milestones-{userId:N}@example.com",
            NormalizedEmail = $"milestones-{userId:N}@example.com".ToUpperInvariant(),
            UserName = $"milestones-{userId:N}",
            DisplayName = "Milestones User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var movieIds = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();
        for (var index = 0; index < movieIds.Length; index++)
        {
            context.Movies.Add(new Movie
            {
                Id = movieIds[index],
                TmdbId = Random.Shared.Next(10_000_000, 90_000_000),
                Title = $"Milestone Movie {index + 1}",
                RuntimeMinutes = 100,
                VoteAverage = 7,
                VoteCount = 1,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            context.WatchedMovies.Add(new WatchedMovie
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MovieId = movieIds[index],
                WatchedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(index),
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
        }

        await context.SaveChangesAsync();

        var milestones = await InsightsV3SqlQueries.GetMilestoneTimestampsAsync(
            context,
            userId,
            CancellationToken.None);

        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), milestones.FirstMovieWatchedAt);
        Assert.Equal(new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc), milestones.TenthMovieWatchedAt);
        Assert.Null(milestones.FiftiethMovieWatchedAt);
    }

    [Fact]
    public async Task GetShowCompletionsAsyncPreAggregatesEpisodeTotals()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"completions-{userId:N}@example.com",
            NormalizedEmail = $"completions-{userId:N}@example.com".ToUpperInvariant(),
            UserName = $"completions-{userId:N}",
            DisplayName = "Completions User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });

        var tvShowId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var episodeIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        context.TvShows.Add(new TvShow
        {
            Id = tvShowId,
            TmdbId = Random.Shared.Next(10_000_000, 90_000_000),
            Title = "Completion Show",
            Status = TvShowStatus.Ended,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        context.Seasons.Add(new Season
        {
            Id = seasonId,
            TvShowId = tvShowId,
            SeasonNumber = 1,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        for (var index = 0; index < episodeIds.Length; index++)
        {
            context.Episodes.Add(new Episode
            {
                Id = episodeIds[index],
                SeasonId = seasonId,
                EpisodeNumber = index + 1,
                Name = $"Episode {index + 1}",
                RuntimeMinutes = 40,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            });
            if (index < 2)
            {
                context.WatchedEpisodes.Add(new WatchedEpisode
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    EpisodeId = episodeIds[index],
                    WatchedAt = new DateTime(2026, 2, index + 1, 12, 0, 0, DateTimeKind.Utc),
                    CreatedAt = utcNow,
                    UpdatedAt = utcNow,
                });
            }
        }

        await context.SaveChangesAsync();

        var completions = await InsightsV3SqlQueries.GetShowCompletionsAsync(
            context,
            userId,
            CancellationToken.None);

        Assert.Single(completions);
        Assert.Equal(3, completions[0].TotalEpisodes);
        Assert.Equal(2, completions[0].WatchedEpisodes);
        Assert.Equal(new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc), completions[0].LastWatchedAtUtc);
    }

    [Fact]
    public async Task GetV3RawDataAsyncCountsRepositoryPhasesAndPgCommandsSeparately()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var utcNow = DateTime.UtcNow;
        context.Users.Add(new User
        {
            Id = userId,
            Email = $"metrics-{userId:N}@example.com",
            NormalizedEmail = $"metrics-{userId:N}@example.com".ToUpperInvariant(),
            UserName = $"metrics-{userId:N}",
            DisplayName = "Metrics User",
            PasswordHash = "hash",
            SecurityStamp = Guid.NewGuid(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        });
        await context.SaveChangesAsync();

        var repository = CreateInsightsRepository(context);
        var timeZone = InsightsTimeZoneGuard.RequireValidTimeZone("Europe/Istanbul");
        var (_, metrics) = await repository.GetV3RawDataAsync(userId, timeZone, 2026);

        Assert.Equal(11, metrics.DbRoundTrips);
        Assert.Equal(11, metrics.PgCommandRoundTrips);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString("movieapp_insights_v3_records_sql_tests"))
            .Options;

        return new ApplicationDbContext(options);
    }

    private static InsightsRepository CreateInsightsRepository(ApplicationDbContext context)
    {
        var connectionString = IntegrationTestDatabase.GetConnectionString("movieapp_insights_v3_records_sql_tests");
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connectionString));
        var scopeFactory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new InsightsRepository(scopeFactory);
    }
}
