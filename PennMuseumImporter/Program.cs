using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration;
using SobekCM.Resource_Object.Configuration;

namespace PennMuseumImporter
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
            // the failure - same fix as the sibling importer tools.
            ResourceObjectSettings.MetadataConfig.Set_Default_Values();
            ResourceObjectSettings.MetadataConfig.Finalize_Metadata_Configuration();

            if (!File.Exists(options.CsvPath))
            {
                Console.WriteLine($"CSV file not found: {options.CsvPath}");
                return 1;
            }

            List<PennRecord> records = ReadCsv(options.CsvPath);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueRecords = new List<PennRecord>();
            int duplicateCount = 0;

            foreach (PennRecord record in records)
            {
                if (seen.Add(record.Identifier))
                {
                    uniqueRecords.Add(record);
                }
                else
                {
                    duplicateCount++;
                    Console.WriteLine($"Skipping duplicate identifier: {record.Identifier}");
                }
            }

            Console.WriteLine($"Loaded {uniqueRecords.Count} unique rows ({duplicateCount} duplicate(s) skipped) from {options.CsvPath}");

            if (options.Limit.HasValue && options.Limit.Value < uniqueRecords.Count)
            {
                uniqueRecords = uniqueRecords.Take(options.Limit.Value).ToList();
                Console.WriteLine($"Limiting run to the first {uniqueRecords.Count} unique row(s) (--limit {options.Limit.Value})");
            }

            Directory.CreateDirectory(options.OutputFolder);

            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SobekCM-PennMuseumImporter/1.0");

            var imageDownloader = new ImageDownloader(http);
            var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

            (string bibPrefix, int bibNumber, int bibDigits) = ParseStartBibId(options.StartBibId);

            int successCount = 0;
            int failureCount = 0;
            int itemIndex = 0;
            var random = new Random();

            foreach (PennRecord record in uniqueRecords)
            {
                itemIndex++;
                string bibId = bibPrefix + bibNumber.ToString().PadLeft(bibDigits, '0');
                const string vid = "00001";
                string itemFolder = Path.Combine(options.OutputFolder, $"{bibId}_{vid}");

                try
                {
                    Directory.CreateDirectory(itemFolder);

                    await File.WriteAllTextAsync(Path.Combine(itemFolder, "source_record.json"), JsonSerializer.Serialize(record, jsonOptions));

                    ItemBuildResult result = ItemBuilder.Build(record, bibId, vid);

                    if (options.DownloadImages)
                    {
                        foreach (PageImageInfo page in result.Pages)
                        {
                            (int actualWidth, int actualHeight) = await imageDownloader.DownloadAsync(page.ImageUrl, Path.Combine(itemFolder, page.FileName));

                            if (actualWidth > 0 && actualHeight > 0)
                            {
                                page.FileInfo.Width = (ushort) Math.Clamp(actualWidth, 0, ushort.MaxValue);
                                page.FileInfo.Height = (ushort) Math.Clamp(actualHeight, 0, ushort.MaxValue);
                            }
                        }

                        if (result.Pages.Count > 0)
                            result.Item.Behaviors.Main_Thumbnail = result.Pages[0].FileName;
                    }

                    result.Item.Source_Directory = itemFolder;
                    result.Item.Save_METS();

                    Console.WriteLine($"[{bibId}] {record.Identifier} ({result.Pages.Count} image(s)) -> {itemFolder}");
                    successCount++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FAILED {record.Identifier} ({bibId}): {ex.Message}");
                    failureCount++;
                }

                bibNumber++;

                if (options.DelayMs > 0 && itemIndex < uniqueRecords.Count)
                {
                    // Jittered: somewhere between 1x and 2x the requested delay, so a batch run
                    // doesn't hit the remote server on a perfectly predictable cadence.
                    int jitteredDelayMs = (int) (options.DelayMs * (1.0 + random.NextDouble()));
                    await Task.Delay(jitteredDelayMs);
                }
            }

            Console.WriteLine($"Done. {successCount} succeeded, {failureCount} failed.");
            return failureCount == 0 ? 0 : 2;
        }

        private static List<PennRecord> ReadCsv(string csvPath)
        {
            using var reader = new StreamReader(csvPath, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var config = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                MissingFieldFound = null,
                BadDataFound = null
            };
            using var csv = new CsvReader(reader, config);
            return csv.GetRecords<PennRecord>().ToList();
        }

        private static (string Prefix, int Number, int Digits) ParseStartBibId(string startBibId)
        {
            Match match = Regex.Match(startBibId, @"^([A-Za-z]+)(\d+)$");
            if (!match.Success)
                throw new ArgumentException($"--start-bibid '{startBibId}' must be a letter prefix followed by digits (e.g. UP00000001)");

            string prefix = match.Groups[1].Value;
            string digitsText = match.Groups[2].Value;
            return (prefix, int.Parse(digitsText), digitsText.Length);
        }
    }
}
