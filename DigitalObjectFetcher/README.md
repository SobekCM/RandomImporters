# DigitalObjectFetcher

A .NET 10 console app that finds BibID/VID pairs on SobekCM-based digital
library sites (given a search URL, or a single BibID) and downloads the
digital resource for each one - METS plus every file the METS references -
into a local folder that mirrors the remote layout.

It has two search backends:

- **UFDC mode** - talks directly to UFDC's (undocumented) JSON search API
  instead of scraping its React front end.
- **Classic mode** - scrapes search-results HTML from a traditional
  server-rendered (WebForms) SobekCM instance.

See [UFDC-API-NOTES.md](UFDC-API-NOTES.md) for everything learned about the
UFDC-specific API surface (endpoints, params, quirks) in case it's useful for
other tools later.

## Requirements

- .NET 10 SDK

## Building

```
dotnet build
```

## Running

```
dotnet run --project src/DigitalObjectFetcher -- <options>
```

(Or `dotnet build` then run `src\DigitalObjectFetcher\bin\Debug\net10.0\DigitalObjectFetcher.exe <options>` directly.)

## Command-line options

| Option | Required | Default | Description |
|---|---|---|---|
| `--search-url <url>` | one of `--search-url` / `--bibid` | - | A SobekCM search-results URL (UFDC React site or classic WebForms site). |
| `--bibid <bibid>` | one of `--search-url` / `--bibid` | - | Skip searching; fetch every VID under this one BibID. **UFDC API only** (`--mode ufdc`, implied automatically). |
| `--output <dir>` | yes | - | Local root folder to write downloaded objects into. Created if it doesn't exist. |
| `--mode auto\|ufdc\|classic` | no | `auto` | `auto` guesses from the search URL's host: `ufdc.ufl.edu` → `ufdc`, anything else → `classic`. |
| `--image-server <url>` | no (ufdc) / yes (classic) | `https://ufdcimages.uflib.ufl.edu/` in ufdc mode | Base URL that METS/image files are pulled from. No safe default exists for classic instances, so it's required there. |
| `--max-items <n>` | no | `0` (unlimited) | Stop after this many items - applies to both `--list-only` and full downloads. |
| `--delay-ms <n>` | no | `300` | Delay between HTTP requests, in milliseconds. Applies to search pagination, `/all_vids_in_bibid` paging, and file downloads. |
| `--expand-bibids` | no | off | UFDC search mode only. For every distinct BibID a search hit belongs to, also pull every *other* VID under that BibID via `/all_vids_in_bibid`, instead of just the one VID the search hit matched. Useful when a search only surfaces (say) the index/cover page of a multi-volume item and you want the whole thing. |
| `--list-only` | no | off | Only print `BibID/VID<TAB>Title` pairs to stdout; don't download METS or files. Good for a dry run / sanity check before committing to a full pull. |
| `--include-tiff` | no | off | Also download `.tif`/`.tiff` files. Off by default - see [Excluded files](#excluded-files) below. |
| `--user-agent <string>` | no | `DigitalObjectFetcher/1.0` | `User-Agent` header sent on every request. |

Run with no arguments (or a bad combination) to print this same table plus
examples to stderr.

## Usage examples

Site-wide UFDC search, download everything found:

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/results?filter=type%3Aaerial%20photography&q=alachua%20aerial" ^
  --output C:\Downloads\ufdc
```

Same, but just look at what would be pulled first (no downloading):

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/results?filter=type%3Aaerial%20photography&q=alachua%20aerial" ^
  --output C:\Downloads\ufdc --list-only
```

Only pull the first 5 hits:

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/results?filter=type%3Aaerial%20photography&q=alachua%20aerial" ^
  --output C:\Downloads\ufdc --max-items 5
```

Search scoped to one collection (path form `/collections/{code}/results`):

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/collections/sanborn/results?q=alachua" ^
  --output C:\Downloads\ufdc
```

Every item in a collection, no search terms at all (`/collections/{code}`,
or `/collections/{code}/results` with no `?q=`):

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/collections/sanborn/results" ^
  --output C:\Downloads\ufdc
```

Every volume/page under one known BibID:

```
dotnet run --project src/DigitalObjectFetcher -- --bibid UF00071726 --output C:\Downloads\ufdc
```

Search hits only return their matched VID by default; add `--expand-bibids`
to also grab every other VID under each matched BibID:

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://ufdc.ufl.edu/results?q=alachua" ^
  --output C:\Downloads\ufdc --expand-bibids
```

Classic (non-UFDC) SobekCM instance - `--image-server` is required since
there's no site-wide default:

```
dotnet run --project src/DigitalObjectFetcher -- ^
  --search-url "https://example-sobekcm-site.edu/l/results?t=alachua" ^
  --image-server "https://example-sobekcm-site.edu/RESOURCES" ^
  --output C:\Downloads\example
```

> The classic-instance scraper hasn't been smoke-tested against a live
> WebForms SobekCM site yet - see [Known limitations](#known-limitations).

## Output layout

For each item, the tool recreates SobekCM's BibID-sharded directory
structure under `--output`, e.g. for `UF00017184/00001`:

```
<output>\UF\00\01\71\84\00001\
    UF00017184_00001.mets.xml
    UF00017184.jp2
    UF00017184.jpg
    UF00017184thm.jpg
```

A `_manifest.csv` is appended to (not overwritten) in `--output` on every
run, one row per item processed: `BibId,Vid,Title,TotalFiles,Downloaded,Skipped,Excluded,Failed,LocalFolder`.

Re-running against the same `--output` is safe and resumable: the METS and
any file that already exists on disk is left alone rather than
re-downloaded (this can't detect a file that changed *remotely*, only that
something with that name already exists locally).

### Excluded files

`.tif`/`.tiff` files are skipped by default. METS routinely references the
TIFF preservation master alongside the JP2/JPG derivatives, but the TIFF is
usually not actually served (404) - pass `--include-tiff` if a given
instance does serve them and you want them anyway. The METS itself is
always saved in full regardless of this setting, so the original file
references aren't lost even if the files aren't pulled.

## Known limitations

- The classic (WebForms) search scraper matches result-page pagination via
  `&page=N` and harvests any `<a href>` matching the `/BibID/VID` URL
  pattern, rather than depending on any particular skin's markup/CSS - but
  it hasn't been run against a real classic instance yet, only reasoned
  about from the SobekCM source. Worth a dry run (`--list-only`) against a
  real site before trusting it.
- UFDC search scoping only covers plain full-site search and single
  collection-scoped search (`/results`, `/collections/{code}/results`).
  Title-scoped, map-scoped, and full-text/OCR (`pagetext`) search variants
  exist in UFDC's API but aren't wired up - see
  [UFDC-API-NOTES.md](UFDC-API-NOTES.md) for what's known about them.
