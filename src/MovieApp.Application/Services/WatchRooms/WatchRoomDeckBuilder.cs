using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.AiRecommendations;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.Common;
using MovieApp.Application.Models.Movies;
using MovieApp.Application.Models.Recommendations;
using MovieApp.Application.Models.Search;
using MovieApp.Application.Recommendations;
using MovieApp.Application.Services.Localization;
using MovieApp.Application.Services.Recommendations;
using MovieApp.Application.Services.Search;

namespace MovieApp.Application.Services.WatchRooms;

public sealed record WatchRoomDeckMember(Guid? UserId, IReadOnlyList<int> ProviderIds);

public interface IWatchRoomDeckBuilder
{
    Task<IReadOnlyList<SearchItem>> BuildAsync(
        string region,
        IReadOnlyList<WatchRoomDeckMember> members,
        string contentLocale,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Films that can be streamed in the room's region on any participant's platform. For participants with
/// an account, films they have watched or dismissed are left out and their genre taste orders the rest.
/// </summary>
public sealed class WatchRoomDeckBuilder(
    IAdvancedDiscoverService advancedDiscoverService,
    IRecommendationRepository recommendationRepository,
    IAiTasteProfileDataSource watchHistory,
    ISummaryLocalizationOverlayService summaryLocalizationOverlayService,
    IOptions<RecommendationOptions> recommendationOptions) : IWatchRoomDeckBuilder
{
    private const int MinimumVoteCount = 150;
    private const int MaximumPages = 3;
    private const decimal WatchlistScoreBoost = 0.25m;

    public async Task<IReadOnlyList<SearchItem>> BuildAsync(
        string region,
        IReadOnlyList<WatchRoomDeckMember> members,
        string contentLocale,
        CancellationToken cancellationToken = default)
    {
        var options = recommendationOptions.Value;
        var utcNow = DateTime.UtcNow;
        var tastes = new List<IReadOnlyDictionary<string, decimal>>();
        var excluded = new HashSet<Guid>();
        var watchlisted = new HashSet<Guid>();

        // Sequential on purpose: the repository uses the request's DbContext.
        foreach (var userId in members.Select(member => member.UserId).OfType<Guid>().Distinct())
        {
            // No interaction threshold: below it the loader returns empty exclusions too, and a film
            // someone has seen must stay out even if it is the only thing they ever marked.
            var context = await recommendationRepository.GetUserRecommendationContextAsync(
                userId,
                minimumInteractionsForEnrichment: 0,
                options.MildRatingMinScore,
                cancellationToken);

            // A film has one signal, and "watchlist" outranks "watched". A seen film that was never taken
            // off the list looks like a plain watchlist entry here, so watch history is checked as well.
            var watched = await watchHistory.GetWatchedMovieIdsAsync(userId, cancellationToken);
            var ownWatchlist = context.Signals
                .Where(signal => signal.SignalType == UserBehaviorSignalTypes.Watchlist
                    && signal.ContentType == "movie"
                    && !watched.Contains(signal.ContentId))
                .Select(signal => signal.ContentId)
                .ToHashSet();
            watchlisted.UnionWith(ownWatchlist);
            excluded.UnionWith(context.ExcludedMovieIds.Where(id => !ownWatchlist.Contains(id)));

            var taste = ToGenreTaste(context, options, utcNow);
            if (taste.Count > 0)
            {
                tastes.Add(taste);
            }
        }

        var providerIds = WatchRoomRules.UnionProviderIds(members.Select(member => member.ProviderIds));
        var candidates = new List<SearchItem>();
        var seen = new HashSet<Guid>();
        for (var page = 1; page <= MaximumPages && candidates.Count < WatchRoomRules.DeckSize * 2; page++)
        {
            var result = await advancedDiscoverService.DiscoverAsync(
                CreateCriteria(region, providerIds, page),
                contentLocale,
                cancellationToken);

            candidates.AddRange(result.Items.Where(item => !excluded.Contains(item.Id) && seen.Add(item.Id)));
            if (page >= result.TotalPages)
            {
                break;
            }
        }

        var deck = Rank(candidates, tastes, watchlisted).Take(WatchRoomRules.DeckSize).ToList();
        if (deck.Count == 0 || !ContentLocaleResolver.RequiresLocalization(contentLocale))
        {
            return deck;
        }

        // One deck for everyone, in the language of the host who deals it.
        var localized = await summaryLocalizationOverlayService.ApplyToSearchItemsAsync(
            new PaginatedResult<SearchItem>(deck, 1, deck.Count, deck.Count, 1),
            contentLocale,
            cancellationToken);
        return localized.Items;
    }

    /// <summary>Stable: equal scores keep the incoming popularity order.</summary>
    public static IReadOnlyList<SearchItem> Rank(
        IReadOnlyList<SearchItem> candidates,
        IReadOnlyList<IReadOnlyDictionary<string, decimal>> tastes,
        IReadOnlySet<Guid> watchlisted) =>
        candidates
            .OrderByDescending(item => Score(item, tastes) + (watchlisted.Contains(item.Id) ? WatchlistScoreBoost : 0m))
            .ToList();

    private static decimal Score(SearchItem item, IReadOnlyList<IReadOnlyDictionary<string, decimal>> tastes)
    {
        if (tastes.Count == 0 || item.Genres is not { Count: > 0 } genres)
        {
            return 0m;
        }

        return tastes.Average(taste => genres.Average(genre => taste.GetValueOrDefault(genre)));
    }

    private static Dictionary<string, decimal> ToGenreTaste(
        UserRecommendationContext context,
        RecommendationOptions options,
        DateTime utcNow) =>
        PersonalizedRecommendationEngine.BuildGenrePreferences(context.Signals, options, utcNow)
            .Values
            .GroupBy(preference => preference.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Max(preference => preference.Score),
                StringComparer.OrdinalIgnoreCase);

    private static AdvancedDiscoverCriteria CreateCriteria(string region, IReadOnlyList<int> providerIds, int page) =>
        new(
            SearchContentType.Movie,
            GenreIds: [],
            GenreMatchMode.Any,
            Year: null,
            YearFrom: null,
            YearTo: null,
            MinRating: null,
            MaxRating: null,
            MinimumVoteCount,
            MinRuntimeMinutes: null,
            MaxRuntimeMinutes: null,
            OriginalLanguage: null,
            OriginCountry: null,
            Certification: null,
            CertificationCountry: null,
            ReleaseTypes: [],
            region,
            providerIds,
            WatchMonetizationTypes: [WatchMonetizationType.Stream],
            KeywordIds: [],
            TvStatuses: [],
            AdvancedDiscoverSort.PopularityDesc,
            page,
            SearchPaginationDefaults.MaxPageSize,
            RequiresPoster: true);
}
