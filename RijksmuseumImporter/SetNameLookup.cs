using System.Xml.Linq;

namespace RijksmuseumImporter
{
    /// <summary> setSpec -> setName lookup, fetched once via OAI-PMH ListSets (194 sets as of
    /// this writing, returned in a single page - no resumptionToken to follow). Used to turn a
    /// record's own set memberships (reported in its GetRecord header) into subject terms. </summary>
    public static class SetNameLookup
    {
        private const string OaiBaseUrl = "https://data.rijksmuseum.nl/oai";

        public static async Task<Dictionary<string, string>> FetchAsync(HttpClient http, CancellationToken cancellationToken = default)
        {
            string rawXml = await http.GetStringAsync($"{OaiBaseUrl}?verb=ListSets", cancellationToken);
            XDocument doc = XDocument.Parse(rawXml);

            var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (XElement setElement in doc.Descendants().Where(e => e.Name.LocalName == "set"))
            {
                string? setSpec = setElement.Elements().FirstOrDefault(e => e.Name.LocalName == "setSpec")?.Value;
                string? setName = setElement.Elements().FirstOrDefault(e => e.Name.LocalName == "setName")?.Value;

                if (!string.IsNullOrWhiteSpace(setSpec) && !string.IsNullOrWhiteSpace(setName))
                    lookup[setSpec] = DutchName(setName);
            }

            return lookup;
        }

        /// <summary> Since late 2026 many set names are bilingual, "paintings / schilderijen".
        /// Keeps the Dutch half, which is what the names were before, so the subjects match
        /// those of the items imported earlier. </summary>
        private static string DutchName(string setName)
        {
            int separator = setName.IndexOf(" / ", StringComparison.Ordinal);
            return separator < 0 ? setName.Trim() : setName[(separator + 3)..].Trim();
        }
    }
}
