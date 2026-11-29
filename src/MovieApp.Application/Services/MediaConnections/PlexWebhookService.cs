using System.Text.Json;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Identity;
using MovieApp.Application.Models.MediaConnections;
using MovieApp.Application.Services.WatchHistory;
using MovieApp.Domain.MediaConnections;

namespace MovieApp.Application.Services.MediaConnections;

public sealed partial class PlexWebhookService(
    IMediaConnectionRepository connectionRepository,
    IMovieRepository movieRepository,
    IEpisodeRepository episodeRepository,
    IWatchHistoryService watchHistoryService,
    ILogger<PlexWebhookService> logger) : IPlexWebhookService
{
    private static readonly HashSet<string> ScrobbleEvents = new(StringComparer.OrdinalIgnoreCase)
    {
        "media.scrobble",
    };

    public async Task<PlexWebhookHandleResult> HandleAsync(
        string rawToken,
        string? payloadJson,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || string.IsNullOrWhiteSpace(payloadJson))
        {
            return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Ignored);
        }

        var tokenHash = PasswordResetTokenHasher.HashToken(rawToken.Trim());
        var connection = await connectionRepository.GetActiveByTokenHashAsync(tokenHash, cancellationToken);
        if (connection is null ||
            !string.Equals(connection.Provider, MediaConnectionProviders.Plex, StringComparison.Ordinal))
        {
            throw new Exceptions.NotFoundException("Plex webhook connection not found.");
        }

        using var document = TryParsePayload(payloadJson);
        if (document is null)
        {
            return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Ignored);
        }

        var root = document.RootElement;
        var eventName = root.TryGetProperty("event", out var eventProperty) && eventProperty.ValueKind == JsonValueKind.String
            ? eventProperty.GetString()
            : null;

        if (eventName is null || !ScrobbleEvents.Contains(eventName))
        {
            return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Ignored);
        }

        if (!root.TryGetProperty("Metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
        {
            return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Ignored);
        }

        var mediaType = ReadMediaType(metadata);
        var guids = CollectGuids(metadata);
        var externalIds = PlexGuidParser.Parse(guids);

        using (CurrentUserAmbient.Push(connection.UserId))
        {
            if (string.Equals(mediaType, "movie", StringComparison.OrdinalIgnoreCase))
            {
                var movieId = await ResolveMovieIdAsync(externalIds, cancellationToken);
                if (movieId is null)
                {
                    LogUnresolved(logger, "movie", connection.UserId, guids.Count);
                    return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Unresolved);
                }

                await watchHistoryService.MarkMovieWatchedAsync(movieId.Value, cancellationToken);
                await TouchLastEventAsync(connection.Id, connection.UserId, connection.Provider, cancellationToken);
                return new PlexWebhookHandleResult(PlexWebhookHandleStatus.MarkedMovieWatched);
            }

            if (string.Equals(mediaType, "episode", StringComparison.OrdinalIgnoreCase))
            {
                var episodeId = await ResolveEpisodeIdAsync(externalIds, cancellationToken);
                if (episodeId is null)
                {
                    LogUnresolved(logger, "episode", connection.UserId, guids.Count);
                    return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Unresolved);
                }

                await watchHistoryService.MarkEpisodeWatchedAsync(episodeId.Value, cancellationToken);
                await TouchLastEventAsync(connection.Id, connection.UserId, connection.Provider, cancellationToken);
                return new PlexWebhookHandleResult(PlexWebhookHandleStatus.MarkedEpisodeWatched);
            }
        }

        return new PlexWebhookHandleResult(PlexWebhookHandleStatus.Ignored);
    }

    private async Task TouchLastEventAsync(
        Guid connectionId,
        Guid userId,
        string provider,
        CancellationToken cancellationToken)
    {
        // Re-load tracked entity for update (lookup was AsNoTracking).
        var tracked = await connectionRepository.GetByUserAndProviderAsync(userId, provider, cancellationToken);
        if (tracked is null || tracked.Id != connectionId || !tracked.IsActive)
        {
            return;
        }

        tracked.RecordEvent(DateTime.UtcNow);
        await connectionRepository.UpdateAsync(tracked, cancellationToken);
    }

    private async Task<Guid?> ResolveMovieIdAsync(
        IReadOnlyList<PlexExternalId> externalIds,
        CancellationToken cancellationToken)
    {
        foreach (var id in externalIds)
        {
            if (id.Kind == PlexExternalIdKind.Tmdb && int.TryParse(id.Value, out var tmdbId))
            {
                var movie = await movieRepository.GetByTmdbIdAsync(tmdbId, cancellationToken);
                if (movie is not null)
                {
                    return movie.Id;
                }
            }
        }

        foreach (var id in externalIds)
        {
            if (id.Kind == PlexExternalIdKind.Imdb)
            {
                var movie = await movieRepository.GetByImdbIdAsync(id.Value, cancellationToken);
                if (movie is not null)
                {
                    return movie.Id;
                }
            }
        }

        return null;
    }

    private async Task<Guid?> ResolveEpisodeIdAsync(
        IReadOnlyList<PlexExternalId> externalIds,
        CancellationToken cancellationToken)
    {
        foreach (var id in externalIds)
        {
            if (id.Kind == PlexExternalIdKind.Tmdb && int.TryParse(id.Value, out var tmdbId))
            {
                var episode = await episodeRepository.GetByTmdbIdAsync(tmdbId, cancellationToken);
                if (episode is not null)
                {
                    return episode.Id;
                }
            }
        }

        foreach (var id in externalIds)
        {
            if (id.Kind == PlexExternalIdKind.Imdb)
            {
                var episode = await episodeRepository.GetByImdbIdAsync(id.Value, cancellationToken);
                if (episode is not null)
                {
                    return episode.Id;
                }
            }
        }

        return null;
    }

    private static string? ReadMediaType(JsonElement metadata)
    {
        if (metadata.TryGetProperty("type", out var typeProperty) && typeProperty.ValueKind == JsonValueKind.String)
        {
            return typeProperty.GetString();
        }

        if (metadata.TryGetProperty("librarySectionType", out var sectionProperty) &&
            sectionProperty.ValueKind == JsonValueKind.String)
        {
            var section = sectionProperty.GetString();
            if (string.Equals(section, "movie", StringComparison.OrdinalIgnoreCase))
            {
                return "movie";
            }

            if (string.Equals(section, "show", StringComparison.OrdinalIgnoreCase))
            {
                return "episode";
            }
        }

        return null;
    }

    private static List<string> CollectGuids(JsonElement metadata)
    {
        var guids = new List<string>();

        if (metadata.TryGetProperty("guid", out var singleGuid) && singleGuid.ValueKind == JsonValueKind.String)
        {
            var value = singleGuid.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                guids.Add(value);
            }
        }

        if (metadata.TryGetProperty("Guid", out var guidArray) && guidArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in guidArray.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object &&
                    item.TryGetProperty("id", out var idProperty) &&
                    idProperty.ValueKind == JsonValueKind.String)
                {
                    var value = idProperty.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        guids.Add(value);
                    }
                }
                else if (item.ValueKind == JsonValueKind.String)
                {
                    var value = item.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        guids.Add(value);
                    }
                }
            }
        }

        return guids;
    }

    private static JsonDocument? TryParsePayload(string payloadJson)
    {
        try
        {
            return JsonDocument.Parse(payloadJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(
        EventId = 9101,
        Level = LogLevel.Information,
        Message = "Plex scrobble unresolved for {MediaType} (user {UserId}, guids: {GuidCount}).")]
    private static partial void LogUnresolved(ILogger logger, string mediaType, Guid userId, int guidCount);
}
