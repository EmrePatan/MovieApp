using MovieApp.Application.Models.WatchProviders;

namespace MovieApp.Application.Services.CatalogShare;

public enum CatalogShareContentKind
{
    Movie,
    TvShow,
}

/// <summary>One streaming service in the Turkey availability list. Only fields the public page prints.</summary>
public sealed record CatalogShareWatchProvider(
    string Name,
    IReadOnlyList<WatchProviderAvailabilityType> AvailabilityTypes);

public sealed record CatalogPublicSharePageModel(
    CatalogShareContentKind ContentKind,
    Guid ContentId,
    string Title,
    string? Overview,
    int? Year,
    IReadOnlyList<string> Genres,
    string? PosterPath,
    decimal? VoteAverage,
    string CanonicalPageUrl,
    string OpenInAppUrl,
    string? CanonicalSegment = null,
    int VoteCount = 0,
    DateOnly? ReleaseDate = null,
    int? RuntimeMinutes = null,
    string? OriginalTitle = null,
    IReadOnlyList<CatalogShareWatchProvider>? TurkeyWatchProviders = null);
