using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.IntegrationTests.DailyGuess;

public sealed class DailyGuessApiFixture : IAsyncLifetime
{
    public DailyGuessWebApplicationFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        Factory.Dispose();
    }

    /// <summary>Clears the puzzle tables and the catalog, then adds <paramref name="count"/> films that qualify as puzzles.</summary>
    public async Task ResetAsync(int count = 12)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        context.DailyPuzzleAttempts.RemoveRange(context.DailyPuzzleAttempts);
        context.DailyPuzzles.RemoveRange(context.DailyPuzzles);
        context.MovieGenres.RemoveRange(context.MovieGenres);
        context.MoviePeople.RemoveRange(context.MoviePeople);
        context.Movies.RemoveRange(context.Movies);
        context.People.RemoveRange(context.People);
        context.Genres.RemoveRange(context.Genres);
        await context.SaveChangesAsync();

        var genre = new Genre { Id = Guid.NewGuid(), Name = "Drama", CreatedAt = DateTime.UtcNow };
        context.Genres.Add(genre);

        // No people rows: the production catalog stores none, so puzzles must not depend on them.
        for (var index = 1; index <= count; index++)
        {
            var movie = new Movie
            {
                Id = Guid.NewGuid(),
                TmdbId = 1000 + index,
                Title = $"Quillfeather Saga {index}",
                OriginalTitle = $"Quillfeather Saga {index}",
                Overview = $"A lighthouse keeper guards a secret in story number {index}.",
                ReleaseDate = new DateOnly(1990 + index, 5, 17),
                RuntimeMinutes = 100 + index,
                PosterPath = $"/poster{index}.jpg",
                BackdropPath = $"/backdrop{index}.jpg",
                OriginalLanguage = "en",
                PrimaryOriginCountryCode = "US",
                VoteAverage = 7.5m,
                VoteCount = 5000 + index,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };
            context.Movies.Add(movie);
            context.MovieGenres.Add(new MovieGenre { MovieId = movie.Id, GenreId = genre.Id });
        }

        await context.SaveChangesAsync();
    }

    public static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(IntegrationTestDatabase.GetConnectionString(DailyGuessWebApplicationFactory.DatabaseName))
            .Options;

        return new ApplicationDbContext(options);
    }
}
