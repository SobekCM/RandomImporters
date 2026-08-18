namespace DigitalObjectFetcher.Options;

public enum FetchMode
{
    /// <summary>Guess from the search URL's host: ufdc.ufl.edu -&gt; Ufdc, everything else -&gt; Classic.</summary>
    Auto,

    /// <summary>Query UFDC's React-app JSON API (api.patron.uflib.ufl.edu) directly.</summary>
    Ufdc,

    /// <summary>Scrape server-rendered search-results HTML from a classic WebForms SobekCM instance.</summary>
    Classic
}
