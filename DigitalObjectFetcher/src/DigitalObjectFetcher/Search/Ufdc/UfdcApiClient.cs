using System.Net.Http.Json;
using DigitalObjectFetcher.Model;

namespace DigitalObjectFetcher.Search.Ufdc;

/// <summary>
/// Thin client for UFDC's public JSON API at api.patron.uflib.ufl.edu.
/// This host/these routes are not documented publicly; they were found by
/// reading the compiled React bundle UFDC ships (see useBibidVids.js and
/// SearchResults.js chunks). Pass an HttpClient with BaseAddress set to
/// "https://api.patron.uflib.ufl.edu/".
/// </summary>
public sealed class UfdcApiClient
{
    private readonly HttpClient _http;

    public UfdcApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<(int HitCount, IReadOnlyList<BibVid> Hits)> ExactSearchAsync(
        string? query,
        IReadOnlyList<string>? filters,
        int start,
        int size,
        string? sort = null,
        string? order = null,
        string? collectionShortName = null,
        CancellationToken cancellationToken = default)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(query))
            qs.Add($"default={Uri.EscapeDataString(query)}");

        if (filters is not null)
            foreach (var filter in filters)
                qs.Add($"filter={Uri.EscapeDataString(filter)}");

        // Collection scoping is its own top-level param (not part of "filter"),
        // and takes the aggregation's *shortname*, not its URL code - see
        // GetAggregationShortNameAsync.
        if (!string.IsNullOrWhiteSpace(collectionShortName))
            qs.Add($"collections={Uri.EscapeDataString(collectionShortName)}");

        qs.Add($"start={start}");
        qs.Add($"size={size}");

        if (!string.IsNullOrWhiteSpace(sort))
            qs.Add($"sort={Uri.EscapeDataString(sort)}");
        if (!string.IsNullOrWhiteSpace(order))
            qs.Add($"order={Uri.EscapeDataString(order)}");

        var requestUri = "exactsearch?" + string.Join("&", qs);
        var response = await _http.GetFromJsonAsync<ExactSearchResponse>(requestUri, cancellationToken)
                        ?? new ExactSearchResponse();

        var hits = response.Hits
            .Select(h => new BibVid(h.BibId, h.Vid, h.Title, h.MediaType))
            .ToList();

        return (response.HitCount, hits);
    }

    /// <summary>
    /// Looks up an aggregation/collection's display "shortname" from its URL
    /// code (e.g. "sanborn" -&gt; "Maps: Sanborn Fire Insurance Maps of Florida"),
    /// via GET /collections?coll={code}. Returns null if the code isn't found.
    /// </summary>
    public async Task<string?> GetAggregationShortNameAsync(string code, CancellationToken cancellationToken = default)
    {
        var requestUri = $"collections?coll={Uri.EscapeDataString(code.ToLowerInvariant())}";
        var info = await _http.GetFromJsonAsync<AggregationInfo>(requestUri, cancellationToken);
        return info?.ShortName;
    }

    /// <summary>
    /// Returns every VID under a given BibID (e.g. every page/volume of a
    /// multi-part item), via GET /all_vids_in_bibid.
    /// </summary>
    public async Task<IReadOnlyList<BibVid>> AllVidsInBibidAsync(
        string bibId,
        int start = 0,
        int size = 500,
        CancellationToken cancellationToken = default)
    {
        var requestUri = $"all_vids_in_bibid?bibid={Uri.EscapeDataString(bibId)}&start={start}&size={size}";
        var hits = await _http.GetFromJsonAsync<List<SearchHit>>(requestUri, cancellationToken) ?? new();
        return hits.Select(h => new BibVid(h.BibId, h.Vid, h.Title, h.MediaType)).ToList();
    }
}
