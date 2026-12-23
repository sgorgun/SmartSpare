# Rate limits

Which requests SmartSpare limits, how and where, and what a client sees when it hits a limit. Written from the code; the
evidence for each row is the file named in it.

**In short:** there is **no API-wide limit**. Six named policies protect the expensive or abusable endpoints: sign-in,
the file imports, "try a series", the documentation and the gateway's warm-up. Every other endpoint has no rate limit; it
is protected by authentication, permissions and the platform's scaling instead.

## The policies

All are fixed windows without a queue: a request over the limit is refused at once, and the window starts again after it
ends.

| Policy (code) | Endpoints | Limit | Counted per | Where it runs |
|---|---|---|---|---|
| `login` ([`BffDefaults`](../../../src/BuildingBlocks/SmartSpare.Bff/BffDefaults.cs)) | `POST /bff/login` | 10 a minute (configurable: `Bff:LoginRateLimit:PermitLimit`, `Bff:LoginRateLimit:Window`) | client IP | gateway, local `SmartSpare.Host` |
| `inventory-import` ([`Imports.cs`](../../../src/Modules/Inventory/SmartSpare.Modules.Inventory/Features/Imports/Imports.cs)) | `POST /api/v1/inventory/imports` | 5 a minute | user (see below) | Inventory service, local `SmartSpare.Host` |
| `catalog-csv-import` ([`CatalogCsvEndpoints.cs`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/MasterData/CatalogCsvEndpoints.cs)) | every catalogue CSV import, `POST .../csv?dryRun=`: Fleet customers, machine models, machines, service works; Inventory adjustment reasons, brands, manufacturers, warehouses, warehouse routes, part analogues; Procurement suppliers, supplier parts, supplier prices | 5 a minute, shared by all of them | user (see below) | local `SmartSpare.Host`, the Fleet, Inventory and Procurement services |
| `forecasting-try` ([`TrySeries.cs`](../../../src/Modules/Forecasting/SmartSpare.Modules.Forecasting/Features/Predictions/TrySeries.cs)) | `POST /api/v1/forecasting/predictions` | 10 a minute | user (see below) | Forecasting service, local `SmartSpare.Host` |
| `api-docs` ([`ApiDocumentation.cs`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ApiDocumentation.cs)) | `GET /openapi/{document}.json`, `GET /scalar` | 60 a minute, answers cached for 10 minutes | client IP | gateway, local `SmartSpare.Host` |
| `warmup` ([`GatewayHosting.cs`](../../../src/Bootstrapper/SmartSpare.Gateway/GatewayHosting.cs)) | `GET /warmup` (operational, not in the documents) | 2 a minute | one counter for everyone | gateway |

**No limit:** every other `/api/v1` operation, `POST /bff/logout`, `GET /bff/me`, `GET /bff/version` and
`GET /bff/antiforgery`. The gateway's proxy routes to the services carry no policy of their own.

**"Per user"** means the user id (`sub` claim), or the client IP when no user is known yet. The limiter runs after
authentication in every host, so these policies count per user everywhere (#567); a request without a session
is refused with 401 before it is counted.

## What a client sees

A refused request answers **429** with a ProblemDetails body ([errors](errors.md)); a recorded one is under
`POST /bff/login` in the [session examples](../examples/bff.md).

- The `code` is `SS-AUTH-005` for every policy, not only sign-in.
- **`Retry-After`** (seconds until the window ends) comes with every 429, from the gateway, the local `SmartSpare.Host` and the
  services alike (#567; `RateLimitPartitionTests`, `ServiceStartTests`).

**What to do:** wait for `Retry-After` seconds, then repeat the request once. Do not retry in a loop. A refused import was not processed, so sending the same file again is safe; an
import that was processed and is sent again is refused as a duplicate (409 `Inventory.ImportDuplicate`, see
[idempotency](idempotency.md)).

## Related protections that are not rate limits

- **Account lockout:** five failed sign-ins lock the account for 15 minutes. A locked account answers the same 400
  `SS-AUTH-001` as any failed sign-in, so the answer does not reveal that the account exists.
- **Body size:** "try a series" accepts at most 64 KB (413). The CSV imports refuse files above their size limit with a
  400 (`MasterData.CsvTooLarge`, `Inventory.ImportTooLarge`).
- **Bounded lists:** every list has a maximum page size or `take` ([pagination](pagination.md)).

## Known limitations

- No API-wide limit per user or per IP. An authenticated client can call the other endpoints as often as the platform
  scales. Each request still needs a permission, and the services scale out and back to zero (ADR 0009). Adding one is a
  behaviour change for after the review window.
