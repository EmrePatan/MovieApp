using System.Net.Http.Headers;

namespace MovieApp.Infrastructure.AwardLeague.Wikidata;

/// <summary>
/// Reads award statements from the public Wikidata query service (CC0 data). Sends a generic
/// User-Agent and nothing about the operator or members.
/// </summary>
public sealed class WikidataAwardClient(HttpClient httpClient)
{
    public const string HttpClientName = "wikidata-awards";

    public const string Endpoint = "https://query.wikidata.org/sparql";

    public const string UserAgent = "MovieAppAwardOps/1.0 (award data import)";

    public Task<IReadOnlyList<WikidataAwardStatement>> GetNominationsAsync(string ceremonyId, CancellationToken cancellationToken = default) =>
        QueryAsync(WikidataAwardQueries.NominatedFor, ceremonyId, cancellationToken);

    public Task<IReadOnlyList<WikidataAwardStatement>> GetWinsAsync(string ceremonyId, CancellationToken cancellationToken = default) =>
        QueryAsync(WikidataAwardQueries.AwardReceived, ceremonyId, cancellationToken);

    /// <summary>Raw SPARQL JSON, for saving a fixture or a review copy.</summary>
    public async Task<string> QueryRawAsync(string property, string ceremonyId, CancellationToken cancellationToken = default)
    {
        var query = WikidataAwardQueries.Build(property, ceremonyId);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("query", query)]),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/sparql-results+json"));
        request.Headers.UserAgent.ParseAdd(UserAgent);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<WikidataAwardStatement>> QueryAsync(
        string property,
        string ceremonyId,
        CancellationToken cancellationToken) =>
        WikidataSparqlResultParser.Parse(await QueryRawAsync(property, ceremonyId, cancellationToken));
}
