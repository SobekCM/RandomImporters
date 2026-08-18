using System.Xml.Linq;

namespace RijksmuseumImporter
{
    /// <summary> Fetches a single record from Rijksmuseum's OAI-PMH endpoint via GetRecord </summary>
    public class OaiRecordFetcher
    {
        private const string OaiBaseUrl = "https://data.rijksmuseum.nl/oai";

        private readonly HttpClient _http;

        public OaiRecordFetcher(HttpClient http)
        {
            _http = http;
        }

        public async Task<(RijksmuseumRecord Record, string RawXml)> FetchAsync(string identifierUrl, CancellationToken cancellationToken = default)
        {
            string url = $"{OaiBaseUrl}?verb=GetRecord&identifier={Uri.EscapeDataString(identifierUrl)}&metadataPrefix=oai_dc";
            string rawXml = await _http.GetStringAsync(url, cancellationToken);

            XDocument doc = XDocument.Parse(rawXml);

            XElement? errorElement = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "error");
            if (errorElement != null)
                throw new InvalidOperationException($"OAI-PMH error for '{identifierUrl}': {errorElement.Value}");

            RijksmuseumRecord record = RijksmuseumRecord.Parse(doc);
            return (record, rawXml);
        }
    }
}
