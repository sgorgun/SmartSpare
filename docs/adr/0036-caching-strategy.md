# ADR 0036: Caching strategy

- Status: Accepted (product owner, 11 December 2026: "in memory in production, Redis only locally"; expert review of the
  Backend criterion, rubric maximum "Caching")
- Date: 2026-12-11
- Relates to: [DATABASE_DESIGN 1.2](../database/DATABASE_DESIGN.md#12-why-one-dbms-and-not-postgresql--clickhouseredismongodb)
  (stock is never cached, NFR03), [ADR 0009](0009-azure-hosting-and-delivery.md) (hosting and cost, NFR07),
  [ADR 0026](0026-employee-derived-authorization.md) decision 4 (a rights change reaches a session within 30 seconds),
  [ADR 0029](0029-warehouse-copies-and-fleet-hub-references.md) (event-fed copies), issue #58

## Context

SmartSpare had no application cache. DATABASE_DESIGN 1.2 rejected Redis **for stock look-ups**: stale stock is the exact
failure the system must prevent (NFR03), and indexed primary-key reads already meet NFR01. That stays true. Other reads are
repeated often and change rarely: the autocomplete lookups of the catalogues (every form with a hub, brand, supplier or
reason field), the seeded reference lists, the KPI dashboard (a function over several marts), and the series choices of a
trained model version (a join over thousands of backtest rows). The expert review of the Backend criterion (9/10) named
caching as the missing maximum item.

Production runs every service at **at most one replica** (B1ms's 35 connections; `infra/modules/apps.bicep`), scaling to
zero; only the gateway scales to three. The single host (development, tests) runs every module in one process.

## Decision

1. **.NET HybridCache in every host** (`SmartSpare.Infrastructure.Caching`, registered once by `AddModules`): an in-memory L1
   always; **Redis as L2 only when `ConnectionStrings:redis` is configured**. The AppHost adds a Redis container in both
   local topologies, so local development runs with L2. **Production runs L1 only** (owner's decision): with one replica per
   service, an L2 would add cost and a network hop and would serve nobody else.
2. **One wrapper, `ReadCache`**, names every entry's cache (a low-cardinality metric label), key, expiration and tags, and
   counts hits and misses (`smartspare.cache.requests`) and tag removals (`smartspare.cache.invalidations`) on the meter
   `SmartSpare.Caching`, exported through OpenTelemetry to Grafana ("Read cache" row of the SmartSpare overview dashboard).
   HybridCache's stampede protection makes concurrent misses of one key load once.
3. **What is cached, and how it is kept fresh:**

   | Read | Cache key | Expiration | Invalidation | Staleness after a write |
   |---|---|---|---|---|
   | Catalogue lookups (`GET …/{catalogue}/lookup`: hubs, brands, manufacturers, suppliers, customers, reasons, …) | catalogue, masked or not (the caller's personal-data permission), limit, search text | 2 min | the catalogue's tag is removed by every create, update, archive, restore and applied CSV import through the master-data mechanism, in the owning service | none through the API; at most 2 min for a write outside the mechanism (a SQL function, the demo refresh in another process) |
   | Reference data (`units-of-measure`, `part-categories`, `machine-types`, `operating-conditions`) | the list | 1 h | none needed: no API writes `ref.*`; a migration deploys a new revision with an empty L1 | none in practice |
   | KPI figures (`GET /api/v1/reporting/kpis`) | one entry: the rows of `mart.kpi_dashboard()` with `mart.holds_demo_data()` | 30 s | none possible: the figures come from other modules' data and Reporting receives no event for them, so the short expiration is the invalidation. The verdicts and the dashboard's time are computed on every request | at most 30 s |
   | Model series choices (`GET /api/v1/forecasting/models/{id}/series`) | model version, search, size | 10 min | a trained version's backtest is immutable; the hub codes and part numbers come from event-fed copies, and the consumers of `PartCatalogChanged` and `WarehouseCatalogChanged` remove the tag (**invalidation through the integration events**) | none for copy changes; at most 10 min after a demo refresh restarts the model ids |
   | Role → permissions map of a BFF host (since stage 7, `RolePermissionCache`) | one map per host | the session check interval, 30 s | none: the expiration is ADR 0026's window for a rights change | at most 30 s, by design |

   A cache hit of the KPI figures skips the database's own permission check (SS301); the endpoint's policy
   (`Reporting.Kpi.View`) still runs on every request, and the figures are the same for every holder, since reads are never
   scoped.
4. **Never cached:** stock balances, reservations, transfers, orders, recommendations and anything a command decides on;
   permission checks themselves; anything personal beyond what the caller may see (a masked lookup is a separate entry).
5. **HTTP revalidation.** Every record read that carries an `ETag` (the catalogues' and the organisation's records, whose
   version is `xmin`) also says `Cache-Control: private, no-cache` and answers a GET whose `If-None-Match` names the current
   version with **304 Not Modified** and no body (`ConditionalGet`). The browser keeps the copy and revalidates on every use,
   so a 304 can never hide a change. The Blazor static assets are served by `MapStaticAssets`: fingerprinted files with
   `Cache-Control: max-age=31536000, immutable` and Brotli or gzip, the others with `no-cache` and an ETag (checked on
   production, 11 December 2026).

## Turning on L2 in production

A configuration change, no code: set `ConnectionStrings__redis` on the apps (a Key Vault secret reference, as the broker's
URL). Two ways, with their cost against the ADR 0009 estimate of about EUR 22–23 a month and NFR07's ceiling of EUR 35
(list prices, North Europe, to be confirmed in the pricing calculator before any change):

- **Azure Cache for Redis, Basic C0** (250 MB, no SLA): about EUR 15 a month, which takes the estimate to about EUR 37,
  **over NFR07**. Managed, TLS, Entra authentication.
- **A Redis container in the Container Apps environment** (one replica, 0.25 vCPU, 0.5 GiB, internal ingress): it cannot
  scale to zero without losing its data, so it runs all month; roughly EUR 5–10 a month beyond the free grant, unmanaged and
  without persistence.

Either is worth it only when a service runs more than one replica. Even then a tag removed on one replica reaches only the
reads that go to L2: another replica's L1 copy lives until its local expiration, because HybridCache has no backplane
(`ReadCacheRedisTests`). With several replicas the local expiration of an entry would have to be its staleness bound.
Until then L1 alone gives every hit L2 would, without the hop.

## Consequences

- Hot reads skip the database. Measured through the whole single host on the demo data (`CacheLatencyMeasurementTests`,
  CI run 48689310663, 15 misses and 15 hits each, counted by the cache's own meter), median miss → hit: KPI dashboard
  26.1 → 0.9 ms (−97 %), warehouse lookup 1.5 → 0.7 ms, brand lookup 1.6 → 0.6 ms, units of measure 1.3 → 0.6 ms,
  machine types 1.4 → 0.6 ms. In production each avoided query is also a network round trip to the database server.
- Two traps found while measuring: HybridCache may run the factory without the caller's `ExecutionContext` (`ReadCache`
  restores it, or the KPI read loses the user), and it takes its clock from DI, so under a frozen test clock an entry
  created after a removal never hits (the measurement runs on the system clock).
- Tests: `ReadCacheTests` (hit, miss, tag removal, the wildcard tag, expiration, one load for concurrent misses, L2 only
  with a connection string), `ConditionalGetTests`, `ReadCacheApiTests` (a create, update and archive show in the cached
  lookup at once; 304 for the current version, 200 after a change), `ReadCacheRedisTests` (a second host reads the first
  host's entry from Redis; after a tag removal L2 serves the reloaded value to a host without an L1 copy, while another
  host's L1 copy lives until its local expiration).
- A new cached read must name its invalidation or its bound in the table above, and never cache what a command decides on.
- The documentation for API clients: [docs/api/concepts/caching.md](../api/concepts/caching.md).
