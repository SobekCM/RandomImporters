using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DigitalObjectFetcher.Model;
using HtmlAgilityPack;

namespace DigitalObjectFetcher.Search.Classic;

/// <summary>
/// Scrapes search-results pages of classic (server-rendered WebForms)
/// SobekCM instances by paginating "&amp;page=N" and harvesting every anchor
/// href that matches the item URL convention "/{BibID}/{VID}". That
/// convention is shared with UFDC's newer React front end (same underlying
/// routing scheme), so matching on the URL shape is far more robust across
/// differently-skinned instances than depending on any particular result-row
/// CSS class.
/// </summary>
public sealed class ClassicSobekSearchProvider : ISearchProvider
{
    private static readonly Regex ItemLinkRegex =
        new(@"^/([A-Za-z]{2}\d{8})/(\d{5})(?:/|$)", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly int _delayMs;
    private readonly int _maxPages;

    public ClassicSobekSearchProvider(HttpClient http, int delayMs = 500, int maxPages = 1000)
    {
        _http = http;
        _delayMs = delayMs;
        _maxPages = maxPages;
    }

    public async IAsyncEnumerable<BibVid> SearchAsync(Uri searchUrl, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seen = new HashSet<(string BibId, string Vid)>();

        for (var page = 1; page <= _maxPages; page++)
        {
            var pageUrl = BuildPageUrl(searchUrl, page);

            string html;
            try
            {
                html = await _http.GetStringAsync(pageUrl, cancellationToken);
            }
            catch (HttpRequestException)
            {
                yield break;
            }

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var anchors = doc.DocumentNode.SelectNodes("//a[@href]");
            var newOnPage = 0;

            if (anchors is not null)
            {
                foreach (var anchor in anchors)
                {
                    var href = anchor.GetAttributeValue("href", string.Empty);
                    var path = ExtractPath(href);
                    var match = ItemLinkRegex.Match(path);
                    if (!match.Success)
                        continue;

                    var bibId = match.Groups[1].Value.ToUpperInvariant();
                    var vid = match.Groups[2].Value;

                    if (seen.Add((bibId, vid)))
                    {
                        newOnPage++;
                        yield return new BibVid(bibId, vid);
                    }
                }
            }

            if (newOnPage == 0)
                yield break;

            if (_delayMs > 0)
                await Task.Delay(_delayMs, cancellationToken);
        }
    }

    private static string ExtractPath(string href)
    {
        if (Uri.TryCreate(href, UriKind.Absolute, out var absolute))
            return absolute.AbsolutePath;

        return href.StartsWith('/') ? href : "/" + href;
    }

    private static Uri BuildPageUrl(Uri searchUrl, int page)
    {
        var query = QueryStringParser.Parse(searchUrl.Query);

        var pairs = query
            .SelectMany(group => group.Select(value => (Key: group.Key, Value: value)))
            .Where(pair => !string.Equals(pair.Key, "page", StringComparison.OrdinalIgnoreCase))
            .ToList();

        pairs.Add(("page", page.ToString()));

        var newQuery = string.Join("&", pairs.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

        var builder = new UriBuilder(searchUrl) { Query = newQuery };
        return builder.Uri;
    }
}
