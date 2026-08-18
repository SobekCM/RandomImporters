using SobekCM.Resource_Object;
using SobekCM.Resource_Object.Bib_Info;
using SobekCM.Resource_Object.Divisions;
using SobekCM.Resource_Object.Metadata_Modules;
using SobekCM.Resource_Object.Metadata_Modules.VRACore;

namespace ClevelandMuseumImporter
{
    public class ItemBuildResult
    {
        public required SobekCM_Item Item { get; init; }
        public string? ImageFileName { get; set; }
        public string? ImageUrl { get; set; }
    }

    /// <summary> Maps a Cleveland Museum of Art Open Access CSV row into a new, from-scratch
    /// SobekCM_Item. Modeled on SobekCM.Resource_Object.Testing.Test_Bib_Package (no template
    /// XML, no DB) - same approach used by the sibling IiifImporter/RijksmuseumImporter tools.
    /// Primary bibliographic data goes into Bib_Info (MODS); anything MODS has no slot for -
    /// technique, materials, measurements, cultural context, inscriptions, state/edition - goes
    /// into VRACore_Info instead, per the project's established MODS/VRACore split. </summary>
    public static class ItemBuilder
    {
        /// <summary> Cleveland's CSV export represents an empty value inconsistently: some
        /// columns are a blank string when empty, but ones backed by a list/dict type on their
        /// end (creators, citations, provenance, inscriptions, support_materials, and possibly
        /// others in a future pull) show up as the literal text "[]" or "{}" instead. Confirmed
        /// live against the real dataset - e.g. every row in Egypt.csv has creators="[]" (ancient
        /// artifacts rarely have a named individual creator on record). Used everywhere a field
        /// is checked, not just the fields already known to do this, since which fields exhibit
        /// it isn't documented anywhere and could change on a future data pull. </summary>
        private static bool IsEmpty(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim() is "[]" or "{}";

        public static ItemBuildResult Build(ClevelandRecord record, string bibId, string vid)
        {
            var item = new SobekCM_Item
            {
                BibID = bibId,
                VID = vid
            };

            Bibliographic_Info bibInfo = item.Bib_Info;

            // Physical museum artifacts, not flat 2D works - Artifact -> MODS "three dimensional
            // object" is the correct mapping here (unlike the Rijksmuseum paintings/drawings case).
            bibInfo.SobekCM_Type = TypeOfResource_SobekCM_Enum.Artifact;

            // ----- Title -----
            bibInfo.Main_Title.Title = !IsEmpty(record.Title) ? record.Title : "Untitled";

            // ----- Creators -----
            Map_Creators(bibInfo, record.Creators);

            // ----- Date -----
            if (!IsEmpty(record.CreationDate))
                bibInfo.Origin_Info.Date_Issued = record.CreationDate;

            // ----- Identifiers -----
            if (!IsEmpty(record.AccessionNumber))
                bibInfo.Add_Identifier(record.AccessionNumber, "Accession Number");

            foreach (string former in ClevelandRecord.ParsePythonStringList(record.FormerAccessionNumbers))
                bibInfo.Add_Identifier(former, "Former Accession Number");

            List<string> wikidataUrls = ClevelandRecord.ParseExternalResourceUrls(record.ExternalResources, "wikidata");
            foreach (string wikidataUrl in wikidataUrls)
                bibInfo.Add_Identifier(wikidataUrl, "Wikidata");

            // ----- Location / related URLs -----
            List<string> archiveUrls = ClevelandRecord.ParseExternalResourceUrls(record.ExternalResources, "internet_archive");
            if (archiveUrls.Count > 0)
            {
                bibInfo.Location.Other_URL = archiveUrls[0];
                bibInfo.Location.Other_URL_Display_Label = "Internet Archive";
            }
            else if (!IsEmpty(record.Url))
            {
                bibInfo.Location.Other_URL = record.Url;
                bibInfo.Location.Other_URL_Display_Label = "Cleveland Museum of Art";
            }

            // ----- Rights -----
            string rightsText = !IsEmpty(record.Copyright) ? record.Copyright : record.ShareLicenseStatus;
            if (!IsEmpty(rightsText))
            {
                bibInfo.Add_AccessCondition(new AccessCondition_Info
                {
                    Text = rightsText,
                    Type = "use and reproduction"
                });
            }

            // ----- Notes -----
            if (!IsEmpty(record.Provenance))
                bibInfo.Add_Note(record.Provenance, Note_Type_Enum.Provenance);

            if (!IsEmpty(record.Exhibitions))
                bibInfo.Add_Note(record.Exhibitions, Note_Type_Enum.Exhibitions);

            if (!IsEmpty(record.Citations))
                bibInfo.Add_Note(record.Citations, Note_Type_Enum.CitationReference);

            if (!IsEmpty(record.Creditline))
                bibInfo.Add_Note(record.Creditline, Note_Type_Enum.Acquisition);

            if (!IsEmpty(record.FindSpot))
                bibInfo.Add_Note(record.FindSpot, Note_Type_Enum.Local, "Find Spot");

            if (!IsEmpty(record.Department))
                bibInfo.Add_Note(record.Department, Note_Type_Enum.NONE, "Department");

            if (!IsEmpty(record.Collection))
                bibInfo.Add_Note(record.Collection, Note_Type_Enum.NONE, "Collection");

            // ----- Genre -----
            if (!IsEmpty(record.Type))
                bibInfo.Add_Genre(record.Type);

            // ----- Abstract -----
            string abstractText = !IsEmpty(record.Description) ? record.Description : record.Tombstone;
            if (!IsEmpty(abstractText))
                bibInfo.Add_Abstract(abstractText, "en");

            // ----- VRACore (supplementary - fields MODS has no slot for) -----
            Map_VRACore(item, record);

            // ----- Divisions / file -----
            var result = new ItemBuildResult { Item = item };
            if (!IsEmpty(record.ImageFull))
                Build_Divisions(item, bibId, record.ImageFull, result);

            return result;
        }

        private static void Map_Creators(Bibliographic_Info bibInfo, string creatorsField)
        {
            if (IsEmpty(creatorsField))
                return;

            string[] entries = creatorsField.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            bool first = true;

            foreach (string entry in entries)
            {
                (string name, string role) = ParseCreatorEntry(entry);
                if (IsEmpty(name))
                    continue;

                if (first)
                {
                    bibInfo.Main_Entity_Name.Name_Type = Name_Info_Type_Enum.Personal;
                    bibInfo.Main_Entity_Name.Full_Name = name;
                    if (!IsEmpty(role))
                        bibInfo.Main_Entity_Name.Add_Role(role);
                    first = false;
                }
                else
                {
                    var nameInfo = new Name_Info { Name_Type = Name_Info_Type_Enum.Personal, Full_Name = name };
                    if (!IsEmpty(role))
                        nameInfo.Add_Role(role);
                    bibInfo.Add_Named_Entity(nameInfo);
                }
            }
        }

        /// <summary> Parses one "Name (Nationality, dates), role" creator entry into its name
        /// and role parts. Falls back to treating the whole entry as the name if it doesn't
        /// match that shape. </summary>
        private static (string Name, string Role) ParseCreatorEntry(string entry)
        {
            int openParen = entry.IndexOf('(');
            int closeParen = entry.LastIndexOf(')');

            if (openParen <= 0 || closeParen <= openParen)
                return (entry.Trim(), string.Empty);

            string name = entry.Substring(0, openParen).Trim();
            string role = closeParen < entry.Length - 1
                ? entry.Substring(closeParen + 1).TrimStart(',', ' ').Trim()
                : string.Empty;

            return (name, role);
        }

        private static void Map_VRACore(SobekCM_Item item, ClevelandRecord record)
        {
            var vra = new VRACore_Info();

            if (!IsEmpty(record.Culture))
                vra.Add_Cultural_Context(record.Culture);

            if (!IsEmpty(record.Technique))
                vra.Add_Technique(record.Technique);

            if (!IsEmpty(record.SupportMaterials))
                vra.Add_Material(record.SupportMaterials, "support");

            if (!IsEmpty(record.Measurements))
                vra.Add_Measurement(record.Measurements, string.Empty);

            if (!IsEmpty(record.Inscriptions))
                vra.Add_Inscription(record.Inscriptions);

            if (!IsEmpty(record.StateOfTheWork))
                vra.Add_State_Edition(record.StateOfTheWork);

            if (!IsEmpty(record.EditionOfTheWork))
                vra.Add_State_Edition(record.EditionOfTheWork);

            if (vra.hasData)
                item.Add_Metadata_Module(GlobalVar.VRACORE_METADATA_MODULE_KEY, vra);
        }

        private static void Build_Divisions(SobekCM_Item item, string bibId, string imageFullUrl, ItemBuildResult result)
        {
            var mainDivision = new Division_TreeNode("Main", string.Empty);
            item.Divisions.Physical_Tree.Roots.Add(mainDivision);

            var pageNode = new Page_TreeNode("Page 1");
            mainDivision.Nodes.Add(pageNode);

            string fileName = $"{bibId}_0001.tif";

            // No dimensions are given anywhere in the CSV for image_full - the Builder's own
            // derivative-creation pipeline reads the real width/height when it processes this
            // TIFF regardless, so 0x0 here is just a placeholder, not a data-loss concern.
            var fileInfo = new SobekCM_File_Info(fileName, 0, 0);
            pageNode.Files.Add(fileInfo);

            result.ImageFileName = fileName;
            result.ImageUrl = imageFullUrl;
        }
    }
}
