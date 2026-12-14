using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.TvShows;

namespace MovieApp.Application.Services.ShareIntake;

public enum SharedLinkResolutionStatus
{
    /// <summary>One title, found by id or by an exact title.</summary>
    Matched,

    /// <summary>No exact match; the closest search results.</summary>
    Candidates,
    NotFound,

    /// <summary>The text names no title we can read, for example a boxd.it short link alone.</summary>
    Unsupported,
}

public enum SharedLinkConfidence
{
    /// <summary>Found by an id: ours, IMDb or TMDB.</summary>
    Exact,

    /// <summary>The normalized title (and year, give or take one) matched.</summary>
    High,

    /// <summary>A search result the user has to confirm.</summary>
    Low,
}

public enum SharedLinkCandidateKind
{
    Movie,
    Tv,
}

public sealed record SharedLinkCandidate(
    SharedLinkCandidateKind Kind,
    Guid Id,
    string Title,
    int? Year,
    string? PosterPath,
    SharedLinkConfidence Confidence);

/// <param name="Query">The title read from the text, for a search screen to start from.</param>
public sealed record SharedLinkResolution(
    SharedLinkResolutionStatus Status,
    SharedLinkSource? Source,
    string? Query,
    IReadOnlyList<SharedLinkCandidate> Candidates);

public interface ISharedLinkResolver
{
    Task<SharedLinkResolution> ResolveAsync(
        string text,
        string contentLocale,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Turns a shared link or title into catalog titles. Matching reuses the library import matcher, and a
/// title missing from the catalog is imported through the same get-by-TMDB path its detail page uses.
/// </summary>
public sealed class SharedLinkResolver(
    IImportCatalogLookup lookup,
    IGetMovieByIdService getMovieById,
    IGetTvShowByIdService getTvShowById,
    IGetMovieByTmdbIdService getMovieByTmdbId,
    IGetTvShowByTmdbIdService getTvShowByTmdbId,
    IOptions<CatalogShareOptions> catalogShareOptions) : ISharedLinkResolver
{
    public const int MaxCandidates = 3;
    private const int SearchProbe = 5;

    public async Task<SharedLinkResolution> ResolveAsync(
        string text,
        string contentLocale,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ValidationException("Share a link or a title.");
        }

        if (text.Length > SharedLinkParser.MaxTextLength)
        {
            throw new ValidationException($"Shared text can be at most {SharedLinkParser.MaxTextLength} characters.");
        }

        var reference = SharedLinkParser.Parse(text, OwnHosts(catalogShareOptions.Value));
        if (reference is null)
        {
            return new SharedLinkResolution(SharedLinkResolutionStatus.Unsupported, null, null, []);
        }

        var language = contentLocale;
        var query = reference.Title;
        SharedLinkCandidate? exact = reference switch
        {
            { CatalogId: { } catalogId } => await FromCatalogAsync(reference.Kind, catalogId, language, cancellationToken),
            { ImdbId: { } imdbId } => await FromMatchAsync(
                await lookup.FindByImdbIdAsync(imdbId, cancellationToken), SharedLinkConfidence.Exact, language, cancellationToken),
            { TmdbId: { } tmdbId } => await MaterializeAsync(
                reference.Kind == ImportItemKind.Show ? SharedLinkCandidateKind.Tv : SharedLinkCandidateKind.Movie,
                tmdbId,
                SharedLinkConfidence.Exact,
                language,
                cancellationToken),
            _ => null,
        };

        if (exact is not null)
        {
            return new SharedLinkResolution(SharedLinkResolutionStatus.Matched, reference.Source, exact.Title, [exact]);
        }

        if (reference.Title is null)
        {
            return new SharedLinkResolution(SharedLinkResolutionStatus.NotFound, reference.Source, null, []);
        }

        var matcher = new ImportTitleMatcher(lookup);
        var titled = await matcher.MatchAsync(new ImportItem(reference.Kind, reference.Title, reference.Year), language, cancellationToken);
        if (titled is null && reference.FallbackTitle is not null)
        {
            titled = await matcher.MatchAsync(new ImportItem(reference.Kind, reference.FallbackTitle), language, cancellationToken);
        }

        var high = await FromMatchAsync(titled, SharedLinkConfidence.High, language, cancellationToken);
        if (high is not null)
        {
            return new SharedLinkResolution(SharedLinkResolutionStatus.Matched, reference.Source, query, [high]);
        }

        var candidates = await SearchCandidatesAsync(reference, language, cancellationToken);
        return new SharedLinkResolution(
            candidates.Count > 0 ? SharedLinkResolutionStatus.Candidates : SharedLinkResolutionStatus.NotFound,
            reference.Source,
            query,
            candidates);
    }

    /// <summary>Hosts of our own share links: the canonical web host and the app-open host.</summary>
    internal static IReadOnlyCollection<string> OwnHosts(CatalogShareOptions options)
    {
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var baseUrl in new[] { options.PublicWebBaseUrl, CatalogShareWebUrls.ResolveAppOpenWebBaseUrl(options) })
        {
            if (Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri) && uri.IdnHost.Length > 0)
            {
                hosts.Add(uri.IdnHost);
            }
        }

