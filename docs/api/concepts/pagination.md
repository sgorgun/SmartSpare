# Pagination, sorting and lists

How lists are paged, ordered and bounded. Written from the code.

**In short:** a list that can grow is **page-numbered**: `page` from 1, `pageSize` 25 by default and at most 100,
answered as `PagedResponse<T>` with the total count. Its order is fixed, and almost every order ends on a unique key, so
a record never appears on two pages of an unchanged list; the three exceptions are listed under
[known limitations](#known-limitations). The audit ledger, which grows fastest, is
**keyset-paged** with a cursor. Short lists answer whole or take a `take` or `limit` bound.

## Page-numbered lists

```http
GET /api/v1/inventory/transfers?status=approved&page=2&pageSize=25
```

The answer is a `PagedResponse<T>`:

| Field | Meaning |
|---|---|
| `items` | The records of this page, in the list's order |
| `page` | The page number, from 1 |
| `pageSize` | The page size used |
| `totalCount` | All matches across all pages; the last page is `ceil(totalCount / pageSize)` |

- A page past the end is **empty, not an error**.
- An invalid `page` (below 1) or `pageSize` (below 1 or above the maximum) is a **400**: `Catalog.InvalidPaging` for the
  catalogues, purchase orders and their history, otherwise a validation problem naming the field.
- `totalCount` is counted at the time of the request. Between two requests a list can change; read again from page 1
  when counts or order matter.

| List | Default / maximum `pageSize` | Order |
|---|---|---|
| Catalogues: parts, brands, manufacturers, warehouses, adjustment reasons, customers, machine models, service works, suppliers | 25 / 100 | by `sort` (below) |
| A catalogue record's history (`.../{id}/history`), a purchase order's history | 20 / 100 | newest first |
| `GET /api/v1/fleet/machines` | 25 / 100 | VIN |
| `GET /api/v1/fleet/machines/{id}/readings` | 25 / 100 | newest reading first |
| `GET /api/v1/fleet/maintenance/due` | 25 / 100 | due date (unknown dates last), then remaining hours, then urgency |
| `GET /api/v1/fleet/service-orders` | 25 / 100 | newest first, then id |
| `GET /api/v1/identity/users`, `.../positions`, `.../employees` | 25 / 100 | user name; position name; employee name, then code |
| `GET /api/v1/inventory/stock` | 25 / 100 | hub code, then OEM number |
| `GET /api/v1/inventory/movements` | 50 / 200 | newest first, then id |
| `GET /api/v1/inventory/transfers` | 25 / 100 | newest first, then id |
| `GET /api/v1/inventory/imports` | 25 / 100 | newest upload first, then id |
| `GET /api/v1/procurement/purchase-orders` | 20 / 100 | newest first, then id |
| `GET /api/v1/procurement/goods-receipts` | 20 / 100 | newest receipt first, then id |

## Sorting and search in the catalogues

The catalogue lists take `sort`, `search` and `archived`:

| `sort` | Order |
|---|---|
| (none), `code`, or any other value | code, ascending |
| `-code` | code, descending |
| `name` | name, then code |
| `-name` | name descending, then code |

- An unknown `sort` value is not an error: the list falls back to the code order.
- A user who sees a catalogue's names masked (customers without `Fleet.Customer.ViewPersonalData`) gets the code order
  for `name` too, so the order cannot reveal the hidden names.
- The code is unique in each catalogue, so every order is stable.
- `search` matches literally (`%` and `_` are not wildcards), is cut to 100 characters, and covers the code and the name,
  plus the catalogue's extra searched columns (for example a part's description).
- `archived=false` (the default) lists active records only; `archived=true` lists the archived ones.

## Keyset paging: the audit ledger

`GET /api/v1/reporting/audit` grows by every change in the system, so it pages by position rather than by number:

```http
GET /api/v1/reporting/audit?table=purchase_order&limit=50
GET /api/v1/reporting/audit?table=purchase_order&limit=50&cursor=<nextCursor of the previous page>
```

- `limit`: 50 by default, 1 to 200 (outside: 400).
- The answer's `nextCursor` names the last entry of the page; send it as `cursor` for the next page. It is `null` on the
  last page. A cursor the API did not issue is a 400.
- The order is newest first, then by id, so a new entry never shifts the pages already read.
- `from` is inclusive and `to` exclusive; `from` must be before `to`.

## Bounded lists without pages

| List | Parameter | Default | Bounds |
|---|---|---|---|
| Catalogue lookups (`.../lookup`), a machine's service works for a repair | `limit` | 20 | 1 to 50, active records, by code |
| `GET /api/v1/forecasting/runs` | `take` | 10 | 1 to 100, newest first |
| `GET /api/v1/forecasting/recommendations` | `take` | 100 | 1 to 500, newest first |
| `GET /api/v1/forecasting/models/{id}/series` | `take` | 50 | 1 to 200 |
| `GET /api/v1/inventory/exceptional-demand`, `.../candidates` | `limit` | 100 | 1 to 500 |

A `take` or `limit` outside its bounds is **clamped, not refused**. Short reference lists (the hubs, the categories, the
units of measure, the roles, the permissions) are returned whole.

## Guidance for clients

- Follow `totalCount` or an empty page to stop; never assume a fixed number of pages.
- For an export, prefer the CSV endpoints of the catalogues (`.../csv`), which return every record at once, to paging.
- For a sync of the audit ledger, keep the last `nextCursor`; it stays valid as entries are added.

## Known limitations

Three orders have no unique last key, so records that tie may swap places between two requests, and a record can show on
two pages or on none while paging through the ties:

- `GET /api/v1/fleet/maintenance/due`: plans with the same due date, remaining hours and status;
- `GET /api/v1/inventory/stock`: two brands' parts with the same OEM number at one hub;
- `GET /api/v1/identity/positions`: positions with the same name.

Tracked in #569.
