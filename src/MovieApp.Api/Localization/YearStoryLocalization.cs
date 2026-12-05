using MovieApp.Application.Models.CatalogFollows;
using MovieApp.Application.Models.Insights;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Enums;

namespace MovieApp.Api.Localization;

/// <summary>
/// Localizes the title and poster of the year-story rating outlier. Applied per request, so the
/// cached insights stay language independent.
/// </summary>
public static class YearStoryLocalization
{
    public static async Task<InsightsV3Result> ApplyAsync(
        InsightsV3Result insights,
        ISummaryLocalizationOverlayService overlayService,
        string contentLocale,
        CancellationToken cancellationToken)
    {
        if (insights.YourYear.Story?.RatingOutlier is not { } outlier)
        {
            return insights;
        }

        var isTv = string.Equals(outlier.ContentType, "tv", StringComparison.OrdinalIgnoreCase);
        // The overlay reads only the id, type, title and poster; the other fields are required by
        // the record and ignored.
        var localized = await overlayService.ApplyToUpcomingItemsAsync(
            [
                new CatalogUpcomingItemResult(
                    outlier.ContentId,
                    isTv ? CatalogContentType.Tv : CatalogContentType.Movie,
                    default,
                    outlier.Title,
                    outlier.PosterPath,
                    default,
                    IsFollowed: false)
            ],
            contentLocale,
            cancellationToken);

        return insights with
        {
            YourYear = insights.YourYear with
            {
                Story = insights.YourYear.Story with
                {
                    RatingOutlier = outlier with
                    {
                        Title = localized[0].Title,
                        PosterPath = localized[0].PosterPath
                    }
                }
            }
        };
    }
}
