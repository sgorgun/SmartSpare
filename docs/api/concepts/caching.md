# Caching and freshness

What SmartSpare caches, which HTTP caching headers a client sees, and how stale an answer can be. The decision is
[ADR 0036](../../adr/0036-caching-strategy.md); the evidence for each row is the file named in it.

**In short:** a write is visible in the next read through the API. A few hot reads are served from a server-side cache
that the owning service clears on every write; three of them have a short, stated bound instead. Records that carry an
`ETag` can be revalidated with `If-None-Match` and answer `304 Not Modified`. Stock, reservations, orders and
recommendations are **never** cached.

## HTTP caching headers

| Response | Headers | What a client does |
|---|---|---|
| A record read with a version: `GET /api/v1/{module}/{catalogue}/{id}` of every catalogue, `GET /api/v1/identity/positions/{id}`, `/employees/{id}`, `/roles/{id}` ([`ConditionalGet`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ConditionalGet.cs)) | `ETag: "8841"` (the record's version), `Cache-Control: private, no-cache` | Keep the body with its ETag. On the next read send `If-None-Match: "8841"`: **304 Not Modified** with no body while the record is unchanged, otherwise 200 with the new body and ETag. A browser does this by itself. The same ETag goes into `If-Match` on a write ([idempotency](idempotency.md)). |
| Every other API response | none | Not cacheable by a client or a proxy; read again when you need the current state. |
| The web client's fingerprinted static files (`/_framework/*.{hash}.*`, `css/app.{hash}.css`, `_content/…{hash}…`) | `Cache-Control: max-age=31536000, immutable`, `Content-Encoding: br` or `gzip` | Cached for a year; a new deployment changes the file names. |
| Other static files (`blazor.web.js` without a hash, the page itself) | `Cache-Control: no-cache`, `ETag` | Revalidated on every load (304 when unchanged). |
| `GET /openapi/{document}.json`, `/scalar` | server-side output cache of 10 minutes ([rate limits](rate-limits.md)) | A document changes only with a deployment. |

`304` is not listed per operation in the OpenAPI documents: it applies to every response with an `ETag`, as above.

## Server-side cache and staleness

Every service keeps an in-memory cache (HybridCache; Redis as a second level only in local development). Production runs
each service at one replica, so when the owner of the data clears a cache, no copy elsewhere is left behind.

| Read | Fresh after a write through the API? | Worst staleness otherwise |
|---|---|---|
| Catalogue lookups `GET /api/v1/{module}/{catalogue}/lookup` | **yes**: every create, update, archive, restore and applied CSV import of the catalogue clears its lookups | 2 minutes, for a change made outside the API (a database function, the demo refresh) |
| Reference lists: `GET /api/v1/inventory/units-of-measure`, `/part-categories`, `GET /api/v1/fleet/machine-types`, `/operating-conditions` | not writable through the API | 1 hour; they change only with a migration, which deploys a new revision with an empty cache |
| `GET /api/v1/reporting/kpis` | the figures come from other modules' data, which Reporting gets no event for | **30 seconds**; each card's `asOf` says how current its figure is, and `generatedAt` is the time of the answer |
| `GET /api/v1/forecasting/models/{id}/series` | a model version's results never change; the hub codes and part numbers shown are cleared when Inventory's change events reach Forecasting | 10 minutes after a demo refresh |
| Your permissions (the session) | — | 30 seconds, the documented window for a rights change ([authentication](authentication.md)) |

## What this means for a client

- After your own write, read again: the answer is current (the table's first column).
- Do not build a client-side cache on the lists and the KPI dashboard: they carry no `ETag`. Use `If-None-Match` on
  record reads instead.
- Never assume a cached stock figure: stock is read live on every request, by design (NFR03).
