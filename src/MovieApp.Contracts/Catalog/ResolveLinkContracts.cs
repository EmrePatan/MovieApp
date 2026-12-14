namespace MovieApp.Contracts.Catalog;

/// <param name="Text">A shared link, a title such as "Heat (1995)", or share text holding either.</param>
public sealed record ResolveLinkRequest(string? Text);

/// <param name="Status">matched, candidates, notFound or unsupported.</param>
/// <param name="Source">text, catalog, imdb, tmdb, letterboxd or justwatch; null when nothing was read.</param>
/// <param name="Query">The title read from the text, to start a search with when nothing matched.</param>
public sealed record ResolveLinkResponse(
    string Status,
    string? Source,
    string? Query,
    IReadOnlyList<ResolvedLinkCandidateResponse> Candidates);

/// <param name="Kind">movie or tv.</param>
/// <param name="Id">Catalog id, for the detail page and watchlists.</param>
/// <param name="Confidence">exact (by id), high (exact title) or low (a search result to confirm).</param>
public sealed record ResolvedLinkCandidateResponse(
    string Kind,
    Guid Id,
    string Title,
    int? Year,
    string? PosterPath,
    string Confidence);
