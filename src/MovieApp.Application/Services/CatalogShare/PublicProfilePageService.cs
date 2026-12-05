using System.Globalization;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Social;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.Insights;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Entities;

namespace MovieApp.Application.Services.CatalogShare;

public sealed class PublicProfilePageService(
    IPublicProfileReader reader,
    IInsightsV3Service insightsService,
    IOptions<CatalogShareOptions> catalogShareOptions) : IPublicProfilePageService
{
    private const int TopGenreCount = 3;

    public async Task<PublicProfilePageModel?> TryBuildPageAsync(
        string handle,
        string? acceptLanguageHeader,
        CancellationToken cancellationToken = default)
    {
        var profile = await reader.FindByHandleAsync(handle, cancellationToken);
        if (profile is null)
        {
            return null;
        }

        var options = catalogShareOptions.Value;
        var copy = PublicProfileWebCopy.Resolve(acceptLanguageHeader);
        var contentLocale = ContentLocaleResolver.ResolveFromAcceptLanguage(acceptLanguageHeader);

        // Film DNA is computed from watch history, so it follows "show watched" like the watched shelf.
        PublicProfileDnaModel? dna = null;
        if (profile.ShowWatched)
        {
            var insights = await insightsService.GetInsightsV3ForUserAsync(profile.UserId, "UTC", null, cancellationToken);
            var genres = insights.MovieDna.TopGenres
                .Take(TopGenreCount)
                .Select(genre => new PublicProfileGenreModel(
                    GenreLocalization.Localize(genre.Name, contentLocale),
                    genre.SharePercent))
                .ToList();
            if (genres.Count > 0)
            {
                dna = new PublicProfileDnaModel(
                    genres,
                    insights.MovieDna.WatchingMix.MovieSharePercent,
                    insights.MovieDna.WatchingMix.SeriesSharePercent);
            }
        }

        var shelves = profile.Shelves
            .Select(shelf => new PublicProfileShelfModel(
                PublicProfileShelfNames.All.First(entry => entry.Flag == shelf.Kind).Name,
                shelf.Items
                    .Select(item => new PublicWebCatalogCard(
                        item.Id,
                        item.Title,
                        item.Year,
                        item.VoteAverage,
                        item.PosterPath,
                        CatalogShareWebUrls.BuildCanonicalUrl(options, item.Type == "movie" ? "movie" : "tv", item.Id)))
                    .ToList()))
            .ToList();

        var title = string.Format(CultureInfo.InvariantCulture, copy.TitleFormat, profile.DisplayName);
        var description = BuildDescription(profile, dna, copy);

        return new PublicProfilePageModel(
            title,
            description,
            CatalogShareWebUrls.BuildProfileCanonicalUrl(options, profile.Handle),
            CatalogShareWebUrls.BuildProfileOgImageUrl(options, profile.Handle),
            CatalogShareWebUrls.BuildProfileAppOpenUrl(options, profile.Handle),
            profile.DisplayName,
            profile.Handle,
            profile.AvatarUrl,
            profile.FollowersCount,
            profile.FollowingCount,
            dna,
            shelves);
    }

    private static string BuildDescription(PublicProfileData profile, PublicProfileDnaModel? dna, PublicProfileWebCopy.Copy copy)
    {
        var parts = new List<string>
        {
            $"{profile.FollowersCount.ToString(CultureInfo.InvariantCulture)} {copy.Followers}",
        };
        if (dna is not null)
        {
            parts.Add($"{copy.FilmDna}: {string.Join(", ", dna.TopGenres.Select(genre => genre.Name))}");
        }

        return string.Join(" · ", parts);
    }
}
