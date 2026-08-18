namespace ClevelandMuseumImporter
{
    /// <summary> Downloads image_full (a TIFF master) as-is - no IIIF-style size negotiation
    /// needed here, Cleveland's CDN just serves the file directly. </summary>
    public class ImageDownloader
    {
        private readonly HttpClient _http;

        public ImageDownloader(HttpClient http)
        {
            _http = http;
        }

        public async Task DownloadAsync(string url, string destinationPath, CancellationToken cancellationToken = default)
        {
            using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            await using FileStream fileStream = File.Create(destinationPath);
            await response.Content.CopyToAsync(fileStream, cancellationToken);
        }
    }
}
