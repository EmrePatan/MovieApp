using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Configuration;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.TvShows;
using MovieApp.Application.Services.CatalogShare;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Application.Services.Movies;
using MovieApp.Application.Services.ShareIntake;
using MovieApp.Application.Services.TvShows;
using MovieApp.Domain.Entities;

namespace MovieApp.UnitTests.ShareIntake;

public sealed class SharedLinkResolverTests
{
    private const string Locale = "en-US";
    private readonly StubLookup _lookup = new();
    private readonly StubCatalog _catalog = new();

    private SharedLinkResolver CreateResolver() => new(
        _lookup,
        _catalog,
        _catalog,
        _catalog,
        _catalog,
        Options.Create(new CatalogShareOptions { PublicWebBaseUrl = "https://moviecaveapp.com" }));

    [Fact]
    public async Task ImdbLinkMatchesByIdAndImportsThroughTmdb()
    {
        _lookup.Imdb["tt0113277"] = new ImportMatch(ImportItemKind.Movie, "tmdb-949", "Heat", 1995);
        _catalog.AddMovie(949, "Heat", 1995);

        var result = await CreateResolver().ResolveAsync("https://m.imdb.com/title/tt0113277/", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Matched, result.Status);
        Assert.Equal(SharedLinkSource.Imdb, result.Source);
        var candidate = Assert.Single(result.Candidates);
        Assert.Equal((SharedLinkCandidateKind.Movie, "Heat", 1995, SharedLinkConfidence.Exact),
            (candidate.Kind, candidate.Title, candidate.Year, candidate.Confidence));
        Assert.Equal([949], _catalog.MovieTmdbRequests);
    }

    [Fact]
    public async Task ImdbEpisodeResolvesToItsShow()
    {
        _lookup.Imdb["tt0959621"] = new ImportMatch(ImportItemKind.Episode, "tmdb-1396", "Pilot", 2008, 1, 1);
        _catalog.AddShow(1396, "Breaking Bad", 2008);

        var result = await CreateResolver().ResolveAsync("https://www.imdb.com/title/tt0959621/", Locale);

        Assert.Equal(SharedLinkCandidateKind.Tv, Assert.Single(result.Candidates).Kind);
    }

    [Fact]
    public async Task TmdbTvLinkImportsTheShow()
    {
        _catalog.AddShow(1396, "Breaking Bad", 2008);

        var result = await CreateResolver().ResolveAsync("https://www.themoviedb.org/tv/1396-breaking-bad", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Matched, result.Status);
        Assert.Equal("Breaking Bad", Assert.Single(result.Candidates).Title);
        Assert.Empty(_catalog.MovieTmdbRequests);
    }

    [Fact]
    public async Task OwnLinkReadsTheCatalogWithoutTheProvider()
    {
        var id = _catalog.AddMovie(949, "Heat", 1995);

        var result = await CreateResolver().ResolveAsync(
            $"https://moviecaveapp.com/movie/{CatalogPathSegment.Build("Heat", 1995, id)}", Locale);

        Assert.Equal(id, Assert.Single(result.Candidates).Id);
        Assert.Empty(_catalog.MovieTmdbRequests);
    }

