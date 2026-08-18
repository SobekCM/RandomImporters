using DigitalObjectFetcher.Model;

namespace DigitalObjectFetcher.Search;

public interface ISearchProvider
{
    IAsyncEnumerable<BibVid> SearchAsync(Uri searchUrl, CancellationToken cancellationToken);
}
