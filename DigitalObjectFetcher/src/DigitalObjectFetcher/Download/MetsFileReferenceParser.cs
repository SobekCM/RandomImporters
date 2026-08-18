using System.Xml.Linq;

namespace DigitalObjectFetcher.Download;

/// <summary>
/// Pulls the flat list of file names referenced from a METS fileSec
/// (mets:FLocat/@xlink:href). Deliberately does not model structMap,
/// divisions, or bibliographic metadata - this tool only needs to know
/// which files live alongside the item so it can pull them down; the METS
/// itself is saved as-is for anyone who needs the full metadata later.
/// </summary>
public static class MetsFileReferenceParser
{
    private static readonly XNamespace Mets = "http://www.loc.gov/METS/";
    private static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    public static IReadOnlyList<string> ExtractFileNames(string metsXml)
    {
        var doc = XDocument.Parse(metsXml);
        var fileNames = new List<string>();

        foreach (var flocat in doc.Descendants(Mets + "FLocat"))
        {
            var href = flocat.Attribute(Xlink + "href")?.Value;
            if (string.IsNullOrWhiteSpace(href))
                continue;

            var fileName = href.Contains('/') ? href[(href.LastIndexOf('/') + 1)..] : href;
            fileNames.Add(fileName);
        }

        return fileNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
