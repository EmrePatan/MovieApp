using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Abstractions.SyntheticSocial;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.SyntheticSocial;

public sealed class SyntheticTitlePicker(ApplicationDbContext dbContext) : ISyntheticTitlePicker
{
    private static readonly Dictionary<string, string[]> LaneGenreNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["drama"] = ["Drama"],
        ["horror"] = ["Horror", "Thriller"],
        ["scifi"] = ["Science Fiction", "Sci-Fi", "Fantasy"],
        ["comedy"] = ["Comedy"],
        ["action"] = ["Action", "Adventure"],
        ["romance"] = ["Romance"],
        ["fantasy"] = ["Fantasy", "Adventure"],
    };

    public async Task<SyntheticTitlePick?> PickAsync(
        string genreLane,
        CancellationToken cancellationToken = default)
    {
        var random = Random.Shared;
        var (tier, minVotes, maxVotes) = SyntheticSocialSampling.PickTitleTier(random.NextDouble());

        var query = dbContext.Movies.AsNoTracking()
            .Where(movie => movie.PosterPath != null
                            && movie.PosterPath != ""
                            && movie.VoteCount >= minVotes
                            && movie.VoteCount <= maxVotes);

        if (LaneGenreNames.TryGetValue(genreLane, out var genreNames))
        {
            query = query.Where(movie => movie.MovieGenres.Any(mg =>
                genreNames.Contains(mg.Genre.Name)));
        }

        var count = await query.CountAsync(cancellationToken);
        if (count == 0)
        {
            // Fallback without genre filter.
            query = dbContext.Movies.AsNoTracking()
                .Where(movie => movie.PosterPath != null
                                && movie.PosterPath != ""
                                && movie.VoteCount >= minVotes
                                && movie.VoteCount <= maxVotes);
            count = await query.CountAsync(cancellationToken);
        }

        if (count == 0)
        {
            // Last resort: any poster movie.
            query = dbContext.Movies.AsNoTracking()
                .Where(movie => movie.PosterPath != null && movie.PosterPath != "");
            count = await query.CountAsync(cancellationToken);
            if (count == 0)
            {
                return null;
            }

            tier = "A";
        }

        var skip = random.Next(0, Math.Min(count, 400));
        var movie = await query
            .OrderByDescending(m => m.VoteCount)
            .Skip(skip)
            .Select(m => new { m.Id, m.Title, m.Overview, m.PosterPath, m.VoteCount })
            .FirstOrDefaultAsync(cancellationToken);

        if (movie is null)
        {
            return null;
        }

        return new SyntheticTitlePick(
            movie.Id,
            "Movie",
            movie.Title,
            movie.Overview,
            movie.PosterPath,
            movie.VoteCount,
            tier);
    }
}
