# ADR 0030: Supplier prices, currency, contacts and lead times

- Status: Accepted; amended (re-pricing of purchase-order lines; correcting a price in effect, see the amendments)
- Date: 2026-11-28
- Relates to: [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) sections 3.4, 5.1, 8 and 14.3 item 13 (PR 7k), [ADR 0025](0025-generic-master-data-mechanism.md), [ADR 0028](0028-permissions-model.md), [ADR 0029](0029-warehouse-copies-and-fleet-hub-references.md)

## Context

Stage 7 turns the supplier tables, ported unchanged from V016 (`procurement.supplier`, `supplier_part`, `supplier_price`), into maintained data, and stage 8 needs lead times. The product owner's requirements for 7k (28 November 2026) change the price model and add rules:

1. Money is numeric, never floating point. A price carries an ISO 4217 currency. There is no exchange-rate conversion. A purchase order has one currency, and the demo data is in EUR.
2. The price at a date is the row with the latest `valid_from` on or before that date, unique per part, supplier and `valid_from`. Past rows are immutable: a price change is a new row, so existing purchase orders never change retroactively. The database enforces this.
3. At most one primary supplier per part, enforced by the database.
4. Lead time for stage 8: the primary supplier's lead time, else a configurable default, always above 0, exposed through a copy (ADR 0029 amendment 2).
5. Archiving a supplier is refused while it has open purchase orders or is the primary supplier of an active part (SS501, in the API and the database, from one shared reason function).
6. Supplier editing defaults to the Administrator only, a separation of duties from purchase-order creation (decision 2 of 14.2).
7. Supplier contact persons are personal data and are included in anonymisation.

The V016 table `supplier_price` stores a `daterange` per row with an EXCLUDE constraint against overlaps. A price change closes the open period, which updates a past row. That conflicts with requirement 2.

## Decision

1. **Prices are an append-only history.**
   - `supplier_price` keeps one row per price: `supplier_part_id`, `valid_from date`, `unit_price numeric(12,2) > 0`, `currency_code`, audit columns.
   - It is unique on `(supplier_part_id, valid_from)`. `supplier_part` is unique per supplier and part, so this is unique per part, supplier and `valid_from`.
   - The `daterange` column and its EXCLUDE constraint go. The migration keeps every row, with `valid_from = lower(valid_during)`.
   - **The price at a date** is the row with the latest `valid_from` on or before it: `procurement.price_at(supplier_part_id, date)`, used by the purchase-order line trigger and the API.
   - **Immutable:** a trigger refuses every UPDATE, and every DELETE of a row whose `valid_from` is today or earlier (SS503). No application role holds UPDATE.
   - A future price that is not yet in effect may be withdrawn (DELETE), because no document can have used it yet. A correction is a new row with a later `valid_from`.
   - **Purchase orders never change retroactively:** a line stores its `unit_price` and currency when it is created, and later price rows never touch it.
