using MovieApp.Domain.Enums;

namespace MovieApp.Application.Abstractions.Persistence;

public sealed record TrailerCandidate(CatalogContentType ContentType, Guid ContentId, int TmdbId);

public interface ITrailerCandidateRepository
{
    /// <summary>Each followed title with a TMDB id, once, however many people follow it.</summary>
    Task<IReadOnlyList<TrailerCandidate>> GetFollowedTitlesAsync(CancellationToken cancellationToken = default);
}
