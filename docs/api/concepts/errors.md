# Errors

Every error SmartSpare answers, what it means and what a client should do. Written from the code: the codes are defined
in [`ProblemCodes`](../../../src/Web/SmartSpare.ApiContracts/ProblemCodes.cs), the modules' error classes and
[`DatabaseErrorMapper`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Persistence/DatabaseErrorMapper.cs); each
[reference page](../README.md#reference-pages) lists them per operation, and the [examples](../examples/README.md) show
recorded ones.

## The body: ProblemDetails

Every error is an RFC 9457 ProblemDetails body (`application/problem+json`):

| Member | Always | Meaning |
|---|---|---|
| `type` | yes | A link to the HTTP status's definition |
| `title` | yes | The kind of error, for example "Conflict" |
| `status` | yes | The HTTP status, repeated |
| `detail` | for business errors | What went wrong, in plain language, written for the user; show it as it is |
| `code` | on every error the API decides; the exceptions are [below](#errors-that-are-not-problemdetails-with-a-code) | The stable code: what a client branches on |
| `traceId` | yes | The W3C trace id of the request, shown to users as "Reference"; support finds the request by it ([TRACING.md](../../operations/TRACING.md)) |
| `errors` | validation only | Field name → messages, for a 400 with the code `Validation` |
| `reasons` | `SS501` only | Why a record cannot be archived (stock per hub, open orders, ...) |

**Branch on `code`, never on `title` or `detail`.** Titles and details are for people and may be reworded.

## Status codes

| Status | When | Code family |
|---|---|---|
| 200, 201, 202, 204 | Success. 201 creates carry `Location`; 202 is the accepted forecast run ([asynchronous operations](asynchronous-operations.md)) | — |
| 400 | The request is malformed or invalid: validation, a missing `If-Match`, a missing antiforgery token, a failed sign-in | `Validation`, `*.VersionRequired`, `SS-AUTH-001`, `SS-AUTH-002`, other `<Module>.<Error>` |
| 401 | No valid session | `SS-AUTH-003` |
| 403 | Signed in, but not allowed: permission, brand scope, hub scope, the four-eyes rule, personal data | `SS-AUTH-004`, `SS301`, `SS302`, `<Module>.OutOfBrandScope`, `Catalog.PersonalDataRequired` |
| 404 | The record does not exist (or the path does not) | `<Module>.<Thing>NotFound`, `Catalog.NotFound` |
| 409 | The current state does not allow it: a status transition, a stale version, a duplicate | `SS200`, `SS201`, `SS300`, `SS501`, `Database.ConcurrencyConflict`, `Database.UniqueViolation`, `*.CodeTaken`, ... |
| 413 | The body is too large ("try a series") | — |
| 422 | Well-formed, but a business rule refuses it | `SS100`–`SS104`, `SS400`–`SS403`, `SS500`, `SS502`, `SS504`, `<Module>.<Error>` |
| 429 | A rate limit ([rate limits](rate-limits.md)) | `SS-AUTH-005` |
| 500 | An unexpected failure (a bug); no code, the body has the `traceId` | — |
| 503 | The gateway could not reach Identity to check a sign-in or a session | `SS-SYS-001` |

The mapping from an expected error to its status is fixed in
[`ResultHttpExtensions`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ResultHttpExtensions.cs): validation
400, not found 404, conflict 409, forbidden 403, business rule 422. Expected errors are returned, never thrown; an
exception is always a 500.

## Session and platform codes

| Code | Status | Meaning | What to do |
|---|---|---|---|
| `SS-AUTH-001` | 400 | Sign-in failed. The same for every cause: wrong password, unknown, deactivated, anonymised or locked account | Check the credentials; after five failures the account is locked for 15 minutes |
| `SS-AUTH-002` | 400 | The antiforgery token is missing or invalid on a POST, PUT, PATCH or DELETE | Fetch a new token (`GET /bff/antiforgery`) and repeat |
| `SS-AUTH-003` | 401 | No valid session: not signed in, expired, signed out, or ended by an account change | Sign in again |
| `SS-AUTH-004` | 403 | The session lacks the endpoint's permission | Do not retry; the user needs the permission ([authentication](authentication.md)) |
| `SS-AUTH-005` | 429 | A rate limit refused the request (any policy, not only sign-in) | Wait for `Retry-After` seconds (or the rest of the minute), then repeat once |
| `SS-SYS-001` | 503 | The gateway could not reach the Identity service to check a sign-in or a session | Repeat after a few seconds; a service may be starting (scale to zero) |
| `Validation` | 400 | One or more fields are invalid; `errors` names each field and its messages | Correct the named fields |

## Database business rules: `SS1xx`–`SS5xx`

The database enforces the core rules itself (ADR 0004), and the API maps its refusals to these codes. The `detail` is
the database's own message.

| Code | Status | Meaning | What to do |
|---|---|---|---|
| `SS100` | 422 | Engine hours lower than the last reading | Check the reading |
| `SS101` | 422 | Engine hours implausibly high for the time since the last reading | Check the reading |
| `SS102` | 422 | The machine is not active | Restore the machine first |
| `SS103` | 422 | A reading out of order in time | Check `readAt` |
| `SS104` | 422 | A reading in the future | Check `readAt` and the clock |
| `SS200` | 409 | Not enough stock | Read the stock again; reduce the quantity |
| `SS201` | 409 | The donor hub would fall below its safety stock | Choose another donor or a smaller quantity |
| `SS300` | 409 | The record's status does not allow this step (for example submitting an order that is no longer a draft) | Read the record; its `allowedActions` say what is possible now |
| `SS301` | 403 | Missing permission, checked by the database; also the four-eyes rule and the own-assignment rules | Do not retry; another user must act |
| `SS302` | 403 | The hub is not the user's (hub scope) | Act at the own hub, or by a user of that hub |
| `SS400` | 422 | The quantity breaks the supplier's minimum or pack size | Use a quantity of at least `moq` and a whole number of packs |
| `SS401` | 422 | The supplier does not offer the part | Choose another supplier |
| `SS402` | 422 | No valid supplier price today | Add a price for the supplier part |
| `SS403` | 422 | A goods receipt line above the order line's open quantity | Receive at most the open quantity |
| `SS500` | 422 | An archived record was chosen (hub, part, supplier, position, ...); the `detail` names it | Choose an active record or restore it |
| `SS501` | 409 | The record cannot be archived while in use; `reasons` lists the uses | Resolve the listed uses first |
| `SS502` | 422 | A part analogue rule: a self-link, a duplicate pair, a second successor or a supersession cycle | Change the link |
| `SS503` | 409 or 422 | A record that never changes was changed: a price that has started, or a price that cannot be withdrawn | Enter a new price from today instead (see [known limitations](#known-limitations)) |
| `SS504` | 422 | A personal-data rule, for example anonymising a company | Personal-data steps apply to private persons only |

## Generic database outcomes

| Code | Status | Meaning | What to do |
|---|---|---|---|
| `Database.ConcurrencyConflict` | 409 | The record changed since it was read (stale `If-Match`), or two transactions collided | Read again and repeat with the new version ([idempotency](idempotency.md)) |
| `Database.UniqueViolation` | 409 | A value that must be unique is taken | Choose another value |
| `Database.ForeignKeyViolation` | 422 | A referenced record does not exist (an unknown currency, part or model) | Use an existing reference |
| `Database.CheckViolation`, `Database.NotNullViolation`, `Database.ExclusionViolation` | 422 | A database constraint refused the values | Correct the values the `detail` names |
| `Database.InsufficientPrivilege` | 403 | The database refused the operation | Do not retry |

## Module codes: `<Module>.<Error>`

Each module returns its own expected errors with codes of the form `<Module>.<Error>`; the reference page of each
operation lists the ones it can answer. The families, with their status:

| Family | Status | Examples | What to do |
|---|---|---|---|
| `*.Invalid*`, `*.Required`, `*.TooLong`, `*.Duplicate*`, `*.NoLines` | 400 | `Inventory.InvalidQuantity`, `Procurement.UrgentReasonRequired`, `Fleet.DuplicatePart`, `Procurement.NoLines` | Correct the request |
| `*.VersionRequired` | 400 | `Catalog.VersionRequired`, `Procurement.VersionRequired` | Send `If-Match` with the version read |
| `Catalog.InvalidPaging`, `Catalog.BodyRequired` | 400 | | Fix the paging or send the JSON body |
| `MasterData.Csv*`, `Inventory.Import*` | 400, 409 | `MasterData.CsvHeader`, `Inventory.ImportDuplicate` (409) | Fix the file; a duplicate file was already imported |
| `*.NotFound`, `*NotFound` | 404 | `Inventory.PartNotFound`, `Procurement.PurchaseOrderNotFound`, `Catalog.NotFound` | Check the id |
| `*.OutOfBrandScope`, `Procurement.ActionNotAllowed`, `Catalog.PersonalDataRequired` | 403 | | Another user, or the permission, is needed |
| `*.CodeTaken`, `*.Exists`, `*.AlreadyFlagged`, `Fleet.ReadingConflict`, `Forecasting.NoTraining`, `Forecasting.NoSupplier`, `Procurement.NotExported`, `Identity.LastAdministrator`, `Identity.DutyConflict` | 409 | | The current state forbids it; read again |
| `*.Unknown*`, `*.Archived`, `*.Locked`, `*.CodeFixed`, `*.CodeImmutable`, `Inventory.NoRoute`, `Fleet.CompletionHoursTooLow` (400) | 422 | `Procurement.UnknownSupplier`, `Identity.RoleLocked`, `Catalog.CodeImmutable` | A rule refuses it; the `detail` says which |

A reading's warning `Fleet.HubArchived` is not an error: it comes in the 201 body of a stored reading.

## Errors that are not ProblemDetails with a code

- **500:** an unexpected failure. The body is a ProblemDetails with `traceId` and no `code`; report the `traceId`.
- **A path that does not exist (404), a method a path does not have (405), or a body that cannot be read as JSON
  (400):** the framework answers before any endpoint runs, so there is no `code`. The catalogue writes check their body
  themselves and answer `Catalog.BodyRequired` instead.
- **502 or 504 from the gateway:** a module service did not answer the proxy in time (it may be starting from zero). The
  body has a `traceId` but no `code`. Repeat after a few seconds.

## Known limitations

- `SS503` answers 422 when the API refuses the change and 409 when the database does, for the same rule. **What to
  do:** branch on the `code`, not the status; treat `SS503` with either status as the same refusal (enter a new price
  from today instead). The status will be made consistent after the review window, with a CHANGELOG entry, because
  changing it now would change the API's behaviour during the review (#568).
- A proxy failure at the gateway (502, 504) carries no `code`; only a failed call to Identity is `SS-SYS-001`.

Both are tracked in #568.