        return hosts;
    }

    private async Task<SharedLinkCandidate?> FromCatalogAsync(
        ImportItemKind kind,
        Guid id,
        string language,
        CancellationToken cancellationToken)
    {
        try
        {
            if (kind == ImportItemKind.Show)
            {
                var show = await getTvShowById.GetByIdAsync(id, language, cancellationToken);
                return new SharedLinkCandidate(
                    SharedLinkCandidateKind.Tv, show.Id, show.Title, show.FirstAirDate?.Year, show.PosterPath, SharedLinkConfidence.Exact);
            }

            var movie = await getMovieById.GetByIdAsync(id, language, cancellationToken);
            return new SharedLinkCandidate(
                SharedLinkCandidateKind.Movie, movie.Id, movie.Title, movie.ReleaseDate?.Year, movie.PosterPath, SharedLinkConfidence.Exact);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    private async Task<SharedLinkCandidate?> FromMatchAsync(
        ImportMatch? match,
        SharedLinkConfidence confidence,
        string language,
        CancellationToken cancellationToken)
    {
        if (match is null || lookup.GetTmdbId(match.ExternalId) is not { } tmdbId)
        {
            return null;
        }

        // An IMDb episode id resolves to its show.
        var kind = match.Kind is ImportItemKind.Show or ImportItemKind.Episode
            ? SharedLinkCandidateKind.Tv
            : SharedLinkCandidateKind.Movie;
        return await MaterializeAsync(kind, tmdbId, confidence, language, cancellationToken);
    }

    private async Task<SharedLinkCandidate?> MaterializeAsync(
        SharedLinkCandidateKind kind,
        int tmdbId,
        SharedLinkConfidence confidence,
        string language,
        CancellationToken cancellationToken)
    {
        try
        {
            if (kind == SharedLinkCandidateKind.Tv)
            {
                var show = await getTvShowByTmdbId.GetAsync(tmdbId, language, cancellationToken);
                return new SharedLinkCandidate(kind, show.Id, show.Title, show.FirstAirDate?.Year, show.PosterPath, confidence);
            }

            var movie = await getMovieByTmdbId.GetAsync(tmdbId, language, cancellationToken);
            return new SharedLinkCandidate(kind, movie.Id, movie.Title, movie.ReleaseDate?.Year, movie.PosterPath, confidence);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Closest search results when no title matched exactly: same-title and same-year results first, then
    /// provider order. Only these few are imported, the same as opening them from search would do.
    /// </summary>
    private async Task<IReadOnlyList<SharedLinkCandidate>> SearchCandidatesAsync(
        SharedLinkReference reference,
        string language,
        CancellationToken cancellationToken)
    {
        var title = reference.FallbackTitle ?? reference.Title!;
        var wanted = ImportTitleMatcher.Normalize(title);
        var kinds = reference.Kind switch
        {
            ImportItemKind.Movie => new[] { ImportItemKind.Movie },
            ImportItemKind.Show => [ImportItemKind.Show],
            _ => [ImportItemKind.Movie, ImportItemKind.Show],
        };

        var scored = new List<(ImportItemKind Kind, ImportTitleCandidate Candidate, int Score, int Order)>();
        for (var kindIndex = 0; kindIndex < kinds.Length; kindIndex++)
        {
            var kind = kinds[kindIndex];
            var results = await lookup.SearchAsync(kind, title, language, cancellationToken);
            // Movie and show results interleave, so neither kind crowds the other out at equal score.
            var order = kindIndex;
            foreach (var candidate in results.Take(SearchProbe))
            {
                var score = 0;
                if (ImportTitleMatcher.Normalize(candidate.Title) == wanted
                    || (candidate.OriginalTitle is not null && ImportTitleMatcher.Normalize(candidate.OriginalTitle) == wanted))
                {
                    score += 2;
                }

                if (reference.Year is { } year && candidate.Year is { } other && Math.Abs(other - year) <= 1)
                {
                    score += 1;
                }

                scored.Add((kind, candidate, score, order));
                order += kinds.Length;
            }
        }

        var picked = new List<SharedLinkCandidate>(MaxCandidates);
        var seen = new HashSet<Guid>();
        foreach (var item in scored.OrderByDescending(item => item.Score).ThenBy(item => item.Order))
        {
            if (picked.Count == MaxCandidates)
            {
                break;
            }

            if (lookup.GetTmdbId(item.Candidate.ExternalId) is not { } tmdbId)
            {
                continue;
            }

            var candidate = await MaterializeAsync(
                item.Kind == ImportItemKind.Show ? SharedLinkCandidateKind.Tv : SharedLinkCandidateKind.Movie,
                tmdbId,
                SharedLinkConfidence.Low,
                language,
                cancellationToken);
            if (candidate is not null && seen.Add(candidate.Id))
            {
                picked.Add(candidate);
            }
        }

        return picked;
    }
}
