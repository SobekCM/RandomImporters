using DigitalObjectFetcher.Model;

namespace DigitalObjectFetcher.Download;

public sealed record DownloadResult(
    BibVid Item,
    string LocalFolder,
    int TotalFilesReferenced,
    int Downloaded,
    int Skipped,
    int Excluded,
    int Failed);

/// <summary>
/// For a given BibID/VID: recreates the item's sharded folder locally,
/// downloads and saves its METS, then downloads every file the METS
/// references (images, OCR text, etc.) into that same folder - mirroring
/// the original digital resource folder on disk.
/// </summary>
public sealed class DigitalObjectDownloader
{
    // TIFF preservation masters are routinely dark (not served publicly) even
    // when referenced in the METS - JP2 derivatives carry the same resolution
    // for practical purposes, so skip .tif/.tiff by default rather than eating
    // a guaranteed 404 per page.
    public static readonly IReadOnlySet<string> DefaultExcludedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".tif", ".tiff" };

    private readonly HttpClient _http;
    private readonly Uri _imageServerBaseUrl;
    private readonly string _outputRoot;
    private readonly int _delayMs;
    private readonly bool _skipExisting;
    private readonly IReadOnlySet<string> _excludedExtensions;

    public DigitalObjectDownloader(
        HttpClient http,
        Uri imageServerBaseUrl,
        string outputRoot,
        int delayMs = 250,
        bool skipExisting = true,
        IReadOnlySet<string>? excludedExtensions = null)
    {
        _http = http;
        _imageServerBaseUrl = imageServerBaseUrl;
        _outputRoot = outputRoot;
        _delayMs = delayMs;
        _skipExisting = skipExisting;
        _excludedExtensions = excludedExtensions ?? DefaultExcludedExtensions;
    }

    public async Task<DownloadResult> DownloadAsync(BibVid item, CancellationToken cancellationToken)
    {
        var localFolder = Path.Combine(_outputRoot, $"{item.BibId}_{item.Vid}");
        Directory.CreateDirectory(localFolder);

        var metsFileName = $"{item.BibId}_{item.Vid}.mets.xml";
        var metsLocalPath = Path.Combine(localFolder, metsFileName);

        string metsXml;
        if (_skipExisting && File.Exists(metsLocalPath))
        {
            metsXml = await File.ReadAllTextAsync(metsLocalPath, cancellationToken);
        }
        else
        {
            var metsUrl = ImageServerPathResolver.GetMetsUrl(_imageServerBaseUrl, item.BibId, item.Vid);
            metsXml = await _http.GetStringAsync(metsUrl, cancellationToken);
            await File.WriteAllTextAsync(metsLocalPath, metsXml, cancellationToken);
        }

        var fileNames = MetsFileReferenceParser.ExtractFileNames(metsXml);
        var itemFolderUrl = ImageServerPathResolver.GetItemFolderUrl(_imageServerBaseUrl, item.BibId, item.Vid);

        int downloaded = 0, skipped = 0, excluded = 0, failed = 0;

        foreach (var fileName in fileNames)
        {
            if (_excludedExtensions.Contains(Path.GetExtension(fileName)))
            {
                excluded++;
                continue;
            }

            var localFilePath = Path.Combine(localFolder, fileName);
            if (_skipExisting && File.Exists(localFilePath))
            {
                skipped++;
                continue;
            }

            var fileUrl = new Uri(itemFolderUrl, fileName);
            try
            {
                using var response = await _http.GetAsync(fileUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    failed++;
                    continue;
                }

                await using (var fileStream = File.Create(localFilePath))
                {
                    await response.Content.CopyToAsync(fileStream, cancellationToken);
                }

                downloaded++;
            }
            catch (IOException)
            {
                failed++;
            }
            catch (HttpRequestException)
            {
                failed++;
            }

            if (_delayMs > 0)
                await Task.Delay(_delayMs, cancellationToken);
        }

        return new DownloadResult(item, localFolder, fileNames.Count, downloaded, skipped, excluded, failed);
    }
}
