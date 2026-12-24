namespace RijksmuseumImporter
{
    public class CliOptions
    {
        public required string IdentifierListPath { get; init; }
        public required string OutputFolder { get; init; }
        public string StartBibId { get; init; } = "RM00000001";
        public List<string> AggregationCodes { get; init; } = new();
        public bool DownloadImages { get; init; }

        /// <summary> Source institution code and name; not written when not given </summary>
        public string? SourceCode { get; init; }
        public string? SourceName { get; init; }

        /// <summary> Max width/height in pixels to request when downloading images.
        /// Null means no limit - request the "max" IIIF size (Rijksmuseum's own top resolution). </summary>
        public int? MaxImageSize { get; init; }

        /// <summary> Maximum number of identifiers to process, after de-duplication.
        /// Null means no limit - process every identifier in the list. </summary>
        public int? Limit { get; init; }

        /// <summary> Pause, in milliseconds, between items (before starting the next
        /// identifier's GetRecord fetch/downloads) so as not to hammer the remote server. </summary>
        public int DelayMs { get; init; } = 500;

        public static CliOptions? Parse(string[] args)
        {
            var positional = new List<string>();
            string startBibId = "RM00000001";
            var aggregationCodes = new List<string>();
            bool downloadImages = false;
            string? sourceCode = null;
            string? sourceName = null;
            int? maxImageSize = null;
            int? limit = null;
            int delayMs = 500;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--start-bibid":
                        if (++i >= args.Length) return null;
                        startBibId = args[i];
                        break;

                    case "--aggregation":
                        if (++i >= args.Length) return null;
                        aggregationCodes.Add(args[i]);
                        break;

                    case "--source":
                        if (i + 2 >= args.Length) return null;
                        sourceCode = args[++i];
                        sourceName = args[++i];
                        break;

                    case "--download-images":
                        downloadImages = true;
                        break;

                    case "--max-image-size":
                        if (++i >= args.Length) return null;
                        if (!int.TryParse(args[i], out int parsedMaxImageSize)) return null;
                        maxImageSize = parsedMaxImageSize;
                        break;

                    case "--limit":
                        if (++i >= args.Length) return null;
                        if (!int.TryParse(args[i], out int parsedLimit)) return null;
                        limit = parsedLimit;
                        break;

                    case "--delay-ms":
                        if (++i >= args.Length) return null;
                        if (!int.TryParse(args[i], out delayMs) || delayMs < 0) return null;
                        break;

                    case "-h":
                    case "--help":
                        return null;

                    default:
                        positional.Add(arg);
                        break;
                }
            }

            if (positional.Count != 2)
                return null;

            return new CliOptions
            {
                IdentifierListPath = positional[0],
                OutputFolder = positional[1],
                StartBibId = startBibId,
                AggregationCodes = aggregationCodes,
                DownloadImages = downloadImages,
                SourceCode = sourceCode,
                SourceName = sourceName,
                MaxImageSize = maxImageSize,
                Limit = limit,
                DelayMs = delayMs
            };
        }

        public static void PrintUsage()
        {
            Console.WriteLine("""
                RijksmuseumImporter - imports Rijksmuseum OAI-PMH records into SobekCM METS packages

                Usage:
                  RijksmuseumImporter <identifier-list-path> <output-folder> [options]

                Arguments:
                  <identifier-list-path>  Path to a text file with one OAI identifier URL per line
                                           (e.g. https://id.rijksmuseum.nl/200105851), no header;
                                           or a curated .csv with a header row and a PersistentURL
                                           column, plus an optional CatalogTitle column: that title
                                           becomes the item's main title and the museum's own (Dutch)
                                           title, when different, an alternative title. All of the
                                           sheet's columns are written, with the BibIDs assigned, to
                                           "{first BibID}_manifest.csv" beside the output folder
                  <output-folder>         Folder to write "{BibID}_{VID}" item folders into

                Options:
                  --start-bibid ID    First BibID to assign (default: RM00000001)
                  --aggregation CODE  Aggregation code to add to every item (repeatable)
                  --source CODE NAME  Source institution code and name (default: none)
                  --download-images   Download images via the IIIF Image API (default: off)
                  --max-image-size N  Max width/height in pixels when downloading images (default: no limit - top resolution)
                  --limit N           Only process the first N unique identifiers (default: no limit - process all); useful for a quick test run
                  --delay-ms N        Pause N milliseconds between items, to go easy on the remote server (default: 500)
                """);
        }
    }
}
