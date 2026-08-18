namespace PennMuseumImporter
{
    /// <summary> Downloads a Penn Museum image_urls entry as-is (already a properly-sized JPEG,
    /// no IIIF-style size negotiation needed) and reads its actual pixel dimensions straight out
    /// of the downloaded bytes - same JPEG SOF-marker parser used in RijksmuseumImporter, since
    /// the CSV gives no width/height for these images at all. </summary>
    public class ImageDownloader
    {
        private readonly HttpClient _http;

        public ImageDownloader(HttpClient http)
        {
            _http = http;
        }

        public async Task<(int Width, int Height)> DownloadAsync(string url, string destinationPath, CancellationToken cancellationToken = default)
        {
            byte[] bytes = await _http.GetByteArrayAsync(url, cancellationToken);
            await File.WriteAllBytesAsync(destinationPath, bytes, cancellationToken);

            return ReadJpegDimensions(bytes);
        }

        /// <summary> Reads pixel width/height straight out of a JPEG's SOF (Start Of Frame)
        /// marker segment - avoids taking a dependency on an imaging library just to confirm
        /// what the server delivered. Returns (0, 0) if it isn't a recognizable JPEG. </summary>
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
