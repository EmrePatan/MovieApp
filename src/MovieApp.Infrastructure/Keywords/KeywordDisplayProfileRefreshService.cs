using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Keywords;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.Keywords;
using MovieApp.Infrastructure.Persistence;
using MovieApp.Infrastructure.Persistence.Recommendations;
using Npgsql;
using NpgsqlTypes;

namespace MovieApp.Infrastructure.Keywords;

public sealed class KeywordDisplayProfileRefreshService(
    IDbContextFactory<ApplicationDbContext> dbContextFactory,
    KeywordDisplayProfileLoader loader,
    IOptions<KeywordDisplayProfileOptions> options,
    ILogger<KeywordDisplayProfileRefreshService> logger) : IKeywordDisplayProfileRefreshService
{
    public async Task<KeywordDisplayProfileRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            return new KeywordDisplayProfileRefreshResult(
                Succeeded: true,
                ProfilesWritten: 0,
                DisplayableCount: 0,
                DurationMilliseconds: 0,
                FailureReason: "disabled");
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var loadResult = await loader.LoadAsync(cancellationToken);
            if (loadResult is null)
            {
                return new KeywordDisplayProfileRefreshResult(
                    Succeeded: false,
                    ProfilesWritten: 0,
                    DisplayableCount: 0,
                    DurationMilliseconds: stopwatch.ElapsedMilliseconds,
                    FailureReason: "empty-load-result");
            }

            var now = DateTime.UtcNow;
            var profiles = new KeywordDisplayProfileColumns(loadResult.Rows.Count);
            var displayableCount = 0;

            foreach (var row in loadResult.Rows)
            {
                if (!loadResult.CanonicalNamesByKeywordId.TryGetValue(row.KeywordId, out var canonicalName))
                {
                    continue;
                }

                var quality = KeywordDisplayQualityEvaluator.Evaluate(
                    canonicalName,
                    row.DocumentFrequency,
                    loadResult.CatalogDocumentCount,
                    row.MovieTitleCount,
                    row.TvTitleCount,
                    options.Value);

                if (quality.Displayable)
                {
                    displayableCount++;
                }

                profiles.Add(row, quality.Displayable, quality.DisplayRank);
            }

            await using var strategyContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var executionStrategy = strategyContext.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async ct =>
            {
                await using var context = await dbContextFactory.CreateDbContextAsync(ct);
                await using var transaction = await context.Database.BeginTransactionAsync(ct);

                try
                {
                    await context.Database.ExecuteSqlRawAsync(
                        """TRUNCATE TABLE keyword_display_profiles;""",
                        ct);

                    // One set-based INSERT instead of ~21k tracked entities: the EF path held every
                    // profile in the change tracker during the nightly run and pushed the 512 MB API
                    // container into OOM kills (2026-11-29 and 2026-12-05, both at the 03:00 UTC run).
                    await context.Database.ExecuteSqlRawAsync(
                        InsertProfilesSql,
                        profiles.ToParameters(now),
                        ct);
                    await transaction.CommitAsync(ct);
                }
                catch
                {
                    await transaction.RollbackAsync(ct);
                    throw;
                }
            }, cancellationToken);

            stopwatch.Stop();
            KeywordDisplayProfileLogMessages.LogRefreshCompleted(
                logger,
                profiles.Count,
                displayableCount,
                stopwatch.ElapsedMilliseconds);

            return new KeywordDisplayProfileRefreshResult(
                Succeeded: true,
                ProfilesWritten: profiles.Count,
                DisplayableCount: displayableCount,
                DurationMilliseconds: stopwatch.ElapsedMilliseconds,
                FailureReason: null);
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            KeywordDisplayProfileLogMessages.LogRefreshFailed(logger, exception);
            return new KeywordDisplayProfileRefreshResult(
                Succeeded: false,
                ProfilesWritten: 0,
                DisplayableCount: 0,
                DurationMilliseconds: stopwatch.ElapsedMilliseconds,
                FailureReason: exception.Message);
        }
    }

    private const string InsertProfilesSql = """
        INSERT INTO keyword_display_profiles
          ("KeywordId", "DocumentFrequency", "MovieTitleCount", "TvTitleCount", "DisplayRank", "Displayable", "UpdatedAtUtc")
        SELECT p.keyword_id, p.document_frequency, p.movie_title_count, p.tv_title_count, p.display_rank, p.displayable, @updatedAtUtc
        FROM unnest(@keywordIds, @documentFrequencies, @movieTitleCounts, @tvTitleCounts, @displayRanks, @displayables)
          AS p(keyword_id, document_frequency, movie_title_count, tv_title_count, display_rank, displayable);
        """;

    /// <summary>Column arrays for the set-based insert; one compact array per column instead of one object per row.</summary>
    private sealed class KeywordDisplayProfileColumns(int capacity)
    {
        private readonly List<Guid> keywordIds = new(capacity);
        private readonly List<int> documentFrequencies = new(capacity);
        private readonly List<int> movieTitleCounts = new(capacity);
        private readonly List<int> tvTitleCounts = new(capacity);
        private readonly List<int> displayRanks = new(capacity);
        private readonly List<bool> displayables = new(capacity);

        public int Count => keywordIds.Count;

        public void Add(KeywordDisplayProfileCoverageRow row, bool displayable, int displayRank)
        {
            keywordIds.Add(row.KeywordId);
            documentFrequencies.Add(row.DocumentFrequency);
            movieTitleCounts.Add(row.MovieTitleCount);
            tvTitleCounts.Add(row.TvTitleCount);
            displayRanks.Add(displayRank);
            displayables.Add(displayable);
        }

        public object[] ToParameters(DateTime updatedAtUtc) =>
        [
            new NpgsqlParameter("keywordIds", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = keywordIds.ToArray() },
            new NpgsqlParameter("documentFrequencies", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = documentFrequencies.ToArray() },
            new NpgsqlParameter("movieTitleCounts", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = movieTitleCounts.ToArray() },
            new NpgsqlParameter("tvTitleCounts", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = tvTitleCounts.ToArray() },
            new NpgsqlParameter("displayRanks", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = displayRanks.ToArray() },
            new NpgsqlParameter("displayables", NpgsqlDbType.Array | NpgsqlDbType.Boolean) { Value = displayables.ToArray() },
            new NpgsqlParameter("updatedAtUtc", NpgsqlDbType.TimestampTz) { Value = updatedAtUtc },
        ];
    }
}
