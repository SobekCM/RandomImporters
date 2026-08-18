namespace DigitalObjectFetcher.Options;

public sealed class FetchOptions
{
    public Uri? SearchUrl { get; private set; }
    public string? BibId { get; private set; }
    public string OutputRoot { get; private set; } = string.Empty;
    public FetchMode Mode { get; private set; } = FetchMode.Auto;
    public Uri? ImageServer { get; private set; }
    public int MaxItems { get; private set; }
    public int DelayMs { get; private set; } = 300;
    public bool ExpandBibids { get; private set; }
    public bool ListOnly { get; private set; }
    public bool IncludeTiff { get; private set; }
    public string UserAgent { get; private set; } = "DigitalObjectFetcher/1.0";

    private static readonly Uri DefaultUfdcImageServer = new("https://ufdcimages.uflib.ufl.edu/");

    public static FetchOptions Parse(string[] args)
    {
        var options = new FetchOptions();

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--search-url":
                    options.SearchUrl = new Uri(RequireValue(args, ref i, "--search-url"));
                    break;
                case "--bibid":
                    options.BibId = RequireValue(args, ref i, "--bibid");
                    break;
                case "--output":
                    options.OutputRoot = RequireValue(args, ref i, "--output");
                    break;
                case "--mode":
                    options.Mode = ParseMode(RequireValue(args, ref i, "--mode"));
                    break;
                case "--image-server":
                    options.ImageServer = new Uri(RequireValue(args, ref i, "--image-server"));
                    break;
                case "--max-items":
                    options.MaxItems = int.Parse(RequireValue(args, ref i, "--max-items"));
                    break;
                case "--delay-ms":
                    options.DelayMs = int.Parse(RequireValue(args, ref i, "--delay-ms"));
                    break;
                case "--expand-bibids":
                    options.ExpandBibids = true;
                    break;
                case "--list-only":
                    options.ListOnly = true;
                    break;
                case "--include-tiff":
                    options.IncludeTiff = true;
                    break;
                case "--user-agent":
                    options.UserAgent = RequireValue(args, ref i, "--user-agent");
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }
        }

        if (options.SearchUrl is null && options.BibId is null)
            throw new ArgumentException("Either --search-url or --bibid is required.");

        if (options.SearchUrl is not null && options.BibId is not null)
            throw new ArgumentException("--search-url and --bibid are mutually exclusive.");

        if (string.IsNullOrWhiteSpace(options.OutputRoot))
            throw new ArgumentException("--output is required.");

        if (options.BibId is not null && options.Mode == FetchMode.Classic)
            throw new ArgumentException("--bibid mode is only supported against the UFDC API (--mode ufdc), not classic instances.");

        var resolvedMode = options.Mode == FetchMode.Auto
            ? InferMode(options.SearchUrl)
            : options.Mode;

        if (options.BibId is not null)
            resolvedMode = FetchMode.Ufdc;

        options.Mode = resolvedMode;

        options.ImageServer ??= resolvedMode == FetchMode.Ufdc
            ? DefaultUfdcImageServer
            : throw new ArgumentException("--image-server is required in classic mode (no site-wide default is known).");

        return options;
    }

    private static FetchMode InferMode(Uri? searchUrl)
    {
        if (searchUrl is not null && searchUrl.Host.Contains("ufdc.ufl.edu", StringComparison.OrdinalIgnoreCase))
            return FetchMode.Ufdc;

        return FetchMode.Classic;
    }

    private static FetchMode ParseMode(string value) => value.ToLowerInvariant() switch
    {
        "auto" => FetchMode.Auto,
        "ufdc" => FetchMode.Ufdc,
        "classic" => FetchMode.Classic,
        _ => throw new ArgumentException($"Unknown --mode value: {value}")
    };

    private static string RequireValue(string[] args, ref int i, string flag)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{flag} requires a value.");
        return args[++i];
    }

    public const string Usage = """
        DigitalObjectFetcher - pull BibID/VID pairs and digital resource files from SobekCM instances.

        Usage:
          --search-url <url>     A SobekCM search-results URL (UFDC React or classic WebForms).
          --bibid <bibid>        Instead of searching, fetch every VID under one BibID (UFDC API only).
          --output <dir>         Local root folder to write downloaded objects into. (required)
          --mode auto|ufdc|classic   Default: auto (guessed from the search URL's host).
          --image-server <url>   Base URL to pull METS/files from. Default for ufdc mode:
                                  https://ufdcimages.uflib.ufl.edu/. Required for classic mode.
          --max-items <n>        Stop after this many items (0 = unlimited). Default: 0.
          --delay-ms <n>         Delay between requests, in milliseconds. Default: 300.
          --expand-bibids        (ufdc search mode) For each BibID a search hit matches, also pull
                                  every other VID under it via /all_vids_in_bibid, not just the hit VID.
          --list-only            Only print BibID/VID pairs; skip downloading METS/files.
          --include-tiff         Also download .tif/.tiff files (excluded by default - they're
                                  routinely dark/not publicly served, and JP2 derivatives cover
                                  the same resolution for practical purposes).
          --user-agent <string>  User-Agent header sent on requests.

        Examples:
          --search-url "https://ufdc.ufl.edu/results?filter=type%3Aaerial%20photography&q=alachua%20aerial" --output C:\Downloads\ufdc
          --bibid UF00071726 --output C:\Downloads\ufdc
        """;
}
