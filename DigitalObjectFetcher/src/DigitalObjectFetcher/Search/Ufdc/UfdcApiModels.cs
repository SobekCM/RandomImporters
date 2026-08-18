using System.Text.Json.Serialization;

namespace DigitalObjectFetcher.Search.Ufdc;

/// <summary>
/// Response shape of GET https://api.patron.uflib.ufl.edu/exactsearch,
/// reverse-engineered from UFDC's compiled React bundle (SearchResults chunk).
/// </summary>
internal sealed class ExactSearchResponse
{
    [JsonPropertyName("hit_count")]
    public int HitCount { get; set; }

    [JsonPropertyName("hits")]
    public List<SearchHit> Hits { get; set; } = new();
}

internal sealed class SearchHit
{
    [JsonPropertyName("bibid")]
    public string BibId { get; set; } = string.Empty;

    [JsonPropertyName("vid")]
    public string Vid { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("mediatype")]
    public string? MediaType { get; set; }
}

/// <summary>
/// Response shape of GET https://api.patron.uflib.ufl.edu/collections?coll={code}.
/// The "shortname" here (not the URL code) is what /exactsearch's "collections"
/// param actually matches against - found via the aggregation-context.js chunk.
/// </summary>
internal sealed class AggregationInfo
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("shortname")]
    public string? ShortName { get; set; }
}
