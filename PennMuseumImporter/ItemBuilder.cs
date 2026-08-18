using SobekCM.Resource_Object;
using SobekCM.Resource_Object.Bib_Info;
using SobekCM.Resource_Object.Divisions;
using SobekCM.Resource_Object.Metadata_Modules;
using SobekCM.Resource_Object.Metadata_Modules.VRACore;

namespace PennMuseumImporter
{
    public record PageImageInfo(string FileName, string ImageUrl, SobekCM_File_Info FileInfo);

    public class ItemBuildResult
    {
        public required SobekCM_Item Item { get; init; }
        public List<PageImageInfo> Pages { get; } = new();
    }

    /// <summary> Maps a Penn Museum Open Access CSV row (Egyptian_WithImages.csv) into a new,
    /// from-scratch SobekCM_Item. Same MODS/VRACore split established by IiifImporter,
    /// RijksmuseumImporter, and ClevelandMuseumImporter - primary bibliographic data into
    /// Bib_Info (MODS); technique/materials/measurements/cultural context/inscriptions/
    /// style-period (fields MODS has no slot for) into VRACore_Info. </summary>
    public static class ItemBuilder
    {
        private const string TermsUrl = "https://www.penn.museum/about/statements-and-policies/terms-and-conditions";

        public static ItemBuildResult Build(PennRecord record, string bibId, string vid)
        {
            var item = new SobekCM_Item
            {
                BibID = bibId,
                VID = vid
            };

            Bibliographic_Info bibInfo = item.Bib_Info;

            // Physical museum artifacts, not flat 2D works - same reasoning as ClevelandMuseumImporter.
            bibInfo.SobekCM_Type = TypeOfResource_SobekCM_Enum.Artifact;

            // ----- Title (objectName is the reliable field here - title is populated on only
            // 2 of 2,000 sampled rows) -----
            bibInfo.Main_Title.Title = !PennRecord.IsEmpty(record.Title) ? record.Title
                : !PennRecord.IsEmpty(record.ObjectName) ? record.ObjectName
                : "Untitled";

            // ----- Creator(s) -----
            Map_Creators(bibInfo, record.Creator);

            // ----- Date -----
            if (!PennRecord.IsEmpty(record.DateMade))
                bibInfo.Origin_Info.Date_Issued = record.DateMade;

            // ----- Identifier -----
            if (!PennRecord.IsEmpty(record.Identifier))
                bibInfo.Add_Identifier(record.Identifier, "Accession Number");

            // ----- Notes -----
            if (!PennRecord.IsEmpty(record.CreditLine))
                bibInfo.Add_Note(record.CreditLine, Note_Type_Enum.Acquisition);

            if (!PennRecord.IsEmpty(record.SiteName))
                bibInfo.Add_Note(record.SiteName, Note_Type_Enum.Local, "Site");

            if (!PennRecord.IsEmpty(record.Locus))
                bibInfo.Add_Note(record.Locus, Note_Type_Enum.Local, "Locus");

            if (!PennRecord.IsEmpty(record.CuratorialSection))
                bibInfo.Add_Note(record.CuratorialSection, Note_Type_Enum.NONE, "Curatorial Section");

            // ----- Rights (no per-object data exists - static pointer per user's decision) -----
            if (!PennRecord.IsEmpty(record.RecordUrl))
            {
                bibInfo.Add_Note($"See {record.RecordUrl} for object details. For additional permission information, see {TermsUrl}", Note_Type_Enum.Restriction);
                bibInfo.Location.Other_URL = record.RecordUrl;
                bibInfo.Location.Other_URL_Display_Label = "Penn Museum";
            }

            // ----- Geographic subjects -----
            foreach (string place in PennRecord.SplitMultiValue(record.PlaceName))
                bibInfo.Add_Subject().Add_Geographic(place);

            // ----- Topical subjects (iconography - MODS has no dedicated iconography slot) -----
            foreach (string topic in PennRecord.SplitMultiValue(record.Iconography).Concat(PennRecord.SplitMultiValue(record.IconographySubject)))
                bibInfo.Add_Subject().Add_Topic(topic);

            // ----- Abstract -----
            if (!PennRecord.IsEmpty(record.Description))
                bibInfo.Add_Abstract(record.Description, "en");

            // ----- VRACore (supplementary - fields MODS has no slot for) -----
            Map_VRACore(item, record);

            // ----- Divisions / files -----
            var result = new ItemBuildResult { Item = item };
            Build_Divisions(item, bibId, record.GetImageUrls(), result.Pages);

            return result;
        }

