using DigitalObjectFetcher.Download;
using DigitalObjectFetcher.Model;
using DigitalObjectFetcher.Options;
using DigitalObjectFetcher.Search;
using DigitalObjectFetcher.Search.Classic;
using DigitalObjectFetcher.Search.Ufdc;

FetchOptions options;
try
{
    options = FetchOptions.Parse(args);
}
catch (Exception ex) when (ex is ArgumentException or FormatException or UriFormatException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    Console.Error.WriteLine();
    Console.Error.WriteLine(FetchOptions.Usage);
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

using var apiHttp = new HttpClient { BaseAddress = new Uri("https://api.patron.uflib.ufl.edu/") };
apiHttp.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);

using var generalHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true });
generalHttp.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
generalHttp.Timeout = TimeSpan.FromMinutes(10);

var ufdcApiClient = new UfdcApiClient(apiHttp);

Directory.CreateDirectory(options.OutputRoot);

var excludedExtensions = options.IncludeTiff
    ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    : DigitalObjectDownloader.DefaultExcludedExtensions;

var downloader = new DigitalObjectDownloader(
    generalHttp, options.ImageServer!, options.OutputRoot, options.DelayMs, excludedExtensions: excludedExtensions);

var manifestPath = Path.Combine(options.OutputRoot, "_manifest.csv");
var manifestIsNew = !File.Exists(manifestPath);
await using var manifestWriter = new StreamWriter(manifestPath, append: true);
if (manifestIsNew)
    await manifestWriter.WriteLineAsync("BibId,Vid,Title,TotalFiles,Downloaded,Skipped,Excluded,Failed,LocalFolder");

var itemCount = 0;
var downloadedFiles = 0;
var skippedFiles = 0;
var excludedFiles = 0;
var failedFiles = 0;

try
{
    await foreach (var item in GetItemsAsync(options, ufdcApiClient, generalHttp, cts.Token))
    {
        if (options.MaxItems > 0 && itemCount >= options.MaxItems)
            break;

        itemCount++;

        if (options.ListOnly)
        {
            Console.WriteLine($"{item.BibId}/{item.Vid}\t{item.Title}");
            continue;
        }

        try
        {
            var result = await downloader.DownloadAsync(item, cts.Token);
            downloadedFiles += result.Downloaded;
            skippedFiles += result.Skipped;
            excludedFiles += result.Excluded;
            failedFiles += result.Failed;

            Console.WriteLine(
                $"[{itemCount}] {item.BibId}/{item.Vid} - {result.Downloaded} downloaded, {result.Skipped} skipped, {result.Excluded} excluded, {result.Failed} failed -> {result.LocalFolder}");

            await manifestWriter.WriteLineAsync(
                $"{Csv(item.BibId)},{Csv(item.Vid)},{Csv(item.Title)},{result.TotalFilesReferenced},{result.Downloaded},{result.Skipped},{result.Excluded},{result.Failed},{Csv(result.LocalFolder)}");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            Console.Error.WriteLine($"[{itemCount}] {item.BibId}/{item.Vid} - FAILED: {ex.Message}");
        }
    }
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
}

Console.WriteLine();
Console.WriteLine(options.ListOnly
    ? $"Done. {itemCount} item(s) listed."
    : $"Done. {itemCount} item(s) processed. {downloadedFiles} file(s) downloaded, {skippedFiles} skipped, {excludedFiles} excluded, {failedFiles} failed.");

return 0;

static async IAsyncEnumerable<BibVid> GetItemsAsync(
    FetchOptions options,
    UfdcApiClient ufdcApiClient,
    HttpClient generalHttp,
    [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    if (options.BibId is not null)
    {
        var expander = new UfdcBibidExpander(ufdcApiClient, options.DelayMs);
        await foreach (var item in expander.ExpandAsync(options.BibId, cancellationToken))
            yield return item;
        yield break;
    }

    ISearchProvider provider = options.Mode == FetchMode.Ufdc
        ? new UfdcSearchProvider(ufdcApiClient, options.DelayMs)
        : new ClassicSobekSearchProvider(generalHttp, options.DelayMs);

    if (options.Mode != FetchMode.Ufdc || !options.ExpandBibids)
    {
        await foreach (var item in provider.SearchAsync(options.SearchUrl!, cancellationToken))
            yield return item;
        yield break;
    }

    var expandedBibIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var bibExpander = new UfdcBibidExpander(ufdcApiClient, options.DelayMs);

    await foreach (var hit in provider.SearchAsync(options.SearchUrl!, cancellationToken))
    {
        if (!expandedBibIds.Add(hit.BibId))
            continue;

        await foreach (var vid in bibExpander.ExpandAsync(hit.BibId, cancellationToken))
            yield return vid;
    }
}

static string Csv(string? value)
{
    value ??= string.Empty;
    return value.Contains(',') || value.Contains('"') || value.Contains('\n')
        ? "\"" + value.Replace("\"", "\"\"") + "\""
        : value;
}
