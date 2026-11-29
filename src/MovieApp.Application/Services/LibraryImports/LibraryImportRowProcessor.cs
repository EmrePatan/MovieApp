using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Caching;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Caching;
using MovieApp.Application.Services.Keywords;
using MovieApp.Application.Services.TvShows;
using MovieApp.Application.Services.WatchHistory;

namespace MovieApp.Application.Services.LibraryImports;

public interface ILibraryImportRowProcessor
{
    /// <summary>
    /// Matches rows and, unless it is a dry run, writes what is missing. Rows and matches come from
    /// the server's own parser and search, never straight from a client.
    /// </summary>
    Task<IReadOnlyList<ImportItemResult>> ProcessAsync(
        Guid userId,
        IReadOnlyList<ImportEntry> entries,
        string language,
        bool dryRun,
        CancellationToken cancellationToken = default);
}

public sealed partial class LibraryImportRowProcessor(
    IImportCatalogLookup lookup,
    ILibraryImportRepository importRepository,
    IMovieRepository movieRepository,
    ITvShowRepository tvShowRepository,
    IMovieDataProvider movieDataProvider,
    ITvShowDataProvider tvShowDataProvider,
    ICatalogProviderUpsertService catalogUpsertService,
    IRegularSeasonEpisodeIngestionService episodeIngestionService,
    ITvShowSeasonSummaryHydrator seasonSummaryHydrator,
    ISeasonRepository seasonRepository,
    IUserAnalyticsCacheInvalidator analyticsCacheInvalidator,
    ILogger<LibraryImportRowProcessor> logger,
    IServiceScopeFactory? analyticsScopeFactory = null) : ILibraryImportRowProcessor
{
    private readonly HashSet<Guid> _completedShows = [];

    public async Task<IReadOnlyList<ImportItemResult>> ProcessAsync(
        Guid userId,
        IReadOnlyList<ImportEntry> entries,
        string language,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        var matcher = new ImportTitleMatcher(lookup);
        var results = new List<ImportItemResult>(entries.Count);
        var changed = false;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await ProcessRowAsync(userId, entry, matcher, language, dryRun, cancellationToken);

            changed |= result.Status == ImportItemStatus.Imported;
            results.Add(result);
        }

        if (changed)
        {
            await BackgroundAnalyticsInvalidation.RunAsync(
                analyticsCacheInvalidator,
                analyticsScopeFactory,
                userId,
                cancellationToken);
        }

        return results;
    }

    private async Task<ImportItemResult> ProcessRowAsync(
        Guid userId,
        ImportEntry entry,
        ImportTitleMatcher matcher,
        string language,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        // The second attempt covers a lost insert race: by then the other writer's row exists.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var match = entry.Match ?? await matcher.MatchAsync(entry.Item, language, cancellationToken);
                if (match is null)
                {
                    return new ImportItemResult(ImportItemStatus.NotFound);
                }

                return dryRun
                    ? new ImportItemResult(ImportItemStatus.Matched, match)
                    : await WriteAsync(userId, entry.Item, match, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // One broken row must not lose the rest of the batch.
                importRepository.DiscardPendingChanges();
                if (attempt >= 2)
                {
                    LogRowFailed(logger, exception);
                    return new ImportItemResult(ImportItemStatus.Failed);
                }
            }
        }
    }

    private async Task<ImportItemResult> WriteAsync(
        Guid userId,
        ImportItem item,
        ImportMatch match,
        CancellationToken cancellationToken)
    {
        var watched = false;
        var rated = false;
        var listed = false;

        if (match.Kind == ImportItemKind.Movie)
        {
            if (await EnsureMovieAsync(match.ExternalId, cancellationToken) is not { } movieId)
            {
                return new ImportItemResult(ImportItemStatus.NotFound);
            }

            if (item.Watched)
            {
                watched = await importRepository.AddWatchedMovieAsync(userId, movieId, item.WatchedOn, cancellationToken);
            }

            if (item.Rating is { } score)
            {
                rated = await importRepository.AddRatingAsync(
                    userId, ImportRatingTarget.Movie, movieId, score, cancellationToken);
            }

            if (item.Watchlist)
            {
                listed = await importRepository.AddToNamedWatchlistAsync(
                    userId, WatchlistName(item), movieId, null, cancellationToken);
            }
        }
        else
        {
            if (await EnsureTvShowAsync(match.ExternalId, cancellationToken) is not { } tvShowId)
            {
                return new ImportItemResult(ImportItemStatus.NotFound);
            }

            if (match.Kind == ImportItemKind.Episode)
            {
                await TryCompleteEpisodeListAsync(tvShowId, cancellationToken);

                if (await EnsureEpisodeAsync(tvShowId, match, cancellationToken) is not { } episodeId)
                {
                    return new ImportItemResult(ImportItemStatus.NotFound);
                }

                if (item.Watched)
                {
                    watched = await importRepository.AddWatchedEpisodeAsync(
                        userId, episodeId, item.WatchedOn, cancellationToken);
                }

                if (item.Rating is { } episodeScore)
                {
                    rated = await importRepository.AddRatingAsync(
                        userId, ImportRatingTarget.Episode, episodeId, episodeScore, cancellationToken);
                }
            }
            else
            {
                // A show-level row never marks episodes: the export does not say which were seen.
                if (item.Rating is { } showScore)
                {
                    rated = await importRepository.AddRatingAsync(
                        userId, ImportRatingTarget.TvShow, tvShowId, showScore, cancellationToken);
                }

                if (item.Watchlist)
                {
                    listed = await importRepository.AddToNamedWatchlistAsync(
                        userId, WatchlistName(item), null, tvShowId, cancellationToken);
                }
            }
        }

        var status = watched || rated || listed
            ? ImportItemStatus.Imported
            : ImportItemStatus.AlreadyInLibrary;
        return new ImportItemResult(status, match, watched, rated, listed);
    }

    private static string WatchlistName(ImportItem item) =>
        item.TvdbId is not null
            ? "TV Time Watchlist"
            : item.ImdbId is null
                ? "Letterboxd Watchlist"
                : "IMDb Watchlist";

    /// <summary>
    /// Lists and search results leave summary-only rows behind (no runtime, no extras). Statistics
    /// need the full title, so such a row is completed the same way its detail page would do it.
    /// </summary>
    private async Task<Guid?> EnsureMovieAsync(string externalId, CancellationToken cancellationToken)
    {
        var existing = lookup.GetTmdbId(externalId) is { } tmdbId
            ? await movieRepository.GetByTmdbIdAsync(tmdbId, cancellationToken)
            : null;
        if (existing is { DetailExtrasJson: not null })
        {
            return existing.Id;
        }

        var details = await movieDataProvider.GetMovieAsync(externalId, cancellationToken: cancellationToken);
        if (details is null)
        {
            return existing?.Id;
        }

        var movie = await catalogUpsertService.UpsertMovieFromProviderAsync(
            details, cancellationToken: cancellationToken);
        return movie.Id;
    }

    private async Task<Guid?> EnsureTvShowAsync(string externalId, CancellationToken cancellationToken)
    {
        var existing = lookup.GetTmdbId(externalId) is { } tmdbId
            ? await tvShowRepository.GetByTmdbIdAsync(tmdbId, cancellationToken)
            : null;
        if (existing is { DetailExtrasJson: not null })
        {
            return existing.Id;
        }

        var details = await tvShowDataProvider.GetTvShowAsync(externalId, cancellationToken: cancellationToken);
        if (details is null)
        {
            return existing?.Id;
        }

        var show = await catalogUpsertService.UpsertTvShowFromProviderAsync(
            details, cancellationToken: cancellationToken);
        return show.Id;
    }

    /// <summary>
    /// "Continue watching" and progress only see stored episodes. With just the imported season
    /// stored, a show whose first season was finished would look finished, so every regular
    /// season is fetched, as happens when an episode is marked in the app.
    /// </summary>
    private async Task TryCompleteEpisodeListAsync(Guid tvShowId, CancellationToken cancellationToken)
    {
        if (_completedShows.Contains(tvShowId))
        {
            return;
        }

        try
        {
            var show = (await seasonSummaryHydrator.EnsureSeasonSummariesAsync(tvShowId, cancellationToken)).TvShow;
            var stored = await seasonRepository.GetRegularSeasonNumbersWithEpisodesAsync(tvShowId, cancellationToken);
            var missing = show.Seasons
                .Where(season => season.SeasonNumber >= 1
                    && season.EpisodeCount != 0
                    && !stored.Contains(season.SeasonNumber))
                .Select(season => season.SeasonNumber)
                .Order()
                .ToList();
            await episodeIngestionService.IngestMissingSeasonsAsync(tvShowId, missing, cancellationToken);
            _completedShows.Add(tvShowId);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The imported episode can still be written; opening the show fills in the rest.
            importRepository.DiscardPendingChanges();
            LogSeasonListIncomplete(logger, exception);
        }
    }

    private async Task<Guid?> EnsureEpisodeAsync(
        Guid tvShowId,
        ImportMatch match,
        CancellationToken cancellationToken)
    {
        var seasonNumber = match.SeasonNumber!.Value;
        var episodeNumber = match.EpisodeNumber!.Value;

        var episodeId = await importRepository.FindEpisodeIdAsync(
            tvShowId, seasonNumber, episodeNumber, cancellationToken);
        if (episodeId is not null)
        {
            return episodeId;
        }

        await episodeIngestionService.IngestMissingSeasonsAsync(tvShowId, [seasonNumber], cancellationToken);
        return await importRepository.FindEpisodeIdAsync(tvShowId, seasonNumber, episodeNumber, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A library import row failed.")]
    private static partial void LogRowFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An imported show's season list could not be completed.")]
    private static partial void LogSeasonListIncomplete(ILogger logger, Exception exception);
}
