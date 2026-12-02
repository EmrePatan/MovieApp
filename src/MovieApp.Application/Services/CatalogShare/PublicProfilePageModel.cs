namespace MovieApp.Application.Services.CatalogShare;

public sealed record PublicProfileGenreModel(string Name, decimal SharePercent);

public sealed record PublicProfileDnaModel(
    IReadOnlyList<PublicProfileGenreModel> TopGenres,
    decimal MovieSharePercent,
    decimal SeriesSharePercent);

public sealed record PublicProfileShelfModel(
    string Key,
    IReadOnlyList<PublicWebCatalogCard> Items);

/// <summary>Everything the public profile page renders. Built only for a profile the member opted into.</summary>
public sealed record PublicProfilePageModel(
    string PageTitle,
    string PageDescription,
    string CanonicalPageUrl,
    string OgImageUrl,
    string OpenInAppUrl,
    string DisplayName,
    string Handle,
    string? AvatarUrl,
    int FollowersCount,
    int FollowingCount,
    PublicProfileDnaModel? Dna,
    IReadOnlyList<PublicProfileShelfModel> Shelves);