    [Fact]
    public async Task UnknownOwnLinkIsNotFound()
    {
        var result = await CreateResolver().ResolveAsync($"https://moviecaveapp.com/tv/{Guid.NewGuid():D}", Locale);

        Assert.Equal(SharedLinkResolutionStatus.NotFound, result.Status);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public async Task LetterboxdSlugMatchesExactTitleAndYear()
    {
        _lookup.Titles["movie|en-US"] =
        [
            new ImportTitleCandidate("tmdb-841", "Dune", null, 1984),
            new ImportTitleCandidate("tmdb-438631", "Dune", null, 2021),
        ];
        _catalog.AddMovie(438631, "Dune", 2021);

        var result = await CreateResolver().ResolveAsync("https://letterboxd.com/film/dune-2021/", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Matched, result.Status);
        var candidate = Assert.Single(result.Candidates);
        Assert.Equal((2021, SharedLinkConfidence.High), (candidate.Year, candidate.Confidence));
        Assert.Equal("dune", result.Query);
    }

    [Fact]
    public async Task TitleEndingInAYearFallsBackToTheWholeSlug()
    {
        _lookup.Titles["movie|en-US"] = [new ImportTitleCandidate("tmdb-335984", "Blade Runner 2049", null, 2017)];
        _catalog.AddMovie(335984, "Blade Runner 2049", 2017);

        var result = await CreateResolver().ResolveAsync("https://letterboxd.com/film/blade-runner-2049/", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Matched, result.Status);
        Assert.Equal("Blade Runner 2049", Assert.Single(result.Candidates).Title);
    }

    [Fact]
    public async Task NoExactTitleGivesAtMostThreeCandidatesBestFirst()
    {
        _lookup.Titles["movie|en-US"] =
        [
            new ImportTitleCandidate("tmdb-1", "Heat Wave", null, 1990),
            new ImportTitleCandidate("tmdb-2", "Heatwave", null, 1995),
            new ImportTitleCandidate("tmdb-3", "In the Heat of the Night", null, 1967),
            new ImportTitleCandidate("tmdb-4", "The Heat", null, 2013),
        ];
        _lookup.Titles["show|en-US"] = [new ImportTitleCandidate("tmdb-5", "Heat Seekers", null, 1995)];
        for (var id = 1; id <= 4; id++)
        {
            _catalog.AddMovie(id, _lookup.Titles["movie|en-US"][id - 1].Title, _lookup.Titles["movie|en-US"][id - 1].Year);
        }

        _catalog.AddShow(5, "Heat Seekers", 1995);

        var result = await CreateResolver().ResolveAsync("Heatt (1995)", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Candidates, result.Status);
        Assert.Equal(SharedLinkResolver.MaxCandidates, result.Candidates.Count);
        Assert.All(result.Candidates, candidate => Assert.Equal(SharedLinkConfidence.Low, candidate.Confidence));
        // Same-year results first, movie and show results interleaved, then provider order.
        Assert.Equal(["Heat Seekers", "Heatwave", "Heat Wave"], result.Candidates.Select(candidate => candidate.Title));
        Assert.Equal("Heatt", result.Query);
    }

    [Fact]
    public async Task CandidateThatCannotBeImportedIsSkipped()
    {
        _lookup.Titles["movie|en-US"] =
        [
            new ImportTitleCandidate("tmdb-1", "Gone Movie", null, 1990),
            new ImportTitleCandidate("tmdb-2", "Kept Movie", null, 1991),
        ];
        _catalog.AddMovie(2, "Kept Movie", 1991);

        var result = await CreateResolver().ResolveAsync("Some Movie", Locale);

        Assert.Equal("Kept Movie", Assert.Single(result.Candidates).Title);
    }

    [Fact]
    public async Task NothingFoundKeepsTheQueryForSearch()
    {
        var result = await CreateResolver().ResolveAsync("Completely Unknown Film (2001)", Locale);

        Assert.Equal(SharedLinkResolutionStatus.NotFound, result.Status);
        Assert.Equal("Completely Unknown Film", result.Query);
        Assert.Equal(SharedLinkSource.Text, result.Source);
    }

    [Fact]
    public async Task ShortLinkAloneIsUnsupported()
    {
        var result = await CreateResolver().ResolveAsync("https://boxd.it/hTha", Locale);

        Assert.Equal(SharedLinkResolutionStatus.Unsupported, result.Status);
        Assert.Null(result.Query);
        Assert.Empty(_lookup.Searches);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmptyTextIsRejected(string text)
    {
        await Assert.ThrowsAsync<ValidationException>(() => CreateResolver().ResolveAsync(text, Locale));
    }

    [Fact]
    public async Task TooLongTextIsRejected()
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            CreateResolver().ResolveAsync(new string('a', SharedLinkParser.MaxTextLength + 1), Locale));
    }

    [Fact]
    public void OwnHostsComeFromTheShareOptions()
    {
        var hosts = SharedLinkResolver.OwnHosts(new CatalogShareOptions
        {
            PublicWebBaseUrl = "https://moviecaveapp.com",
        });

        Assert.Equal(["moviecaveapp.com", "open.moviecaveapp.com"], hosts.Order());
        Assert.Empty(SharedLinkResolver.OwnHosts(new CatalogShareOptions()));
    }

    private sealed class StubLookup : IImportCatalogLookup
    {
        public Dictionary<string, ImportMatch> Imdb { get; } = [];

        public Dictionary<string, ImportTitleCandidate[]> Titles { get; } = [];

        public List<string> Searches { get; } = [];

        public int? GetTmdbId(string externalId) =>
            externalId.StartsWith("tmdb-", StringComparison.Ordinal) ? int.Parse(externalId[5..], System.Globalization.CultureInfo.InvariantCulture) : null;

        public string ToExternalId(int tmdbId) => $"tmdb-{tmdbId}";

        public Task<ImportMatch?> FindByImdbIdAsync(string imdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Imdb.GetValueOrDefault(imdbId));

