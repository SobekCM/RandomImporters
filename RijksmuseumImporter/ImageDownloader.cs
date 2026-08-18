namespace RijksmuseumImporter
{
    /// <summary> Downloads a derivative of a IIIF Image API resource from Rijksmuseum's
    /// micr.io (Micrio) image service. When a max size is given, requests it via the "!w,h"
    /// sizing syntax; when no max size is given, requests the "max" size - Rijksmuseum's own
    /// dc:relation links already point at "full/max/0/default.jpg". Note that "max" is capped
    /// by an area limit on their image service and is NOT always the image's true native
    /// resolution (info.json reports the native size, which can be larger than what "max"
    /// actually delivers) - callers should trust the dimensions DownloadAsync returns, read
    /// from the downloaded bytes themselves, over any pre-download info.json estimate. </summary>
    public class ImageDownloader
    {
        private readonly HttpClient _http;
        private readonly int? _maxSize;

        public ImageDownloader(HttpClient http, int? maxSize)
        {
            _http = http;
            _maxSize = maxSize;
        }

        /// <summary> Downloads the image and returns its actual pixel dimensions as read from
        /// the downloaded JPEG bytes (0,0 if they can't be determined). </summary>
        public async Task<(int Width, int Height)> DownloadAsync(string imageServiceBaseUrl, string destinationPath, CancellationToken cancellationToken = default)
        {
            string sizeSegment = _maxSize.HasValue ? $"!{_maxSize},{_maxSize}" : "max";
            string url = $"{imageServiceBaseUrl.TrimEnd('/')}/full/{sizeSegment}/0/default.jpg";

            byte[] bytes = await _http.GetByteArrayAsync(url, cancellationToken);
            await File.WriteAllBytesAsync(destinationPath, bytes, cancellationToken);

            return ReadJpegDimensions(bytes);
        }

        public async Task DownloadFileAsync(string url, string destinationPath, CancellationToken cancellationToken = default)
        {
            using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            await using FileStream fileStream = File.Create(destinationPath);
            await response.Content.CopyToAsync(fileStream, cancellationToken);
        }

        /// <summary> Reads pixel width/height straight out of a JPEG's SOF (Start Of Frame)
        /// marker segment - avoids taking a dependency on an imaging library just to confirm
        /// what dimensions the server actually delivered. Returns (0, 0) if it isn't a
        /// recognizable JPEG. </summary>
        private static (int Width, int Height) ReadJpegDimensions(byte[] bytes)
        {
            if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                return (0, 0);

            int i = 2;
            while (i + 8 < bytes.Length)
            {
                if (bytes[i] != 0xFF)
                {
                    i++;
                    continue;
                }

                byte marker = bytes[i + 1];

                // SOF0-SOF3, SOF5-SOF7, SOF9-SOF11, SOF13-SOF15 all carry width/height in the
                // same position; skip the multi-scan (0xC4/0xC8/0xCC) markers which aren't SOF.
                bool isSofMarker = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isSofMarker)
                {
                    int height = (bytes[i + 5] << 8) | bytes[i + 6];
                    int width = (bytes[i + 7] << 8) | bytes[i + 8];
                    return (width, height);
                }

                int segmentLength = (bytes[i + 2] << 8) | bytes[i + 3];
                i += 2 + segmentLength;
            }

            return (0, 0);
        }
    }
}
