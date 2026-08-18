using System.Text.RegularExpressions;
using CsvHelper.Configuration.Attributes;

namespace ClevelandMuseumImporter
{
    /// <summary> One row of Cleveland Museum of Art's Open Access CSV. Most fields are plain
    /// text; a couple (FormerAccessionNumbers, ExternalResources) are Python-repr-style
    /// lists/dicts rather than plain CSV values - confirmed live against the real dataset that
    /// every other field that *looks* list-like (inscriptions, citations, creators, etc.) is
    /// actually plain text when populated, and only shows literal "[]"/"{}" when empty. </summary>
    public class ClevelandRecord
    {
        [Name("id")]
        public string Id { get; set; } = string.Empty;

        [Name("accession_number")]
        public string AccessionNumber { get; set; } = string.Empty;

        [Name("share_license_status")]
        public string ShareLicenseStatus { get; set; } = string.Empty;

        [Name("tombstone")]
        public string Tombstone { get; set; } = string.Empty;

        [Name("title")]
        public string Title { get; set; } = string.Empty;

        [Name("creation_date")]
        public string CreationDate { get; set; } = string.Empty;

        [Name("creators")]
        public string Creators { get; set; } = string.Empty;

        [Name("culture")]
        public string Culture { get; set; } = string.Empty;

        [Name("technique")]
        public string Technique { get; set; } = string.Empty;

        [Name("support_materials")]
        public string SupportMaterials { get; set; } = string.Empty;

        [Name("department")]
        public string Department { get; set; } = string.Empty;

        [Name("collection")]
        public string Collection { get; set; } = string.Empty;

        [Name("type")]
        public string Type { get; set; } = string.Empty;

        [Name("measurements")]
        public string Measurements { get; set; } = string.Empty;

        [Name("state_of_the_work")]
        public string StateOfTheWork { get; set; } = string.Empty;

        [Name("edition_of_the_work")]
        public string EditionOfTheWork { get; set; } = string.Empty;

        [Name("copyright")]
        public string Copyright { get; set; } = string.Empty;

        [Name("inscriptions")]
        public string Inscriptions { get; set; } = string.Empty;

        [Name("exhibitions")]
        public string Exhibitions { get; set; } = string.Empty;

        [Name("provenance")]
        public string Provenance { get; set; } = string.Empty;

        [Name("find_spot")]
        public string FindSpot { get; set; } = string.Empty;

        [Name("former_accession_numbers")]
        public string FormerAccessionNumbers { get; set; } = string.Empty;

        [Name("description")]
        public string Description { get; set; } = string.Empty;

        [Name("external_resources")]
        public string ExternalResources { get; set; } = string.Empty;

        [Name("citations")]
        public string Citations { get; set; } = string.Empty;

        [Name("url")]
        public string Url { get; set; } = string.Empty;

        [Name("creditline")]
        public string Creditline { get; set; } = string.Empty;

        [Name("image_full")]
        public string ImageFull { get; set; } = string.Empty;

        private static readonly Regex QuotedStringRegex = new(@"'((?:[^'\\]|\\.)*)'", RegexOptions.Compiled);

        /// <summary> Parses a Python-repr-style list of strings, e.g. "['197.14', '197.15']",
        /// into its individual values. Returns an empty list for "[]" or blank input. </summary>
        public static List<string> ParsePythonStringList(string? raw)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw) || raw.Trim() == "[]")
                return result;

            foreach (Match match in QuotedStringRegex.Matches(raw))
            {
                string value = match.Groups[1].Value.Trim();
                if (value.Length > 0)
                    result.Add(value);
            }

            return result;
        }

        /// <summary> Parses the Python-repr-style dict Cleveland uses for external_resources, e.g.
        /// "{'wikidata': ['url1'], 'internet_archive': ['url2']}", pulling out the URL list for
        /// one specific key. Returns an empty list for "{}", blank input, or a missing key. </summary>
        public static List<string> ParseExternalResourceUrls(string? raw, string key)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw) || raw.Trim() == "{}")
                return result;

            // Find "'key': [ ... ]" and only search for quoted strings within that bracketed span
            Match keySection = Regex.Match(raw, "'" + Regex.Escape(key) + @"'\s*:\s*\[([^\]]*)\]");
            if (!keySection.Success)
                return result;

            foreach (Match match in QuotedStringRegex.Matches(keySection.Groups[1].Value))
            {
                string value = match.Groups[1].Value.Trim();
                if (value.Length > 0)
                    result.Add(value);
            }

            return result;
        }
    }
}