        public Task<ImportMatch?> FindByTvdbIdAsync(int tvdbId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ImportMatch?>(null);

        public Task<IReadOnlyList<ImportTitleCandidate>> SearchAsync(
            ImportItemKind kind,
            string query,
            string language,
            CancellationToken cancellationToken = default)
        {
            Searches.Add(query);
            return Task.FromResult<IReadOnlyList<ImportTitleCandidate>>(
                Titles.GetValueOrDefault($"{kind.ToString().ToLowerInvariant()}|{language}") ?? []);
        }

        public Task<IReadOnlyList<ImportEpisodeCandidate>> GetSeasonEpisodesAsync(
            string showExternalId,
            int seasonNumber,
            string language,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ImportEpisodeCandidate>>([]);
    }

    /// <summary>The four catalog services, keyed by TMDB id and catalog id.</summary>
    private sealed class StubCatalog :
        IGetMovieByIdService, IGetTvShowByIdService, IGetMovieByTmdbIdService, IGetTvShowByTmdbIdService
    {
        private readonly Dictionary<int, MovieDetailsResult> _moviesByTmdb = [];
        private readonly Dictionary<int, TvShowDetailsResult> _showsByTmdb = [];

        public List<int> MovieTmdbRequests { get; } = [];

        public Guid AddMovie(int tmdbId, string title, int? year)
        {
            var movie = new MovieDetailsResult(
                Guid.NewGuid(), tmdbId, null, null, title, null, null,
                year is { } y ? new DateOnly(y, 1, 1) : null, null, $"/p{tmdbId}.jpg", null, null, 0, 0,
                [], [], null, true, false, false);
            _moviesByTmdb[tmdbId] = movie;
            return movie.Id;
        }

        public Guid AddShow(int tmdbId, string title, int? year)
        {
            var show = new TvShowDetailsResult(
                Guid.NewGuid(), tmdbId, null, null, title, null, null,
                year is { } y ? new DateOnly(y, 1, 1) : null, null, $"/s{tmdbId}.jpg", null, null, 0, 0,
                "Ended", [], [], [], false);
            _showsByTmdb[tmdbId] = show;
            return show.Id;
        }

        Task<MovieDetailsResult> IGetMovieByTmdbIdService.GetAsync(int tmdbId, CancellationToken cancellationToken) =>
            ((IGetMovieByTmdbIdService)this).GetAsync(tmdbId, Locale, cancellationToken);

        Task<MovieDetailsResult> IGetMovieByTmdbIdService.GetAsync(int tmdbId, string contentLocale, CancellationToken cancellationToken)
        {
            MovieTmdbRequests.Add(tmdbId);
            return _moviesByTmdb.TryGetValue(tmdbId, out var movie)
                ? Task.FromResult(movie)
                : throw new NotFoundException("missing");
        }

        Task<TvShowDetailsResult> IGetTvShowByTmdbIdService.GetAsync(int tmdbId, CancellationToken cancellationToken) =>
            ((IGetTvShowByTmdbIdService)this).GetAsync(tmdbId, Locale, cancellationToken);

        Task<TvShowDetailsResult> IGetTvShowByTmdbIdService.GetAsync(int tmdbId, string contentLocale, CancellationToken cancellationToken) =>
            _showsByTmdb.TryGetValue(tmdbId, out var show)
                ? Task.FromResult(show)
                : throw new NotFoundException("missing");

        public Task<MovieDetailsResult> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            GetByIdAsync(id, Locale, cancellationToken);

        public Task<MovieDetailsResult> GetByIdAsync(Guid id, Movie? prefetchedMovie, CancellationToken cancellationToken = default) =>
            GetByIdAsync(id, Locale, cancellationToken);

        public Task<MovieDetailsResult> GetByIdAsync(Guid id, string contentLocale, CancellationToken cancellationToken = default) =>
            _moviesByTmdb.Values.FirstOrDefault(movie => movie.Id == id) is { } movie
                ? Task.FromResult(movie)
                : throw new NotFoundException("missing");

        public Task<MovieDetailsResult> GetByIdAsync(Guid id, Movie? prefetchedMovie, string contentLocale, CancellationToken cancellationToken = default) =>
            GetByIdAsync(id, contentLocale, cancellationToken);

        Task<TvShowDetailsResult> IGetTvShowByIdService.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            ((IGetTvShowByIdService)this).GetByIdAsync(id, Locale, cancellationToken);

        Task<TvShowDetailsResult> IGetTvShowByIdService.GetByIdAsync(Guid id, string contentLocale, CancellationToken cancellationToken) =>
            _showsByTmdb.Values.FirstOrDefault(show => show.Id == id) is { } show
                ? Task.FromResult(show)
                : throw new NotFoundException("missing");
    }
}
