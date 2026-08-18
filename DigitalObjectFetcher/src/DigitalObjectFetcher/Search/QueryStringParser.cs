namespace DigitalObjectFetcher.Search;

/// <summary>
/// Minimal query-string parser that preserves repeated keys (e.g. multiple
/// "filter=" params), which .NET's built-in helpers don't expose without
/// pulling in an ASP.NET Core dependency.
/// </summary>
internal static class QueryStringParser
{
    public static ILookup<string, string> Parse(string query)
    {
        if (string.IsNullOrEmpty(query))
            return Array.Empty<(string, string)>().ToLookup(p => p.Item1, p => p.Item2);

        var trimmed = query.TrimStart('?');
        if (trimmed.Length == 0)
            return Array.Empty<(string, string)>().ToLookup(p => p.Item1, p => p.Item2);

        var pairs = trimmed
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(Decode);

        return pairs.ToLookup(p => p.Key, p => p.Value);
    }

    private static (string Key, string Value) Decode(string rawPair)
    {
        var idx = rawPair.IndexOf('=');
        var rawKey = idx >= 0 ? rawPair[..idx] : rawPair;
        var rawValue = idx >= 0 ? rawPair[(idx + 1)..] : string.Empty;
        return (Uri.UnescapeDataString(rawKey.Replace('+', ' ')), Uri.UnescapeDataString(rawValue.Replace('+', ' ')));
    }
}
