namespace DigitalObjectFetcher.Download;

/// <summary>
/// Reproduces SobekCM's BibID-sharded directory layout, e.g.
/// "UF00017184" -&gt; "UF/00/01/71/84". Reverse-engineered from the thumbnail
/// URL builder in UFDC's compiled "results" chunk, and verified against the
/// user-supplied example METS URL
/// (https://ufdcimages.uflib.ufl.edu/UF/00/01/71/84/00001/UF00017184_00001.mets.xml).
/// </summary>
public static class ImageServerPathResolver
{
    public static string GetBibIdPath(string bibId)
    {
        if (string.IsNullOrWhiteSpace(bibId) || bibId.Length < 4)
            throw new ArgumentException($"BibID '{bibId}' is too short to shard.", nameof(bibId));

        var prefix = bibId[..2];
        var rest = bibId[2..];

        var segments = new List<string> { prefix };
        for (var i = 0; i < rest.Length; i += 2)
            segments.Add(rest.Substring(i, Math.Min(2, rest.Length - i)));

        return string.Join('/', segments);
    }

    public static Uri GetItemFolderUrl(Uri imageServerBaseUrl, string bibId, string vid)
    {
        var path = GetBibIdPath(bibId);
        return new Uri(imageServerBaseUrl, $"{path}/{vid}/");
    }

    public static Uri GetMetsUrl(Uri imageServerBaseUrl, string bibId, string vid)
    {
        var folderUrl = GetItemFolderUrl(imageServerBaseUrl, bibId, vid);
        return new Uri(folderUrl, $"{bibId}_{vid}.mets.xml");
    }
}