        private static void Map_Creators(Bibliographic_Info bibInfo, string creatorField)
        {
            List<string> names = PennRecord.SplitMultiValue(creatorField);
            bool first = true;

            foreach (string name in names)
            {
                if (first)
                {
                    bibInfo.Main_Entity_Name.Name_Type = Name_Info_Type_Enum.Personal;
                    bibInfo.Main_Entity_Name.Full_Name = name;
                    first = false;
                }
                else
                {
                    bibInfo.Add_Named_Entity(new Name_Info { Name_Type = Name_Info_Type_Enum.Personal, Full_Name = name });
                }
            }
        }

        private static void Map_VRACore(SobekCM_Item item, PennRecord record)
        {
            var vra = new VRACore_Info();

            foreach (string culture in PennRecord.SplitMultiValue(record.Culture).Concat(PennRecord.SplitMultiValue(record.CultureArea)))
                vra.Add_Cultural_Context(culture);

            foreach (string period in PennRecord.SplitMultiValue(record.Period))
                vra.Add_Style_Period(period);

            foreach (string material in PennRecord.SplitMultiValue(record.Material))
                vra.Add_Material(material, string.Empty);

            foreach (string technique in PennRecord.SplitMultiValue(record.Technique))
                vra.Add_Technique(technique);

            if (!PennRecord.IsEmpty(record.InscriptionMarkLanguage))
                vra.Add_Inscription(record.InscriptionMarkLanguage);

            string? dimensions = BuildDimensionString(record);
            if (dimensions != null)
                vra.Add_Measurement(dimensions, record.MeasurementUnit);

            if (!PennRecord.IsEmpty(record.Weight))
                vra.Add_Measurement($"Weight: {record.Weight}", record.MeasurementUnit);

            if (vra.hasData)
                item.Add_Metadata_Module(GlobalVar.VRACORE_METADATA_MODULE_KEY, vra);
        }

        private static string? BuildDimensionString(PennRecord record)
        {
            var parts = new List<string>();

            if (!PennRecord.IsEmpty(record.Length)) parts.Add($"L: {record.Length}");
            if (!PennRecord.IsEmpty(record.Width)) parts.Add($"W: {record.Width}");
            if (!PennRecord.IsEmpty(record.Height)) parts.Add($"H: {record.Height}");
            if (!PennRecord.IsEmpty(record.Depth)) parts.Add($"D: {record.Depth}");
            if (!PennRecord.IsEmpty(record.Thickness)) parts.Add($"T: {record.Thickness}");
            if (!PennRecord.IsEmpty(record.OutsideDiameter)) parts.Add($"Diam: {record.OutsideDiameter}");

            return parts.Count > 0 ? string.Join(" x ", parts) : null;
        }

        private static void Build_Divisions(SobekCM_Item item, string bibId, List<string> imageUrls, List<PageImageInfo> pages)
        {
            if (imageUrls.Count == 0)
                return;

            var mainDivision = new Division_TreeNode("Main", string.Empty);
            item.Divisions.Physical_Tree.Roots.Add(mainDivision);

            int pageNumber = 0;
            foreach (string imageUrl in imageUrls)
            {
                pageNumber++;

                var pageNode = new Page_TreeNode($"Page {pageNumber}");
                mainDivision.Nodes.Add(pageNode);

                string fileName = $"{bibId}_{pageNumber:0000}.jpg";

                // No dimensions given anywhere in the CSV for these images - placeholder 0x0,
                // corrected post-download by ImageDownloader's JPEG SOF-marker reader when
                // --download-images is used (same approach as RijksmuseumImporter).
                var fileInfo = new SobekCM_File_Info(fileName, 0, 0);
                pageNode.Files.Add(fileInfo);

                pages.Add(new PageImageInfo(fileName, imageUrl, fileInfo));
            }
        }
    }
}
