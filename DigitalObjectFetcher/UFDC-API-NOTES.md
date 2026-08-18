# UFDC API notes

UFDC (`ufdc.ufl.edu`) is a React/Vite single-page app - the server returns an
empty `<div id="root">` for every route, including to bot user agents (no
SSR, no prerendering), so there's nothing to scrape server-side. It talks to
a separate, undocumented JSON API instead, and that's what this tool calls
directly. Everything below was reverse-engineered by downloading UFDC's
compiled JS bundles and reading them (they're minified but not obfuscated -
`grep` for `queryKey`, backtick string literals starting with `/`, and the
axios base-URL constant gets you most of the way).

**None of this is a published/versioned API contract.** UF could rename or
restructure any of it on their next deploy without notice. If a call starts
failing, re-download `ufdc.ufl.edu`'s current bundles and re-grep - see
[Discovery method](#discovery-method) below for the exact trail.

## Base URL

```
https://api.patron.uflib.ufl.edu/
```

Found as a hardcoded constant (`Sl` in the minified entry bundle) that
backs the default `queryFn` for every `react-query` call the app makes:
`axios.get(Sl + queryKey[0], { params: queryKey[1] })`. No API key or auth
header is required for any endpoint below; all are public GET reads. Rate
limiting behavior is unknown - be polite (the tool defaults to a 300ms
delay between requests).

## Endpoints implemented in this tool

### `GET /exactsearch`

The main search endpoint - what the `/results` and `/collections/{code}/results`
pages call.

| Param | Repeatable | Notes |
|---|---|---|
| `default` | no | Free-text query. Maps to the UI's `q` URL param. Omit entirely for a browse-only (no search terms) request. |
| `filter` | yes | Format `field:value`. Field names are mostly the raw facet/index field names, but the UI's own filter URLs use a few different short names that need remapping before sending: `type` → `genre`, `subjects` → `subject_keyword`, `spatial coverage` → `spatial_coverage` (note the literal space before the colon in that one). Everything else (`mediatype`, `creator`, `publisher`, `language`, `country`, `county`, `state`, `city`, `source_institution`, `holding_location`, `target_audience`, etc.) passes through unchanged. |
| `collections` | no | Scopes to one collection/aggregation. Takes the aggregation's **shortname**, not its URL code - see `/collections` below. Not part of the `filter` array; it's its own param. |
| `start` / `size` | no | Pagination. UFDC's own UI uses `size=24` (its page size) and `start=(page-1)*24`. The UI also caps `size` so `start+size` never exceeds 10000 - not confirmed whether the server enforces that itself, just documenting what the client does. |
| `sort` / `order` | no | `sort` takes an internal index field name, not the UI's short code. Known mappings from the UI: `date_a` → `sort=conv_date`; `date_d` → `sort=conv_date&order=desc`; `title` → `sort=item_sort_title`. UI's `relevancy`/default sort sends no `sort` param at all. |

Response:

```jsonc
{
  "query": { /* echoes back the params sent */ },
  "hit_count": 39,
  "filter_buckets": { "mediatype": {...}, "genre": {...}, "collections": {...}, /* facet counts */ },
  "hits": [
    {
      "did": "UF00017184:00001",       // "{bibid}:{vid}"
      "bibid": "UF00017184",
      "vid": "00001",
      "title": "...",
      "mediatype": "Map",
      "aggregationcodes": ["all", "map1", "mapfl", "maps"],
      "mainthumbnail": "UF00017184thm.jpg",
      "mainjpeg": "UF00017184.jpg",
      "pagecount": 1,
      "creator": [...], "publisher": [...], "publication_place": [...],
      "subject_keyword": [...], "source_institution": "...", /* etc. */
    }
  ]
}
```

Implemented in `Search/Ufdc/UfdcApiClient.cs` (`ExactSearchAsync`) and driven
by `Search/Ufdc/UfdcSearchProvider.cs`, which also does the URL parsing,
field/sort remapping, and collection-code-to-shortname resolution.

### `GET /all_vids_in_bibid?bibid={BIBID}&start=&size=`

Returns every VID under one BibID (e.g. every volume/page of a multi-part
item). Response is a **bare JSON array**, not wrapped in an object:

```jsonc
[
  {
    "bibid": "UF00071726", "vid": "00001",
    "title": "Aerial photographs of Alachua County - Flight 1 (1937)",
    "mediatype": "Aerial",
    "Publisher": "U.S. Department of Agriculture",   // note PascalCase here
    "PlaceOfPublication": null,
    "PublicationDate": ["1937"],
    "SourceInstitution": "University of Florida",
    "MainThumbnail": "12001_1937_1_11thm.jpg"
  }
]
```

`bibid`/`vid`/`title`/`mediatype` are lowercase, same as `/exactsearch` hits
(that's all this tool currently maps). The *other* fields on this endpoint
are PascalCase, inconsistent with `/exactsearch`'s lowercase equivalents
(`Publisher` vs `publisher`, `SourceInstitution` vs `source_institution`,
`MainThumbnail` vs `mainthumbnail`) - worth knowing if the DTOs ever get
extended to pull more fields from this endpoint.

Implemented as `UfdcApiClient.AllVidsInBibidAsync`, paginated by
`Search/Ufdc/UfdcBibidExpander.cs`.

### `GET /collections?coll={code}`

Looks up an aggregation/collection by its URL code (lowercased, matching
what the UI does: `code.toLowerCase()`).

```jsonc
{
  "code": "sanborn",
  "name": "Sanborn Fire Insurance Maps of Florida",
  "shortname": "Maps: Sanborn Fire Insurance Maps of Florida",
  "description": "<p>...html...</p>",
  "jpg_logo_url": "https://ufdcimages.uflib.ufl.edu/aggregations-logos/sanborn.jpg",
  "webp_logo_url": "https://ufdcimages.uflib.ufl.edu/aggregations-logos/sanborn.webp",
  "mediatypes": [{ "name": "Map", "current_item_count": 360 }, ...]
}
```

`shortname` (not `code`) is the value `/exactsearch`'s `collections` param
expects - the two are usually unrelated-looking strings.

An unknown code doesn't 404; it returns **200 OK** with a body that has
neither `shortname` nor `code`:

```json
{"message":"No data found for this aggregation code.","aggregation_code":"this-code-does-not-exist"}
```

`UfdcApiClient.GetAggregationShortNameAsync` relies on this: it deserializes
to `null` `ShortName` in that case, and `UfdcSearchProvider` turns that into
a clear "Unknown UFDC collection code" error rather than silently searching
site-wide.

## Endpoints seen but not implemented

Found in the same bundles, not wired up in this tool - listed here so
they're easy to pick up later instead of re-discovering them:

- **`/pagetext`** - full-text/OCR search *within* item page transcriptions,
  as opposed to bibliographic metadata search. Selected by `/exactsearch`'s
  sibling logic whenever the UI's `searchType` is `pagetext`. Params appear
  to include `bibid`, and either `phrase` (multi-word) or `term`
  (single-word), based on: text containing whitespace goes to `phrase`,
  otherwise `term`.
- **`/mapsearch`** - geographic search. Params inferred from the UI's map
  search state: `mapsearchtype` (`box` or a radius mode), plus either
  `maxlat`/`maxlng`/`minlat`/`minlng` (box) or `pointlat`/`pointlng`/`maxdist`
  (radius, e.g. `"10km"`), optionally combined with `aggregationcodes`.

Neither of these has been tried against the live API - treat the param
names above as a starting point, not a confirmed contract.

## Image server / METS URL convention

```
https://ufdcimages.uflib.ufl.edu/{sharded BibID path}/{VID}/{BibID}_{VID}.mets.xml
```

e.g. `UF00017184` / `00001` →
`https://ufdcimages.uflib.ufl.edu/UF/00/01/71/84/00001/UF00017184_00001.mets.xml`

**Sharding algorithm** (`Download/ImageServerPathResolver.cs`): take the
first 2 characters of the BibID as the top-level folder, then split the
remaining characters into 2-character chunks, each its own nested folder.
Reverse-engineered from the thumbnail-URL builder in UFDC's "results" JS
chunk, and confirmed byte-for-byte against a real METS URL.

Every other file in an item's folder (`.jp2`, `.jpg`, `thm.jpg`, `.txt`,
`.pdf`, etc.) is named however that item's METS says it's named - the tool
never guesses filenames, it only follows `mets:FLocat/@xlink:href` values
out of the downloaded METS (`Download/MetsFileReferenceParser.cs`).

`.tif`/`.tiff` originals are commonly referenced in METS but not actually
served (404) - see the README's "Excluded files" section.

## Discovery method

For anyone needing to re-derive or extend this later:

1. `curl` the search page directly (`ufdc.ufl.edu/results?...`) - confirms
   it's an empty Vite/React shell (`<div id="root"></div>`), even with a
   Googlebot user agent, so there's no server-rendered HTML to scrape.
2. Download the JS bundles referenced by that page's `<script>`/
   `modulepreload` tags, plus whatever chunk files *those* reference (Vite
   emits content-hashed filenames like `SearchResults-BIRbk7Bp.js`).
3. Find the axios base URL: search the main entry bundle for a short
   backtick-quoted `https://` string assigned to a single-letter variable
   right next to a `react-query` `QueryClient` construction - that's the
   `Sl = \`https://api.patron.uflib.ufl.edu\`` pattern.
4. Find the default `queryFn` in that same bundle - it's the thing that
   turns every `useQuery({queryKey: [path, params]})` call in the app into
   an actual `axios.get(baseUrl + path, {params})`.
5. Grep every downloaded chunk for `queryKey` to find each feature's actual
   API path (e.g. `useBibidVids-*.js` → `/all_vids_in_bibid`,
   `SearchResults-*.js` → `/exactsearch`/`/pagetext`/`/mapsearch`,
   `aggregation-context-*.js` → `/collections`).
6. Cross-check by calling the guessed endpoint with `curl` directly against
   `api.patron.uflib.ufl.edu` and comparing the response shape to what the
   component that consumes it expects.
