using System.Globalization;
using System.Text.Json;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>schema.org JSON-LD (Movie or TVSeries) for a public catalog page.</summary>
internal static class CatalogStructuredData
{
    private const double RatingScaleMax = 10;

    /// <summary>
    /// Returns a JSON string that is safe inside a script element: the default encoder escapes
    /// <c>&lt;</c>, <c>&gt;</c> and <c>&amp;</c>, so a title cannot close the tag.
    /// </summary>
    internal static string Build(CatalogPublicSharePageModel model, string? imageUrl)
    {
        var data = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = model.ContentKind == CatalogShareContentKind.Movie ? "Movie" : "TVSeries",
            ["name"] = model.Title,
            ["url"] = model.CanonicalPageUrl,
        };

        if (!string.IsNullOrWhiteSpace(model.OriginalTitle)
            && !string.Equals(model.OriginalTitle, model.Title, StringComparison.Ordinal))
        {
            data["alternateName"] = model.OriginalTitle;
        }

        if (!string.IsNullOrWhiteSpace(model.Overview))
        {
            data["description"] = model.Overview;
        }

        if (!string.IsNullOrEmpty(imageUrl))
        {
            data["image"] = imageUrl;
        }

        if (model.ReleaseDate is { } releaseDate)
        {
            data["datePublished"] = releaseDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (model.Genres.Count > 0)
        {
            data["genre"] = model.Genres;
        }

        if (model.ContentKind == CatalogShareContentKind.Movie && model.RuntimeMinutes is > 0)
        {
            data["duration"] = $"PT{model.RuntimeMinutes.Value.ToString(CultureInfo.InvariantCulture)}M";
        }

        // Google needs a vote count with the rating; a rating alone is not eligible, so it is left out.
        if (model.VoteAverage is > 0 && model.VoteCount > 0)
        {
            data["aggregateRating"] = new Dictionary<string, object>
            {
                ["@type"] = "AggregateRating",
                ["ratingValue"] = Math.Round((double)model.VoteAverage.Value, 1),
                ["bestRating"] = RatingScaleMax,
                ["worstRating"] = 0,
                ["ratingCount"] = model.VoteCount,
            };
        }

        return JsonSerializer.Serialize(data);
    }
}
