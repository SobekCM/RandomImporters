using System.Text.Json;
using SobekCM.Resource_Object;
using SobekCM.Resource_Object.Bib_Info;
using SobekCM.Resource_Object.Divisions;

namespace RijksmuseumImporter
{
    /// <summary> One image worth of info, used both to build the METS fileSec entry and
    /// (optionally) to drive the actual image download, so the two always agree on filename.
    /// FileInfo is the same SobekCM_File_Info instance already added to the page's Files
    /// collection, exposed here so its Width/Height can be corrected after an actual download -
    /// info.json reports the image's native resolution, but Rijksmuseum's "max" IIIF size
    /// request is capped below that (an area limit on their image service), so the placeholder
    /// dimensions from info.json don't necessarily match what actually gets downloaded. </summary>
    public record PageImageInfo(string FileName, string ServiceBaseUrl, SobekCM_File_Info FileInfo);

    public class ItemBuildResult
    {
        public required SobekCM_Item Item { get; init; }
        public List<PageImageInfo> Pages { get; } = new();
    }

    /// <summary> Maps a Rijksmuseum OAI-PMH Dublin Core record into a new, from-scratch
    /// SobekCM_Item. Modeled on SobekCM.Resource_Object.Testing.Test_Bib_Package as the
    /// canonical in-code (no template XML, no DB) construction example - same approach used
    /// by the sibling IiifImporter tool. </summary>
    public static class ItemBuilder
    {
        public static async Task<ItemBuildResult> BuildAsync(RijksmuseumRecord record, string identifierUrl, string bibId, string vid, IReadOnlyList<string> aggregationCodes, IReadOnlyDictionary<string, string> setNameLookup, HttpClient http, string? catalogTitle = null, string? sourceCode = null, string? sourceName = null)
        {
            var item = new SobekCM_Item
            {
                BibID = bibId,
                VID = vid
            };

            Bibliographic_Info bibInfo = item.Bib_Info;

            // SobekCM_Item has no dedicated Painting/Drawing/Print type - this codebase's own
            // MODS-type reverse mapping (Bibliographic_Info.cs) treats any flat 2D work (MODS
            // "still image", which covers paintings/drawings/prints, not just literal photography)
            // as TypeOfResource_SobekCM_Enum.Photograph; Artifact maps to MODS "three dimensional
            // object" and would be wrong for the flat artwork these sets contain.
            bibInfo.SobekCM_Type = TypeOfResource_SobekCM_Enum.Photograph;

            foreach (string code in aggregationCodes)
                item.Behaviors.Add_Aggregation(code);

            // ----- Title -----
            // A curated list's own title wins, keeping the museum's title as an alternative.
            string recordTitle = !string.IsNullOrWhiteSpace(record.Title) ? record.Title : "Untitled";
            if (string.IsNullOrWhiteSpace(catalogTitle))
            {
                bibInfo.Main_Title.Title = recordTitle;
            }
            else
            {
                bibInfo.Main_Title.Title = catalogTitle;
                if (!string.IsNullOrWhiteSpace(record.Title) && !string.Equals(record.Title, catalogTitle, StringComparison.OrdinalIgnoreCase))
                    bibInfo.Add_Other_Title(record.Title, Title_Type_Enum.Alternative).Language = "nl";
            }

            // ----- Source institution -----
            if (!string.IsNullOrWhiteSpace(sourceCode))
            {
                bibInfo.Source.Code = sourceCode;
                bibInfo.Source.Statement = sourceName ?? string.Empty;
            }

            // ----- Creator -----
            if (!string.IsNullOrWhiteSpace(record.Creator))
            {
                bibInfo.Main_Entity_Name.Name_Type = Name_Info_Type_Enum.Personal;
                bibInfo.Main_Entity_Name.Full_Name = record.Creator;
                bibInfo.Main_Entity_Name.Add_Role("Creator");
            }

            // ----- Date -----
            if (!string.IsNullOrWhiteSpace(record.Date))
                bibInfo.Origin_Info.Date_Issued = record.Date;

            if (record.OtherDates.Count > 0)
                bibInfo.Add_Note("Other dates in the museum's record: " + string.Join("; ", record.OtherDates));

            // ----- Description -----
            if (!string.IsNullOrWhiteSpace(record.Description))
                bibInfo.Add_Abstract(record.Description, "nl");

            // ----- Materials / technique -----
            if (record.Formats.Count > 0)
                bibInfo.Original_Description.Add_Note("Materials/technique: " + string.Join(", ", record.Formats));

            // ----- Accession number -----
            if (!string.IsNullOrWhiteSpace(record.AccessionNumber))
                bibInfo.Add_Identifier(record.AccessionNumber, "Accession Number");

            // ----- Genres (kept as the original Dutch dc:type terms) -----
            foreach (string type in record.Types)
                bibInfo.Add_Genre(type);

            // ----- Topical subjects (dc:subject, plus the names of every OAI set this record
            // belongs to - resolved via setNameLookup, skipping anything already present as a
            // topic so a record's own dc:subject values always take precedence) -----
            var addedSubjectTopics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string subject in record.Subjects)
            {
                if (addedSubjectTopics.Add(subject))
                    bibInfo.Add_Subject().Add_Topic(subject);
            }

