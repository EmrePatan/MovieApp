namespace MovieApp.Infrastructure.Providers.Tmdb.TmdbModels;

internal sealed class TmdbFindResponseJson
{
    public List<TmdbImportResultJson> MovieResults { get; set; } = [];

    public List<TmdbImportResultJson> TvResults { get; set; } = [];

    public List<TmdbImportResultJson> TvEpisodeResults { get; set; } = [];
}

internal sealed class TmdbImportSearchResponseJson
{
    public List<TmdbImportResultJson> Results { get; set; } = [];
}

/// <summary>The fields shared by TMDB find and search results that imports need.</summary>
internal sealed class TmdbImportResultJson
{
    public int Id { get; set; }

    public string? Title { get; set; }

    public string? Name { get; set; }

    public string? OriginalTitle { get; set; }

    public string? OriginalName { get; set; }

    public string? ReleaseDate { get; set; }

    public string? FirstAirDate { get; set; }

    public string? AirDate { get; set; }

    public int ShowId { get; set; }

    public int SeasonNumber { get; set; }

    public int EpisodeNumber { get; set; }
}
