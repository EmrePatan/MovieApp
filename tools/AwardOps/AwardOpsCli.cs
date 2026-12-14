using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MovieApp.Application.Abstractions.Providers;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Infrastructure.AwardLeague.Wikidata;
using Npgsql;

namespace MovieApp.AwardOps;

/// <summary>
/// Award league data intake. Nothing reaches members without a person reading a file first:
/// import-wikidata and winners --wikidata only write files; apply, winners --file, open, lock and
/// score change the database. Every command is safe to repeat.
/// </summary>
internal static class AwardOpsCli
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        var options = ParseOptions(args.Skip(1).ToArray());
        await using var provider = AwardOpsHost.CreateServiceProvider();
        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "import-wikidata" => await ImportWikidataAsync(provider, options),
                "apply" => await ApplyAsync(provider, options),
                "export" => await ExportAsync(provider, options),
                "winners" => await WinnersAsync(provider, options),
                "open" => await ChangeAsync(provider, options, (admin, slug) => admin.OpenAsync(slug), "opened"),
                "lock" => await ChangeAsync(provider, options, (admin, slug) => admin.LockAsync(slug), "locked"),
                "score" => await ScoreAsync(provider, options),
                "status" => await StatusAsync(provider, options),
                _ => UnknownCommand(args[0]),
            };
        }
        catch (Exception exception) when (exception is MovieApp.Application.Exceptions.ValidationException
            or MovieApp.Application.Exceptions.ConflictException
            or MovieApp.Application.Exceptions.NotFoundException
            or ArgumentException
            or JsonException
            or FileNotFoundException)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> ImportWikidataAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        var slug = Required(options, "event");
        var ceremonyId = Required(options, "wikidata");
        var output = Required(options, "out");
        var ceremony = ParseUtc(Required(options, "ceremony"));
        var lockAt = options.TryGetValue("lock", out var rawLock) ? ParseUtc(rawLock) : ceremony.AddHours(-2);
        var name = options.GetValueOrDefault("name") ?? slug;

        await using var scope = provider.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<WikidataAwardClient>();
        var raw = await client.QueryRawAsync(WikidataAwardQueries.NominatedFor, ceremonyId);
        if (options.TryGetValue("save-raw", out var rawPath))
        {
            await File.WriteAllTextAsync(rawPath, raw);
        }

        var statements = WikidataSparqlResultParser.Parse(raw);
        statements = await FillTmdbFromImdbAsync(scope.ServiceProvider.GetRequiredService<IImportCatalogLookup>(), statements);
        var definition = WikidataAwardMapper.MapNominations(slug, name, ceremonyId, ceremony, lockAt, statements);

        await WriteJsonAsync(output, definition);
        Console.WriteLine(
            $"wrote {output}: statements={statements.Count} categories={definition.Categories.Count} nominees={definition.Categories.Sum(category => category.Nominees.Count)} warnings={definition.Warnings.Count}");
        foreach (var warning in definition.Warnings)
        {
            Console.WriteLine($"  warn: {warning}");
        }

        Console.WriteLine("Review the file, fix the warnings, then run: apply --file " + output);
        return 0;
    }

    private static async Task<int> ApplyAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        var file = Required(options, "file");
        var definition = await ReadJsonAsync<AwardEventDefinition>(file);
        PrintTarget(provider);

        await using var scope = provider.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>();
        var report = await admin.ApplyAsync(definition, options.ContainsKey("allow-removing-picked"));
        Console.WriteLine(
            $"{(report.Created ? "created" : "updated")} {report.Slug}: categories +{report.CategoriesAdded} ~{report.CategoriesUpdated} -{report.CategoriesRemoved}, nominees +{report.NomineesAdded} ~{report.NomineesUpdated} -{report.NomineesRemoved}");
        foreach (var warning in report.Warnings)
        {
            Console.WriteLine($"  warn: {warning}");
        }

        return 0;
    }

    private static async Task<int> ExportAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        var slug = Required(options, "event");
        var output = Required(options, "out");
        await using var scope = provider.CreateAsyncScope();
        var definition = await scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>().ExportAsync(slug)
            ?? throw new MovieApp.Application.Exceptions.NotFoundException($"Award event '{slug}' not found.");
        await WriteJsonAsync(output, definition);
        Console.WriteLine($"wrote {output}");
        return 0;
    }

    /// <summary>
    /// --wikidata writes a winners file matched against the stored nominees; --file applies one.
    /// Two steps, so a wrong Wikidata edit on the night never scores anybody by itself.
    /// </summary>
    private static async Task<int> WinnersAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        await using var scope = provider.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>();

        if (options.TryGetValue("wikidata", out var ceremonyId))
        {
            var slug = Required(options, "event");
            var output = Required(options, "out");
            var definition = await admin.ExportAsync(slug)
                ?? throw new MovieApp.Application.Exceptions.NotFoundException($"Award event '{slug}' not found.");
            var client = scope.ServiceProvider.GetRequiredService<WikidataAwardClient>();
            var raw = await client.QueryRawAsync(WikidataAwardQueries.AwardReceived, ceremonyId);
            if (options.TryGetValue("save-raw", out var rawPath))
            {
                await File.WriteAllTextAsync(rawPath, raw);
            }

            var wins = await FillTmdbFromImdbAsync(
                scope.ServiceProvider.GetRequiredService<IImportCatalogLookup>(),
                WikidataSparqlResultParser.Parse(raw));
            var winners = WikidataAwardMapper.MapWinners(definition, wins);
            await WriteJsonAsync(output, winners);
            Console.WriteLine($"wrote {output}: categories with a winner={winners.Categories.Count}/{definition.Categories.Count} warnings={winners.Warnings.Count}");
            foreach (var warning in winners.Warnings)
            {
                Console.WriteLine($"  warn: {warning}");
            }

            Console.WriteLine("Check every winner against the official list, then run: winners --file " + output);
            return 0;
        }

        var file = Required(options, "file");
        var winnersFile = await ReadJsonAsync<AwardWinnersDefinition>(file);
        PrintTarget(provider);
        var report = await admin.SetWinnersAsync(winnersFile);
        Console.WriteLine($"{report.Slug}: categories set={report.CategoriesSet} winners={report.WinnersSet}");
        if (report.CategoriesWithoutWinner.Count > 0)
        {
            Console.WriteLine($"  still without a winner: {string.Join(", ", report.CategoriesWithoutWinner)}");
        }

        return 0;
    }

    private static async Task<int> ChangeAsync(
        ServiceProvider provider,
        Dictionary<string, string> options,
        Func<IAwardEventAdminService, string, Task> change,
        string done)
    {
        var slug = Required(options, "event");
        PrintTarget(provider);
        await using var scope = provider.CreateAsyncScope();
        await change(scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>(), slug);
        Console.WriteLine($"{slug}: {done}");
        return 0;
    }

    private static async Task<int> ScoreAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        var slug = Required(options, "event");
        PrintTarget(provider);
        await using var scope = provider.CreateAsyncScope();
        var players = await scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>()
            .ScoreAsync(slug, options.ContainsKey("partial"));
        Console.WriteLine($"{slug}: scored {players} players");
        return 0;
    }

    private static async Task<int> StatusAsync(ServiceProvider provider, Dictionary<string, string> options)
    {
        PrintTarget(provider);
        await using var scope = provider.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IAwardEventAdminService>()
            .GetStatusAsync(options.GetValueOrDefault("event"));
        foreach (var row in rows)
        {
            Console.WriteLine(
                $"{row.Slug} [{row.Status}] ceremony={row.CeremonyAtUtc:u} lock={row.PredictionsLockAtUtc:u} categories={row.CategoryCount} nominees={row.NomineeCount} with_winner={row.CategoriesWithWinner} players={row.Players} picks={row.Predictions} scored={(row.ScoredAtUtc is { } scored ? scored.ToString("u", CultureInfo.InvariantCulture) : "-")}");
        }

        if (rows.Count == 0)
        {
            Console.WriteLine("no events");
        }

        return 0;
    }

    /// <summary>A film with only an IMDb id on Wikidata still gets a poster: TMDB "find" maps it.</summary>
    private static async Task<IReadOnlyList<WikidataAwardStatement>> FillTmdbFromImdbAsync(
        IImportCatalogLookup lookup,
        IReadOnlyList<WikidataAwardStatement> statements)
    {
        var cache = new Dictionary<string, WikidataItem>(StringComparer.Ordinal);

        async Task<WikidataItem?> FillAsync(WikidataItem? item)
        {
            if (item is null || item.IsHuman || item.TmdbMovieId is not null || item.TmdbTvId is not null
                || item.ImdbId is not { } imdb || !imdb.StartsWith("tt", StringComparison.Ordinal))
            {
                return item;
            }

            if (cache.TryGetValue(item.Id, out var cached))
            {
                return cached;
            }

            var match = await lookup.FindByImdbIdAsync(imdb);
            var tmdbId = match is null ? null : lookup.GetTmdbId(match.ExternalId);
            var filled = match?.Kind switch
            {
                ImportItemKind.Movie => item with { TmdbMovieId = tmdbId },
                ImportItemKind.Show => item with { TmdbTvId = tmdbId },
                _ => item,
            };
            cache[item.Id] = filled;
            return filled;
        }

        var result = new List<WikidataAwardStatement>(statements.Count);
        foreach (var statement in statements)
        {
            result.Add(statement with
            {
                Subject = (await FillAsync(statement.Subject))!,
                Work = await FillAsync(statement.Work),
            });
        }

        return result;
    }

    /// <summary>Says which database a write goes to, so a production write is never a surprise.</summary>
    private static void PrintTarget(ServiceProvider provider)
    {
        var connectionString = provider.GetRequiredService<IConfiguration>()["PostgreSql:ConnectionString"];
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            Console.WriteLine($"database: {builder.Host}/{builder.Database}");
        }
        catch (ArgumentException)
        {
            Console.WriteLine("database: (connection string not readable)");
        }
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var name = args[index][2..];
            if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                options[name] = args[++index];
            }
            else
            {
                options[name] = "true";
            }
        }

        return options;
    }

    private static string Required(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"--{name} is required.");

    private static DateTime ParseUtc(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static async Task<T> ReadJsonAsync<T>(string path)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, AwardDefinitionJson.Options)
            ?? throw new JsonException($"{path} is empty.");
    }

    private static async Task WriteJsonAsync<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, AwardDefinitionJson.Options));
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command: {command}");
        PrintHelp();
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("AwardOps commands (writes go to PostgreSql:ConnectionString; the target is printed first):");
        Console.WriteLine("  import-wikidata --event <slug> --wikidata <Q..> --ceremony <utc> [--lock <utc>] [--name <text>] --out <file> [--save-raw <file>]");
        Console.WriteLine("  apply --file <file> [--allow-removing-picked]      create or update an event (new events are drafts)");
        Console.WriteLine("  export --event <slug> --out <file>                 stored event as a definition file");
        Console.WriteLine("  open --event <slug>                                draft -> open (members see it and pick)");
        Console.WriteLine("  lock --event <slug>                                stop picks now");
        Console.WriteLine("  winners --event <slug> --wikidata <Q..> --out <file>   draft winners file from Wikidata");
        Console.WriteLine("  winners --file <file>                              set winners (re-scores a scored event)");
        Console.WriteLine("  score --event <slug> [--partial]                   publish winners and compute results");
        Console.WriteLine("  status [--event <slug>]");
    }
}
