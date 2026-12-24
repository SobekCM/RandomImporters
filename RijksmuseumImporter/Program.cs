using System.Text.RegularExpressions;
using SobekCM.Resource_Object.Configuration;

namespace RijksmuseumImporter
{
    public class Program
    {
        public static async Task<int> Main(string[] args)
        {
            CliOptions? options = CliOptions.Parse(args);
            if (options == null)
            {
                CliOptions.PrintUsage();
                return 1;
            }

            // The METS writer pulls its writing profile from ResourceObjectSettings.MetadataConfig.
            // The main SobekCM web app populates this by reading an XML config file at startup;
            // this standalone tool has none, so fall back to the library's own baked-in defaults.
            // Without this, Save_METS() writes only the bare XML declaration and silently discards
            // the failure - same fix as the sibling IiifImporter tool.
            ResourceObjectSettings.MetadataConfig.Set_Default_Values();
            ResourceObjectSettings.MetadataConfig.Finalize_Metadata_Configuration();

            if (!File.Exists(options.IdentifierListPath))
            {
                Console.WriteLine($"Identifier list file not found: {options.IdentifierListPath}");
                return 1;
            }

            CuratedList? curatedList = null;
            List<string> identifiers;
            if (options.IdentifierListPath.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                curatedList = CuratedList.Read(options.IdentifierListPath);
                identifiers = curatedList.Identifiers;
            }
            else
            {
                identifiers = File.ReadAllLines(options.IdentifierListPath)
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0)
                    .ToList();
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueIdentifiers = new List<string>();
            int duplicateCount = 0;

            foreach (string identifier in identifiers)
            {
                if (seen.Add(identifier))
                {
                    uniqueIdentifiers.Add(identifier);
                }
                else
                {
                    duplicateCount++;
                    Console.WriteLine($"Skipping duplicate identifier: {identifier}");
                }
            }

            Console.WriteLine($"Loaded {uniqueIdentifiers.Count} unique identifiers ({duplicateCount} duplicate(s) skipped) from {options.IdentifierListPath}");

            if (options.Limit.HasValue && options.Limit.Value < uniqueIdentifiers.Count)
            {
                uniqueIdentifiers = uniqueIdentifiers.Take(options.Limit.Value).ToList();
                Console.WriteLine($"Limiting run to the first {uniqueIdentifiers.Count} unique identifier(s) (--limit {options.Limit.Value})");
            }

            Directory.CreateDirectory(options.OutputFolder);

            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SobekCM-RijksmuseumImporter/1.0");

            var fetcher = new OaiRecordFetcher(http);
            var imageDownloader = new ImageDownloader(http, options.MaxImageSize);

            Console.WriteLine("Fetching set name lookup (OAI ListSets)...");
            Dictionary<string, string> setNameLookup = await SetNameLookup.FetchAsync(http);
            Console.WriteLine($"Loaded {setNameLookup.Count} set names.");

            (string bibPrefix, int bibNumber, int bibDigits) = ParseStartBibId(options.StartBibId);

            int successCount = 0;
            int failureCount = 0;
            int itemIndex = 0;
            var random = new Random();

            foreach (string identifier in uniqueIdentifiers)
            {
                itemIndex++;
                string bibId = bibPrefix + bibNumber.ToString().PadLeft(bibDigits, '0');
                const string vid = "00001";
                string itemFolder = Path.Combine(options.OutputFolder, $"{bibId}_{vid}");

                try
                {
                    Directory.CreateDirectory(itemFolder);

                    (RijksmuseumRecord record, string rawXml) = await fetcher.FetchAsync(identifier);
                    await File.WriteAllTextAsync(Path.Combine(itemFolder, "oai_record.xml"), rawXml);

                    ItemBuildResult result = await ItemBuilder.BuildAsync(record, identifier, bibId, vid, options.AggregationCodes, setNameLookup, http,
                        curatedList?.Title(identifier), options.SourceCode, options.SourceName);

                    foreach (string unmapped in record.UnmappedFields)
                        Console.WriteLine($"  [{bibId}] unmapped metadata field: {unmapped}");

                    if (options.DownloadImages)
                    {
                        foreach (PageImageInfo page in result.Pages)
                        {
                            (int actualWidth, int actualHeight) = await imageDownloader.DownloadAsync(page.ServiceBaseUrl, Path.Combine(itemFolder, page.FileName));

                            // info.json reports the image's native resolution, but Rijksmuseum's
                            // "max" IIIF size is capped below that - correct the METS file entry
                            // to the dimensions actually delivered rather than the pre-download estimate.
                            if (actualWidth > 0 && actualHeight > 0)
                            {
                                page.FileInfo.Width = (ushort) Math.Clamp(actualWidth, 0, ushort.MaxValue);
                                page.FileInfo.Height = (ushort) Math.Clamp(actualHeight, 0, ushort.MaxValue);
                            }
                        }

                        // The main thumbnail is left blank: the Builder makes the thumbnails
                        // and chooses it.
                    }

                    result.Item.Source_Directory = itemFolder;
                    result.Item.Save_METS();

                    Console.WriteLine($"[{bibId}] {identifier} -> {itemFolder}");
                    curatedList?.Assigned(identifier, bibId, vid);
                    successCount++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FAILED {identifier} ({bibId}): {ex.Message}");
                    failureCount++;
                }

                bibNumber++;

                if (options.DelayMs > 0 && itemIndex < uniqueIdentifiers.Count)
                {
                    // Jittered: somewhere between 1x and 2x the requested delay, so a batch run
                    // doesn't hit the remote server on a perfectly predictable cadence.
                    int jitteredDelayMs = (int) (options.DelayMs * (1.0 + random.NextDouble()));
                    await Task.Delay(jitteredDelayMs);
                }
            }

            if (curatedList != null)
            {
                string manifestPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.OutputFolder));
                manifestPath = Path.Combine(Path.GetDirectoryName(manifestPath) ?? manifestPath, $"{options.StartBibId}_manifest.csv");
                curatedList.Write_Manifest(manifestPath);
                Console.WriteLine($"Wrote {manifestPath}");
            }

            Console.WriteLine($"Done. {successCount} succeeded, {failureCount} failed.");
            return failureCount == 0 ? 0 : 2;
        }

        private static (string Prefix, int Number, int Digits) ParseStartBibId(string startBibId)
        {
            Match match = Regex.Match(startBibId, @"^([A-Za-z]+)(\d+)$");
            if (!match.Success)
                throw new ArgumentException($"--start-bibid '{startBibId}' must be a letter prefix followed by digits (e.g. RM00000001)");

            string prefix = match.Groups[1].Value;
            string digitsText = match.Groups[2].Value;
            return (prefix, int.Parse(digitsText), digitsText.Length);
        }
    }
}