2. **Currency.**
   - Amounts are `numeric` in the database and `decimal` in C#; no `float` or `double` touches money.
   - `ref.currency` (Platform reference data: ISO 4217 code, name, minor units) lists the accepted currencies. Seeded: EUR, USD, GBP, PLN, SEK, DKK, NOK, CHF, CZK, HUF.
   - `supplier_price.currency_code` references it, and so do `supplier.currency_code` (the supplier's default) and `purchase_order.currency_code`.
   - A purchase-order line takes only a price in the order's currency; another currency is SS402 ("no valid price"), because nothing converts. The demo data is EUR throughout.
3. **Primary supplier:** `supplier_part.is_preferred`, shown as "primary", with a partial unique index on `part_id WHERE is_preferred AND NOT is_archived`. Part suppliers are archived, not deleted, because purchase-order lines refer to them.
4. **Lead times reach stage 8 as copies.**
   - `supplier_part.lead_time_days` keeps its CHECK of 1 to 365.
   - The configurable default lives in `procurement.lead_time_policy`: one row, `default_lead_time_days` with a CHECK of 1 to 365, audited, changed by an administrator with If-Match.
   - Procurement publishes two events, **`PrimarySupplierChanged`** (per part: the primary supplier and its lead time, or none) and **`LeadTimeDefaultChanged`** (the default).
   - Forecasting keeps `forecast.primary_supplier_copy` and `forecast.lead_time_default_copy`, written only by SECURITY DEFINER apply functions (newest event wins) and filled by the job `procurement.lead-time-publish`.
   - Forecasting's own `ILeadTimes` resolves a part's lead time as the primary's lead time, else the default.
   - Splitting the two facts means a changed default is one event, not one per part.
5. **Archive guard of a supplier.** `procurement.supplier_archive_reasons(id)` lists:
   - open purchase orders (draft, pending approval, approved);
   - active parts whose primary supplier it is (active per `procurement.part_snapshot`, the copy of `PartCatalogChanged`).

   The API guard and `trg_supplier_catalogue_guard` both call it (SS501).
6. **Permissions.**
   - `Procurement.Supplier.View` goes to every role, like the other catalogues.
   - `.Create` and `.Archive` are new, and with the existing `.Edit` (which also covers part suppliers, prices and contacts) they default to the Administrator only.
   - The Superadministrator holds everything, as always.
7. **Supplier contacts are personal data.**
   - `procurement.supplier_contact` holds `supplier_id`, `full_name`, `job_title`, `email`, `phone`, `note`, `anonymised_at` and audit columns.
   - The audit trigger leaves out the personal columns, as for employees.
   - `procurement.anonymise_supplier_contact(id)` (SECURITY DEFINER, `Procurement.Supplier.Edit`) blanks them, records `anonymised_at` and keeps the row for history.
   - Contacts never travel in events, so no outbox payload holds them.
   - The supplier's `order_email` stays: it is a shared order mailbox, not a person (plan 3.4).

## Consequences

- One Platform migration (`ref.currency`) and Procurement migrations that move the price column without losing a row. The schema diff records the change from the V016 model.
- `procurement.trg_po_line_validate` reads `price_at` and the order's currency instead of `valid_during @> current_date`, through a new script. No applied script changes (#152).
- Forecasting gains two small copies and their consumers. Stage 8 reads lead times locally and never calls Procurement.
- A new database error code, **SS503** (an immutable record was changed), maps to 409 in `DatabaseErrorMapper`.

## Amendment (product owner, 28 November 2026): prices of purchase-order lines are never refreshed silently

1. **Fixed at creation.** A line's `unit_price` is fixed when the line is created (the price in effect that day, in the order's currency, per decision 1), and nothing changes it implicitly afterwards.
2. **Warning at approval.** If, by the time of approval, a different price has taken effect for the same supplier, part and currency, the approval shows a warning with both prices, the line's and the one now in effect. The warning does not block the approval.
3. **Re-pricing only by an explicit user action.** "Refresh prices" re-reads the price in effect for each line of an order that is still editable (draft or pending approval). The action is audited with its reason and the old and new price of each changed line.
4. **Never silently.** No job, trigger or other action changes a line's price.

PR 7o (purchase orders, #168) builds this: the approval answer carries the price differences, and the refresh is an action of its own.

## Amendment 2 (product owner, 29 November 2026): a price already in effect is corrected by a new price

1. **Correction is a new price from today.** A wrong price that is already in effect is never edited or removed. The correction is a new price with `valid_from` today, which replaces it from today on.
2. **The wrong price stays in history for its period.** The days it was in effect keep it, so a purchase-order line created on those days still explains its price. Both rows are audited (`audit.audit_log`, who and when).
3. **The price screen says so.** Next to the price history, the screen (PR 7k3d) shows a short hint: "A price in effect cannot be changed. To correct it, add a new price from today; the old one stays in the history for the days it applied."
4. **The CSV import follows the same rule** (PR 7k3b). A different price on a day that already has one is a row error that tells the user to add a new price from today.

## Amendment (product owner, 29 November 2026, PR 7l1c): contact persons masked

Contact persons follow the one masking rule (ADR 0025 amendment of the same day):
- **Masked form:** without `Procurement.Supplier.ViewPersonalData`, the name is shown as initials ("J. P."). Job title, e-mail, phone and note are hidden.
- **Default holders:** administrators, brand managers and inventory planners (whoever creates purchase orders contacts suppliers), and the Superadministrator through "every permission".
- **Editing:** adding or changing a contact needs `Procurement.Supplier.Edit` together with this permission, in the API (403 `Catalog.PersonalDataRequired`) and in the database (`trg_contact_personal_data`, SS301).
- **Reporting:** `procurement.v_supplier_contact_masked` follows the rule through `util.mask_*`.