            foreach (string setSpec in record.SetSpecs)
            {
                if (setNameLookup.TryGetValue(setSpec, out string? setName)
                    && !string.IsNullOrWhiteSpace(setName)
                    && addedSubjectTopics.Add(setName))
                {
                    bibInfo.Add_Subject().Add_Topic(setName);
                }
            }

            // ----- Geographic coverage -----
            foreach (string coverage in record.Coverages)
                bibInfo.Add_Subject().Add_Geographic(coverage);

            // ----- Rights -----
            if (!string.IsNullOrWhiteSpace(record.Rights))
            {
                bibInfo.Add_AccessCondition(new AccessCondition_Info
                {
                    Text = "Public Domain",
                    Type = "use and reproduction",
                    URI = record.Rights
                });
            }

            // ----- Attribution / source record link -----
            bibInfo.Add_Note("Rijksmuseum, Amsterdam", Note_Type_Enum.Source, "Attribution");
            bibInfo.Location.Other_URL = identifierUrl;
            bibInfo.Location.Other_URL_Display_Label = "Rijksmuseum";

            var result = new ItemBuildResult { Item = item };
            await Build_Divisions(item, bibId, record.ImageUrls, result.Pages, http);

            return result;
        }

        private static async Task Build_Divisions(SobekCM_Item item, string bibId, List<string> imageUrls, List<PageImageInfo> pages, HttpClient http)
        {
            var mainDivision = new Division_TreeNode("Main", string.Empty);
            item.Divisions.Physical_Tree.Roots.Add(mainDivision);

            int pageNumber = 0;
            foreach (string imageUrl in imageUrls)
            {
                pageNumber++;

                var pageNode = new Page_TreeNode($"Page {pageNumber}");
                mainDivision.Nodes.Add(pageNode);

                string fileName = $"{bibId}_{pageNumber:0000}.jpg";
                string serviceBaseUrl = GetImageServiceBaseUrl(imageUrl);
                (int width, int height) = await GetImageDimensionsAsync(http, serviceBaseUrl);

                ushort clampedWidth = (ushort) Math.Clamp(width, 0, ushort.MaxValue);
                ushort clampedHeight = (ushort) Math.Clamp(height, 0, ushort.MaxValue);

                var fileInfo = new SobekCM_File_Info(fileName, clampedWidth, clampedHeight);
                pageNode.Files.Add(fileInfo);

                pages.Add(new PageImageInfo(fileName, serviceBaseUrl, fileInfo));
            }
        }

        /// <summary> A IIIF Image API request URL has the shape
        /// {scheme}://{host}/{...}/{identifier}/{region}/{size}/{rotation}/{quality}.{format} -
        /// strips the last four path segments (region/size/rotation/quality.format) to recover
        /// the image service base, e.g. "https://iiif.micr.io/EFbhn/full/max/0/default.jpg"
        /// -&gt; "https://iiif.micr.io/EFbhn". </summary>
        private static string GetImageServiceBaseUrl(string imageRequestUrl)
        {
            string[] segments = imageRequestUrl.Split('/');
            if (segments.Length <= 4)
                return imageRequestUrl;

            return string.Join('/', segments.Take(segments.Length - 4));
        }

        private static async Task<(int Width, int Height)> GetImageDimensionsAsync(HttpClient http, string serviceBaseUrl)
        {
            try
            {
                string json = await http.GetStringAsync($"{serviceBaseUrl}/info.json");
                using JsonDocument doc = JsonDocument.Parse(json);
                int width = doc.RootElement.TryGetProperty("width", out JsonElement w) ? w.GetInt32() : 0;
                int height = doc.RootElement.TryGetProperty("height", out JsonElement h) ? h.GetInt32() : 0;
                return (width, height);
            }
            catch
            {
                // Best-effort - a missing/unreachable info.json just means the METS file entry
                // gets 0x0 dimensions rather than blocking the whole item.
                return (0, 0);
            }
        }
    }
}
