using System.Runtime.CompilerServices;
using DigitalObjectFetcher.Model;

namespace DigitalObjectFetcher.Search.Ufdc;

/// <summary>
/// Expands a single BibID into every VID under it, via /all_vids_in_bibid.
/// Used both for the standalone --bibid mode and, optionally, to expand
/// each BibID a search result matched into its full set of volumes/pages.
/// </summary>
public sealed class UfdcBibidExpander
{
    private const int PageSize = 100;

    private readonly UfdcApiClient _client;
    private readonly int _delayMs;

    public UfdcBibidExpander(UfdcApiClient client, int delayMs = 250)
    {
        _client = client;
        _delayMs = delayMs;
    }

    public async IAsyncEnumerable<BibVid> ExpandAsync(string bibId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        int start = 0;
        while (true)
        {
            var page = await _client.AllVidsInBibidAsync(bibId, start, PageSize, cancellationToken);
            if (page.Count == 0)
                yield break;

            foreach (var vid in page)
                yield return vid;

            if (page.Count < PageSize)
                yield break;

            start += PageSize;
            if (_delayMs > 0)
                await Task.Delay(_delayMs, cancellationToken);
        }
    }
}
