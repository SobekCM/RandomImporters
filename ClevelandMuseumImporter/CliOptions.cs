namespace ClevelandMuseumImporter
{
    public class CliOptions
    {
        public required string CsvPath { get; init; }
        public required string OutputFolder { get; init; }
        public string StartBibId { get; init; } = "CM00000001";
        public List<string> AggregationCodes { get; init; } = new();
        public bool DownloadImages { get; init; }
        public int? Limit { get; init; }
        public int DelayMs { get; init; } = 500;

        public static CliOptions? Parse(string[] args)
        {
            var positional = new List<string>();
            string startBibId = "CM00000001";
            var aggregationCodes = new List<string>();
            bool downloadImages = false;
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

                    case "--download-images":
                        downloadImages = true;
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
                CsvPath = positional[0],
                OutputFolder = positional[1],
                StartBibId = startBibId,
                AggregationCodes = aggregationCodes,
                DownloadImages = downloadImages,
                Limit = limit,
                DelayMs = delayMs
            };
        }

        public static void PrintUsage()
        {
            Console.WriteLine("""
                ClevelandMuseumImporter - imports Cleveland Museum of Art Open Access CSV rows into SobekCM METS packages

                Usage:
                  ClevelandMuseumImporter <csv-path> <output-folder> [options]

                Arguments:
                  <csv-path>          Path to a Cleveland Museum of Art Open Access CSV (e.g. Egypt.csv)
                  <output-folder>     Folder to write "{BibID}_{VID}" item folders into

                Options:
                  --start-bibid ID    First BibID to assign (default: CM00000001)
                  --aggregation CODE  Aggregation code to add to every item (repeatable)
                  --download-images   Download image_full (a TIFF master) for each item (default: off)
                  --limit N           Only process the first N unique rows (default: no limit - process all); useful for a quick test run
                  --delay-ms N        Pause N milliseconds between items, to go easy on the remote server (default: 500)
                """);
        }
    }
}
