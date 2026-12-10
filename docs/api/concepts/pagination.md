# Pagination and lists

- A list that can grow is paged with `page` (from 1) and `pageSize` (default 25, at most 100).
- The answer is `PagedResponse<T>`: `items`, `page`, `pageSize` and `totalCount`, the number of all matches.
- A page past the end is empty, not an error. An invalid `page` or `pageSize` is a 400: a validation problem with the
  field, or `Catalog.InvalidPaging` for a catalogue list (adjustment reasons, brands, manufacturers, parts).
- Search text matches literally: `%` and `_` are not wildcards.
- Short reference lists, such as the seven warehouses, are returned whole.

Exceptions to the page model are named on their reference rows: the audit ledger is keyset-paged by `cursor` and `limit`
([reporting](../reference/reporting.md)), and the forecasting lists take `take` ([forecasting](../reference/forecasting.md)).
