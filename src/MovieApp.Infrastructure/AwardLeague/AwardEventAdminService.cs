using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Exceptions;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.AwardLeague;

public sealed class AwardEventAdminService(
    ApplicationDbContext dbContext,
    IAwardCatalogResolver catalog,
    IAwardScoringService scoring) : IAwardEventAdminService
{
    public const int MaxCategories = 120;

    public const int MaxNomineesPerCategory = 40;

    public async Task<AwardApplyReport> ApplyAsync(
        AwardEventDefinition definition,
        bool allowRemovingPicked,
        CancellationToken cancellationToken = default)
    {
        var slug = Validate(definition);
        var warnings = new List<string>();

        // Catalog imports talk to TMDB, so they run before the transaction.
        var links = new Dictionary<(string Category, string Nominee), NomineeLinks>();
        foreach (var category in definition.Categories)
        {
            foreach (var nominee in category.Nominees)
            {
                var key = AwardDefinitionJson.NomineeKey(nominee);
                links[(category.Key, key)] = await ResolveLinksAsync(category.Key, nominee, warnings, cancellationToken);
            }
        }

        var report = await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            var lockKey = $"award-event-slug:{slug}";
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                ct);

            var now = DateTime.UtcNow;
            var awardEvent = await dbContext.AwardEvents
                .AsSplitQuery()
            .Include(row => row.Categories)
                .ThenInclude(category => category.Nominees)
                .FirstOrDefaultAsync(row => row.Slug == slug, ct);
            var created = awardEvent is null;
            if (awardEvent is null)
            {
                awardEvent = new AwardEvent
                {
                    Id = Guid.NewGuid(),
                    Slug = slug,
                    Status = AwardEventStatus.Draft,
                    CreatedAtUtc = now,
                };
                dbContext.AwardEvents.Add(awardEvent);
            }

            awardEvent.Name = definition.Name.Trim();
            awardEvent.WikidataId = string.IsNullOrWhiteSpace(definition.WikidataId) ? null : definition.WikidataId.Trim();
            awardEvent.CeremonyAtUtc = AsUtc(definition.CeremonyAtUtc);
            awardEvent.PredictionsLockAtUtc = AsUtc(definition.PredictionsLockAtUtc);
            awardEvent.UpdatedAtUtc = now;

            var picked = created
                ? []
                : (await dbContext.AwardPredictions
                    .Where(prediction => prediction.EventId == awardEvent.Id)
                    .Select(prediction => prediction.NomineeId)
                    .Distinct()
                    .ToListAsync(ct)).ToHashSet();

            int categoriesAdded = 0, categoriesUpdated = 0, categoriesRemoved = 0;
            int nomineesAdded = 0, nomineesUpdated = 0, nomineesRemoved = 0;

            var wantedKeys = definition.Categories.Select(category => category.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var stale in awardEvent.Categories.Where(category => !wantedKeys.Contains(category.Key)).ToList())
            {
                if (!allowRemovingPicked && stale.Nominees.Any(nominee => picked.Contains(nominee.Id)))
                {
                    throw new ConflictException(
                        $"Category '{stale.Key}' has picks; pass --allow-removing-picked to remove it.",
                        "AwardCategoryHasPicks");
                }

                dbContext.AwardCategories.Remove(stale);
                categoriesRemoved++;
            }

            for (var categoryIndex = 0; categoryIndex < definition.Categories.Count; categoryIndex++)
            {
                var source = definition.Categories[categoryIndex];
                var category = awardEvent.Categories.FirstOrDefault(row => row.Key == source.Key);
                if (category is null)
                {
                    category = new AwardCategory { Id = Guid.NewGuid(), EventId = awardEvent.Id, Key = source.Key };
                    dbContext.AwardCategories.Add(category);
                    categoriesAdded++;
                }
                else if (category.Name != source.Name.Trim() || category.Points != source.Points || category.SortOrder != categoryIndex)
                {
                    categoriesUpdated++;
                }

                category.Name = source.Name.Trim();
                category.Points = source.Points;
                category.SortOrder = categoryIndex;

                var sourceByKey = source.Nominees
                    .Select((nominee, index) => (Key: AwardDefinitionJson.NomineeKey(nominee), Nominee: nominee, Index: index))
                    .ToList();
                var wantedNominees = sourceByKey.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
                foreach (var stale in category.Nominees.Where(nominee => !wantedNominees.Contains(nominee.Key)).ToList())
                {
                    if (!allowRemovingPicked && picked.Contains(stale.Id))
                    {
                        throw new ConflictException(
                            $"Nominee '{stale.Key}' in '{category.Key}' has picks; pass --allow-removing-picked to remove it.",
                            "AwardNomineeHasPicks");
                    }

                    dbContext.AwardNominees.Remove(stale);
                    nomineesRemoved++;
                }

                foreach (var (key, nomineeSource, index) in sourceByKey)
                {
                    var link = links[(source.Key, key)];
                    var nominee = category.Nominees.FirstOrDefault(row => row.Key == key);
                    if (nominee is null)
                    {
                        nominee = new AwardNominee { Id = Guid.NewGuid(), CategoryId = category.Id, Key = key };
                        dbContext.AwardNominees.Add(nominee);
                        nomineesAdded++;
                    }
                    else if (nominee.DisplayName != nomineeSource.DisplayName.Trim()
                        || nominee.Subtitle != Clean(nomineeSource.Subtitle)
                        || nominee.SortOrder != index
                        || nominee.MovieId != link.MovieId
                        || nominee.TvShowId != link.TvShowId
                        || nominee.PersonId != link.PersonId
                        || nominee.ForWorkMovieId != link.ForWorkMovieId
                        || nominee.ForWorkTvShowId != link.ForWorkTvShowId)
                    {
                        nomineesUpdated++;
                    }

                    nominee.DisplayName = nomineeSource.DisplayName.Trim();
                    nominee.Subtitle = Clean(nomineeSource.Subtitle);
                    nominee.SortOrder = index;
                    nominee.MovieId = link.MovieId;
                    nominee.TvShowId = link.TvShowId;
                    nominee.PersonId = link.PersonId;
                    nominee.ForWorkMovieId = link.ForWorkMovieId;
                    nominee.ForWorkTvShowId = link.ForWorkTvShowId;
                }
            }

            await dbContext.SaveChangesAsync(ct);
            return new AwardApplyReport(
                slug,
                created,
                categoriesAdded,
                categoriesUpdated,
                categoriesRemoved,
                nomineesAdded,
                nomineesUpdated,
                nomineesRemoved,
                warnings);
        }, cancellationToken);

        dbContext.ChangeTracker.Clear();
        return report;
    }

    public async Task<AwardWinnersReport> SetWinnersAsync(
        AwardWinnersDefinition winners,
        CancellationToken cancellationToken = default)
    {
        var slug = AwardLeagueService.NormalizeSlug(winners.Slug) ?? throw new ValidationException("A valid slug is required.");
        var eventId = await FindEventIdAsync(slug, cancellationToken);
        var rescore = false;

        var report = await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            var lockKey = AwardScoringService.EventLockKey(eventId);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                ct);

            var awardEvent = await dbContext.AwardEvents
                .AsSplitQuery()
            .Include(row => row.Categories)
                .ThenInclude(category => category.Nominees)
                .SingleAsync(row => row.Id == eventId, ct);
            EnsurePicksClosed(awardEvent);

            var winnersSet = 0;
            foreach (var entry in winners.Categories)
            {
                var key = entry.Key.Trim().ToLowerInvariant();
                var category = awardEvent.Categories.FirstOrDefault(row => row.Key == key)
                    ?? throw new ValidationException($"Unknown category '{entry.Key}'.");
                var wanted = entry.Nominees.Select(nominee => nominee.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
                var unknown = wanted.Where(nomineeKey => category.Nominees.All(nominee => nominee.Key != nomineeKey)).ToList();
                if (unknown.Count > 0)
                {
                    throw new ValidationException($"Unknown nominee(s) in '{key}': {string.Join(", ", unknown)}.");
                }

                foreach (var nominee in category.Nominees)
                {
                    nominee.IsWinner = wanted.Contains(nominee.Key);
                }

                winnersSet += wanted.Count;
            }

            awardEvent.UpdatedAtUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(ct);

            rescore = awardEvent.Status == AwardEventStatus.Scored;
            if (rescore)
            {
                await RequestScoringAsync(eventId, ct);
            }

            var withoutWinner = awardEvent.Categories
                .Where(category => category.Nominees.All(nominee => !nominee.IsWinner))
                .OrderBy(category => category.SortOrder)
                .Select(category => category.Key)
                .ToList();
            return new AwardWinnersReport(slug, winners.Categories.Count, winnersSet, withoutWinner);
        }, cancellationToken);

        dbContext.ChangeTracker.Clear();
        if (rescore)
        {
            // Already scored: members see the corrected result now. The request above makes the job
            // redo it if this process stops first.
            await scoring.ScoreEventAsync(eventId, cancellationToken);
        }

        return report;
    }

    public async Task OpenAsync(string slug, CancellationToken cancellationToken = default)
    {
        var normalized = AwardLeagueService.NormalizeSlug(slug) ?? throw new ValidationException("A valid slug is required.");
        var awardEvent = await dbContext.AwardEvents
            .AsSplitQuery()
            .Include(row => row.Categories)
            .ThenInclude(category => category.Nominees)
            .FirstOrDefaultAsync(row => row.Slug == normalized, cancellationToken)
            ?? throw new NotFoundException($"Award event '{normalized}' not found.");

        if (awardEvent.Status == AwardEventStatus.Open)
        {
            return;
        }

        if (awardEvent.Status != AwardEventStatus.Draft)
        {
            throw new ConflictException($"Event is {awardEvent.Status}; only a draft can be opened.");
        }

        if (awardEvent.PredictionsLockAtUtc <= DateTime.UtcNow)
        {
            throw new ValidationException("The lock time has passed; set a later predictionsLockAtUtc and apply first.");
        }

        if (awardEvent.Categories.Count == 0)
        {
            throw new ValidationException("The event has no categories.");
        }

        var thin = awardEvent.Categories.Where(category => category.Nominees.Count < 2).Select(category => category.Key).ToList();
        if (thin.Count > 0)
        {
            throw new ValidationException($"Categories with fewer than two nominees: {string.Join(", ", thin)}.");
        }

        awardEvent.Status = AwardEventStatus.Open;
        awardEvent.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task LockAsync(string slug, CancellationToken cancellationToken = default)
    {
        var normalized = AwardLeagueService.NormalizeSlug(slug) ?? throw new ValidationException("A valid slug is required.");
        var awardEvent = await dbContext.AwardEvents.FirstOrDefaultAsync(row => row.Slug == normalized, cancellationToken)
            ?? throw new NotFoundException($"Award event '{normalized}' not found.");
        if (awardEvent.Status is AwardEventStatus.Locked or AwardEventStatus.Scored)
        {
            return;
        }

        if (awardEvent.Status == AwardEventStatus.Draft)
        {
            throw new ConflictException("A draft was never open; nothing to lock.");
        }

        // The pick statement checks both status and time, so either change alone already stops picks.
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE award_events
            SET "Status" = {(int)AwardEventStatus.Locked},
                "PredictionsLockAtUtc" = LEAST("PredictionsLockAtUtc", now()),
                "UpdatedAtUtc" = now()
            WHERE "Id" = {awardEvent.Id} AND "Status" = {(int)AwardEventStatus.Open}
            """,
            cancellationToken);
    }

    public async Task<int> ScoreAsync(string slug, bool allowPartial, CancellationToken cancellationToken = default)
    {
        var normalized = AwardLeagueService.NormalizeSlug(slug) ?? throw new ValidationException("A valid slug is required.");
        var eventId = await FindEventIdAsync(normalized, cancellationToken);

        await dbContext.Database.ExecuteInRetriableTransactionAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            var lockKey = AwardScoringService.EventLockKey(eventId);
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                ct);

            var awardEvent = await dbContext.AwardEvents
                .AsSplitQuery()
            .Include(row => row.Categories)
                .ThenInclude(category => category.Nominees)
                .SingleAsync(row => row.Id == eventId, ct);
            EnsurePicksClosed(awardEvent);

            var missing = awardEvent.Categories
                .Where(category => category.Nominees.All(nominee => !nominee.IsWinner))
                .Select(category => category.Key)
                .ToList();
            if (missing.Count > 0 && !allowPartial)
            {
                throw new ValidationException(
                    $"No winner yet in: {string.Join(", ", missing)}. Enter them or pass --partial.");
            }

            awardEvent.Status = AwardEventStatus.Scored;
            awardEvent.UpdatedAtUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(ct);
            await RequestScoringAsync(eventId, ct);
        }, cancellationToken);

        dbContext.ChangeTracker.Clear();
        return await scoring.ScoreEventAsync(eventId, cancellationToken);
    }

    public async Task<IReadOnlyList<AwardEventStatusReport>> GetStatusAsync(
        string? slug,
        CancellationToken cancellationToken = default)
    {
        var normalized = slug is null ? null : AwardLeagueService.NormalizeSlug(slug);
        return await dbContext.AwardEvents.AsNoTracking()
            .Where(row => normalized == null || row.Slug == normalized)
            .OrderBy(row => row.CeremonyAtUtc)
            .Select(row => new AwardEventStatusReport(
                row.Slug,
                row.Name,
                row.Status.ToString(),
                row.CeremonyAtUtc,
                row.PredictionsLockAtUtc,
                row.Categories.Count,
                row.Categories.Sum(category => category.Nominees.Count),
                row.Categories.Count(category => category.Nominees.Any(nominee => nominee.IsWinner)),
                dbContext.AwardPredictions.Where(prediction => prediction.EventId == row.Id).Select(prediction => prediction.UserId).Distinct().Count(),
                dbContext.AwardPredictions.Count(prediction => prediction.EventId == row.Id),
                row.ScoredAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<AwardEventDefinition?> ExportAsync(string slug, CancellationToken cancellationToken = default)
    {
        var normalized = AwardLeagueService.NormalizeSlug(slug);
        var awardEvent = await dbContext.AwardEvents.AsNoTracking()
            .AsSplitQuery()
            .Include(row => row.Categories)
            .ThenInclude(category => category.Nominees)
            .FirstOrDefaultAsync(row => row.Slug == normalized, cancellationToken);
        if (awardEvent is null)
        {
            return null;
        }

        var movieIds = awardEvent.Categories.SelectMany(category => category.Nominees)
            .SelectMany(nominee => new[] { nominee.MovieId, nominee.ForWorkMovieId })
            .OfType<Guid>().Distinct().ToList();
        var showIds = awardEvent.Categories.SelectMany(category => category.Nominees)
            .SelectMany(nominee => new[] { nominee.TvShowId, nominee.ForWorkTvShowId })
            .OfType<Guid>().Distinct().ToList();
        var personIds = awardEvent.Categories.SelectMany(category => category.Nominees)
            .Select(nominee => nominee.PersonId).OfType<Guid>().Distinct().ToList();
        var movies = await dbContext.Movies.AsNoTracking().Where(movie => movieIds.Contains(movie.Id))
            .ToDictionaryAsync(movie => movie.Id, movie => movie.TmdbId, cancellationToken);
        var shows = await dbContext.TvShows.AsNoTracking().Where(show => showIds.Contains(show.Id))
            .ToDictionaryAsync(show => show.Id, show => show.TmdbId, cancellationToken);
        var people = await dbContext.People.AsNoTracking().Where(person => personIds.Contains(person.Id))
            .ToDictionaryAsync(person => person.Id, person => person.TmdbId, cancellationToken);

        int? Tmdb(Dictionary<Guid, int?> map, Guid? id) => id is Guid value ? map.GetValueOrDefault(value) : null;

        return new AwardEventDefinition
        {
            Slug = awardEvent.Slug,
            Name = awardEvent.Name,
            WikidataId = awardEvent.WikidataId,
            CeremonyAtUtc = awardEvent.CeremonyAtUtc,
            PredictionsLockAtUtc = awardEvent.PredictionsLockAtUtc,
            Categories = awardEvent.Categories.OrderBy(category => category.SortOrder).Select(category => new AwardCategoryDefinition
            {
                Key = category.Key,
                Name = category.Name,
                Points = category.Points,
                Kind = category.Nominees.Any(nominee => nominee.PersonId != null) ? AwardCategoryKinds.Person : AwardCategoryKinds.Work,
                Nominees = category.Nominees.OrderBy(nominee => nominee.SortOrder).Select(nominee => new AwardNomineeDefinition
                {
                    Key = nominee.Key,
                    DisplayName = nominee.DisplayName,
                    Subtitle = nominee.Subtitle,
                    TmdbMovieId = Tmdb(movies, nominee.MovieId),
                    TmdbTvId = Tmdb(shows, nominee.TvShowId),
                    TmdbPersonId = Tmdb(people, nominee.PersonId),
                    ForWorkTmdbMovieId = Tmdb(movies, nominee.ForWorkMovieId),
                    ForWorkTmdbTvId = Tmdb(shows, nominee.ForWorkTvShowId),
                }).ToList(),
            }).ToList(),
        };
    }

    /// <summary>Checks the whole file before anything is written. Returns the normalized slug.</summary>
    public static string Validate(AwardEventDefinition definition)
    {
        var slug = AwardLeagueService.NormalizeSlug(definition.Slug);
        if (slug is null || slug.Length < 3)
        {
            throw new ValidationException("slug must be 3-80 characters of a-z, 0-9 and '-'.");
        }

        if (string.IsNullOrWhiteSpace(definition.Name) || definition.Name.Trim().Length > AwardEvent.NameMaxLength)
        {
            throw new ValidationException("name is required (at most 200 characters).");
        }

        if (definition.CeremonyAtUtc == default || definition.PredictionsLockAtUtc == default)
        {
            throw new ValidationException("ceremonyAtUtc and predictionsLockAtUtc are required.");
        }

        if (AsUtc(definition.PredictionsLockAtUtc) > AsUtc(definition.CeremonyAtUtc))
        {
            throw new ValidationException("predictionsLockAtUtc must not be after ceremonyAtUtc.");
        }

        if (definition.Categories.Count > MaxCategories)
        {
            throw new ValidationException($"At most {MaxCategories} categories.");
        }

        var categoryKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in definition.Categories)
        {
            category.Key = category.Key?.Trim().ToLowerInvariant() ?? string.Empty;
            if (AwardLeagueService.NormalizeSlug(category.Key) is null || category.Key.Length > AwardCategory.KeyMaxLength)
            {
                throw new ValidationException($"Category key '{category.Key}' must be a-z, 0-9 and '-'.");
            }

            if (!categoryKeys.Add(category.Key))
            {
                throw new ValidationException($"Category key '{category.Key}' appears twice.");
            }

            if (string.IsNullOrWhiteSpace(category.Name) || category.Name.Trim().Length > 200)
            {
                throw new ValidationException($"Category '{category.Key}' needs a name (at most 200 characters).");
            }

            if (category.Points is < 1 or > 100)
            {
                throw new ValidationException($"Category '{category.Key}': points must be 1-100.");
            }

            if (category.Nominees.Count > MaxNomineesPerCategory)
            {
                throw new ValidationException($"Category '{category.Key}': at most {MaxNomineesPerCategory} nominees.");
            }

            var nomineeKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var nominee in category.Nominees)
            {
                if (string.IsNullOrWhiteSpace(nominee.DisplayName) || nominee.DisplayName.Trim().Length > AwardNominee.DisplayNameMaxLength)
                {
                    throw new ValidationException($"Category '{category.Key}': every nominee needs a displayName (at most 300 characters).");
                }

                if (Clean(nominee.Subtitle)?.Length > AwardNominee.DisplayNameMaxLength)
                {
                    throw new ValidationException($"Category '{category.Key}': subtitle of '{nominee.DisplayName}' is too long.");
                }

                var key = AwardDefinitionJson.NomineeKey(nominee);
                if (key.Length is 0 or > AwardNominee.KeyMaxLength || AwardLeagueService.NormalizeSlug(key) is null)
                {
                    throw new ValidationException($"Category '{category.Key}': nominee key '{key}' must be a-z, 0-9 and '-'.");
                }

                if (!nomineeKeys.Add(key))
                {
                    throw new ValidationException($"Category '{category.Key}': nominee key '{key}' appears twice.");
                }
            }
        }

        return slug;
    }

    private async Task<NomineeLinks> ResolveLinksAsync(
        string categoryKey,
        AwardNomineeDefinition nominee,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        async Task<Guid?> Resolve(int? tmdbId, string kind, Func<int, CancellationToken, Task<Guid?>> resolve)
        {
            if (tmdbId is not int id)
            {
                return null;
            }

            var resolved = await resolve(id, cancellationToken);
            if (resolved is null)
            {
                warnings.Add($"{categoryKey}: TMDB {kind} {id} ({nominee.DisplayName}) was not found; kept without a catalog link.");
            }

            return resolved;
        }

        return new NomineeLinks(
            await Resolve(nominee.TmdbMovieId, "movie", catalog.ResolveMovieAsync),
            await Resolve(nominee.TmdbTvId, "tv", catalog.ResolveTvShowAsync),
            await Resolve(nominee.TmdbPersonId, "person", catalog.ResolvePersonAsync),
            await Resolve(nominee.ForWorkTmdbMovieId, "movie", catalog.ResolveMovieAsync),
            await Resolve(nominee.ForWorkTmdbTvId, "tv", catalog.ResolveTvShowAsync));
    }

    private async Task<Guid> FindEventIdAsync(string slug, CancellationToken cancellationToken) =>
        await dbContext.AwardEvents.AsNoTracking()
            .Where(row => row.Slug == slug)
            .Select(row => (Guid?)row.Id)
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException($"Award event '{slug}' not found.");

    /// <summary>Winners and scores only make sense once nobody can pick any more.</summary>
    private static void EnsurePicksClosed(AwardEvent awardEvent)
    {
        switch (awardEvent.Status)
        {
            case AwardEventStatus.Draft:
                throw new ConflictException("The event is a draft; open and lock it first.");
            case AwardEventStatus.Open when awardEvent.PredictionsLockAtUtc > DateTime.UtcNow:
                throw new ConflictException("Picks are still open; run lock first.");
            case AwardEventStatus.Open:
                awardEvent.Status = AwardEventStatus.Locked;
                break;
        }
    }

    private Task<int> RequestScoringAsync(Guid eventId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE award_events SET "ScoringRequestedAtUtc" = clock_timestamp() WHERE "Id" = {eventId}""",
            cancellationToken);

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record NomineeLinks(
        Guid? MovieId,
        Guid? TvShowId,
        Guid? PersonId,
        Guid? ForWorkMovieId,
        Guid? ForWorkTvShowId);
}
