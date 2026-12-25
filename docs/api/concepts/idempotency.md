# Idempotency, concurrency and safe retries

What happens when a client sends the same request twice: after a timeout, a lost answer or a double click. Written
from the code.

**In short:** reads are always safe to repeat. Updates are protected by optimistic concurrency (`ETag` / `If-Match`).
State transitions refuse a repeat with 409 instead of doing it twice. A few operations recognise an identical repeat and
answer as before. **POST creates have no `Idempotency-Key`**: a repeated create makes a second record. Between modules,
messages are delivered at least once and applied exactly once.

## By HTTP method

| Method | Repeat behaviour in SmartSpare |
|---|---|
| `GET` | Safe and idempotent: no GET changes data. |
| `PUT` | Idempotent: a PUT carries the whole new state (a record, a kit, a set of responsibles, the lines of a draft order), so sending it again gives the same state. A PUT with `If-Match` is refused the second time, because the first one changed the version (see below). |
| `DELETE` | `DELETE /api/v1/procurement/approval-thresholds/{currency}`, the only DELETE, needs `If-Match`; a repeat finds no threshold (404). |
| `POST` (create) | **Not idempotent.** A repeat creates a second record, except where a business key refuses it (a catalogue code: 409 `Catalog.CodeTaken`; the same import file: 409 `Inventory.ImportDuplicate`). |
| `POST` (action) | A state transition (`.../approve`, `.../submit`, `.../dispatch`, `.../cancel`, ...) is refused when repeated: 409 `SS300`, the status no longer allows it. Exceptions that answer as before are listed below. |

## Optimistic concurrency: `ETag` and `If-Match`

Editable records carry a **version**: PostgreSQL's row version (`xmin`), so any change of the row changes it.

- A read returns the version in the body (`version`). Catalogue records (`GET .../{id}`, and the 201 of a create), stock
  positions, positions, employees and roles also return it as the `ETag` header, for example `"8123"`.
- A write sends it back as `If-Match` (`"8123"` or `8123`; a weak tag or `*` counts as missing).
- **Missing `If-Match`:** 400 with the module's code: `Catalog.VersionRequired` (catalogues, the planning policy,
  recommendation decisions, part analogues, warehouse routes, approval thresholds, the lead-time policy, supplier parts
  and contacts), `Inventory.VersionRequired` (stock levels), `Procurement.VersionRequired` (purchase-order steps) or
  `Identity.VersionRequired` (positions, employees, roles).
- **Someone changed the record meanwhile:** 409 `Database.ConcurrencyConflict`. Read the record again, apply the change
  to the new state, and send it with the new version.

So a retried update never overwrites a change made in between, and a retried update that already succeeded is refused
with 409 rather than applied twice. Which operations need `If-Match` is stated on each
[reference](../README.md#reference-pages) row.

Not every PUT needs `If-Match`: replacing responsibles (`PUT .../responsibles`) and the lines of a draft purchase order or
of a service order are whole-state replacements without it; the last write wins.

## Operations that recognise a repeat

| Operation | On an identical repeat |
|---|---|
| `POST /api/v1/fleet/machines/{id}/readings` | The same `readAt` with the same hours answers **200** with `replayed: true`; nothing is stored or drafted again. The same time with other hours is 409 `Fleet.ReadingConflict`. |
| `POST /api/v1/fleet/service-orders/{id}/complete` | The same completion again returns the completed order. Other hours on a completed order are 409 `SS300`. |
| `PUT /api/v1/fleet/service-orders/{id}/lines` | The same kit again changes nothing and publishes no event. |
| `POST /api/v1/forecasting/runs` | While a run is pending or running, a second POST returns **that** run (202, the same `Location`): no parallel run starts ([ADR 0035](../../adr/0035-forecast-runs-as-asynchronous-request-reply.md)). |
| `POST /api/v1/fleet/customers/{id}/anonymise`, `POST /api/v1/procurement/suppliers/{id}/contacts/{contactId}/anonymise` | Repeating changes nothing. |
| `POST /api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert` | Reverting a position that is not marked changes nothing (it still needs `If-Match`). |
| `POST /api/v1/forecasting/recommendations/accept-batch` | Answers **200** and refuses every item it accepted before with `Database.ConcurrencyConflict`, because the first decision changed its version; nothing is ordered twice. Procurement also keeps one request per recommendation (`procurement.purchase_request`). |
| CSV imports `POST .../csv?dryRun=false` | An upsert by code: rows equal to the stored record count as `unchanged` and are not written. `dryRun=true` runs the whole import and rolls it back. |

## Between modules: at-least-once delivery, applied once

Modules change each other only through integration events ([asynchronous operations](asynchronous-operations.md)):

- **Outbox:** the event is written in the same transaction as the change, so it is never lost and never sent for a
  change that was rolled back. A dispatcher publishes it, and may publish it again after a crash: delivery is at least
  once.
- **Inbox:** each consumer records `(message id, consumer)` in the same transaction as its effect, and skips a message it
  has already applied. Records are kept 30 days, longer than any redelivery.
- **Revisions:** purchase-order events carry the order's revision and its full open state; Inventory applies only a newer
  revision and keeps a tombstone for a closed order, so events arriving out of order never undo newer state
  ([ADR 0031](../../adr/0031-goods-receipt-as-a-final-document.md)). The weekly demand copies work the same way.
- **Business keys:** a goods receipt line is posted to the stock ledger at most once (`inventory.goods_receipt_posting`),
  even if the message arrived twice under different ids.

## Guidance for clients

1. **Repeat reads freely.**
2. **Updates:** always send `If-Match` with the version you read. On 409 `Database.ConcurrencyConflict`, read again and
   decide; never retry blindly with a fresh version.
3. **Actions:** if an action's answer is lost, **read the resource** before repeating it. A repeated action either is
   recognised (table above) or answers 409 `SS300` because it already happened.
4. **Creates:** if a create's answer is lost, **search before creating again** (by code, number or the list sorted
   newest first). A create that succeeded answered 201 with `Location`.
5. **Rate limits:** a request refused with 429 was not processed and may be repeated after the wait
   ([rate limits](rate-limits.md)).

## Known limitations

- There is **no `Idempotency-Key` header**. A POST that creates a record (a purchase order, a transfer, a service order,
  a stock adjustment, a counter sale, a goods receipt) creates a second one when repeated, unless a business rule refuses
  it (a goods receipt never exceeds the order's open quantity: 422 `SS403`). Follow guidance 4 until the key exists. Tracked in #566 (`future`; not built before the code freeze).
