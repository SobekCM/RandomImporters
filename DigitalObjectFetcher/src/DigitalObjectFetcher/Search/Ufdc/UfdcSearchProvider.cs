using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DigitalObjectFetcher.Model;

namespace DigitalObjectFetcher.Search.Ufdc;

/// <summary>
/// Drives the UFDC React front end's search by calling the same
/// /exactsearch API it calls, paginating with start/size the same way its
/// SearchResults component does. Field-name and sort remapping mirrors the
/// logic found in that component's compiled JS (type -&gt; genre,
/// subjects -&gt; subject_keyword, "spatial coverage" -&gt; spatial_coverage).
/// </summary>
public sealed class UfdcSearchProvider : ISearchProvider
{
    private const int PageSize = 24;

    // Matches "/collections/{code}/results" and "/collections/{code}" (browsing a
    // collection with no query at all is the same route/response shape - "q" is
    // simply absent). Anchored so it doesn't also match "/collections" (all groups).
    private static readonly Regex CollectionPathRegex =
        new(@"^/collections/([^/]+)/?(?:results/?)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly UfdcApiClient _client;
    private readonly int _delayMs;

    public UfdcSearchProvider(UfdcApiClient client, int delayMs = 250)
    {
        _client = client;
        _delayMs = delayMs;
    }

    public async IAsyncEnumerable<BibVid> SearchAsync(Uri searchUrl, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var query = QueryStringParser.Parse(searchUrl.Query);

        var q = query["q"].FirstOrDefault();
        var filters = query["filter"].Select(RemapFilterField).ToList();
        var (sort, order) = RemapSort(query["sort"].FirstOrDefault());

        string? collectionShortName = null;
        var collectionMatch = CollectionPathRegex.Match(searchUrl.AbsolutePath);
        if (collectionMatch.Success)
        {
            var code = collectionMatch.Groups[1].Value;
            collectionShortName = await _client.GetAggregationShortNameAsync(code, cancellationToken);
            if (collectionShortName is null)
                throw new InvalidOperationException($"Unknown UFDC collection code: '{code}'.");
        }

        int start = 0;
        int hitCount = int.MaxValue;

        while (start < hitCount)
        {
            var (total, hits) = await _client.ExactSearchAsync(q, filters, start, PageSize, sort, order, collectionShortName, cancellationToken);
            hitCount = total;

            if (hits.Count == 0)
                yield break;

            foreach (var hit in hits)
                yield return hit;

            start += PageSize;

            if (start < hitCount && _delayMs > 0)
                await Task.Delay(_delayMs, cancellationToken);
        }
    }

    private static string RemapFilterField(string filter)
    {
        var idx = filter.IndexOf(':');
        if (idx < 0)
            return filter;

        var field = filter[..idx];
        var value = filter[(idx + 1)..];

        field = field switch
        {
            "type" => "genre",
            "subjects" => "subject_keyword",
            "spatial coverage" => "spatial_coverage",
            _ => field
        };

        return $"{field}:{value}";
    }

    private static (string? Sort, string? Order) RemapSort(string? sortParam) => sortParam switch
    {
        "date_a" => ("conv_date", null),
        "date_d" => ("conv_date", "desc"),
        "title" => ("item_sort_title", null),
        _ => (null, null)
    };
}
