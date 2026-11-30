# ADR 0025: Generic master-data mechanism

- Status: Accepted; amended by [ADR 0029](0029-warehouse-copies-and-fleet-hub-references.md) amendment 2 (names in the history)
- Date: 2026-11-28
- Amends: [ADR 0011](0011-database-ownership-per-module.md) decision 3 for brands (catalogue `catalog.brand`, stage 7 PR 7h)
- Relates to: [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) sections 2 and 3, [ADR 0013](0013-domain-model-and-persistence.md), [ADR 0019](0019-public-api-documentation.md)

## Context

Stage 7 adds about a dozen catalogues: brands, manufacturers, parts, analogues, adjustment reasons, suppliers, customers and the warehouse catalogues. Each needs the same behaviour: search, paging, optimistic concurrency, archiving instead of deleting, a change history, CSV import and export, an autocomplete field. Written one by one, these drift apart and multiply the tests. The product owner's scope (M1–M4) asks for one mechanism that every catalogue uses.

## Decision

1. **One record shape.** Every catalogue row has a `code` (business key, unique, fixed after creation; only an administrator may change it, because files and other systems refer to it), a `name`, `is_archived`, `archived_at`, `archived_by`, `created_at`, `updated_at`, `xmin` as the concurrency token and the audit trigger. In code: `MasterRecord<TId>` (SharedKernel) is the aggregate base; `MapMasterRecord` (Infrastructure) maps the columns, the unique code and trigram indexes on code and name. One table per catalogue, real FKs inside the module, no polymorphic tables.
2. **One API shape, built from a definition.** A catalogue supplies a `CatalogDefinition` (route, policies, projection, how a write creates or changes a record, archive guard, field labels for the history, OpenAPI examples). `MapCatalog` builds the same endpoints for every catalogue: list with search, archived switch, sort and paging; detail with `ETag`; lookup of active entries; create; update, archive and restore with `If-Match`; and the history. Each endpoint is documented (summary, description, parameters, responses, examples; ADR 0019).
3. **Writes go through the record and EF** (ADR 0013) in one explicit transaction of the module's unit of work. The transaction's start sets the session context, so the audit trail names the user. A stale version gives 409, a missing one 400 `Catalog.VersionRequired`.
4. **Archive instead of delete.** An archived record stays on past documents, leaves the lookup and is refused by new documents and catalogue writes with **SS500** (422). Archiving runs the catalogue's guard; if something still uses the record, it is refused with **SS501** (409) and the list of reasons ("on hand 12 at KLP").
5. **History from the audit trail.** `audit.record_history(table, record id, page, size)` (SECURITY DEFINER) reads one record's entries from `audit.audit_log`, only for tables a module registered in `audit.history_table`; the trigger already leaves out personal data. The endpoint names the people from the module's copy of Identity's employees (`IActorNames`; see the amendment) and returns plain words: when, who ("Rasa K."), action, and each field with its old and new value.
6. **Errors are shared:** `Catalog.NotFound`, `Catalog.CodeTaken`, `Catalog.CodeFixed`, `Catalog.VersionRequired`, `Catalog.InvalidPaging`, SS500, SS501 (`reasons`), SS502 for the analogue rules (PR 7i).
7. **CSV and the web components** follow in their own PRs (7g, 7f2) on the same definition.

The first catalogue is the adjustment reasons: every new stock adjustment names an active reason that allows its direction. Some reasons also require a note. The ledger's insert trigger enforces the reason, and `ck_stock_movement_source_document` accepts the reason in place of the note. Older adjustments keep only their note; the ledger is never rewritten.

## Consequences

- A new catalogue is an aggregate, a Fluent configuration, a definition and a migration; its endpoints, behaviour and documentation come from the mechanism, and the mechanism's tests (once, on the adjustment reasons) cover them.
- The endpoint builder reads the request body itself, because the ASP.NET route-handler analyzer cannot inspect a body parameter of a generic type. A missing or malformed body gives 400 `Catalog.BodyRequired`.
- `app_read` has USAGE on the `audit` schema so it can call the history function; `audit.audit_log` itself stays closed to it (T03).
- Codes stay stable: a planner cannot rename one (422 `Catalog.CodeFixed`), an administrator can.

## Amendment (ADR 0029 amendment 2, PR 7j1c)

The history first named the people through a synchronous call to Identity (`IEmployeeDirectory.FindAccountOwnersAsync`). Now each module that shows history keeps a read-only copy of Identity's employees, fed by `EmployeeDirectoryChanged`, and implements `IActorNames` over it: Inventory since PR 7j1c, Fleet and Procurement when their catalogues need it.

## Amendment (STAGE_7_PLAN 14.5, PR 7l1b): personal data in a catalogue

Customers are the first catalogue whose name is personal data. A definition can now name a `PersonalDataPermission` with a `Mask` for its records and a `MaskLookup` for its lookup entries. For a caller without the permission, the mechanism:
- masks every record that leaves the catalogue: list, detail, the responses of archive and restore, and the CSV export;
- masks every lookup entry;
- searches the code only and sorts `name` by code, so a masked name cannot be found out;
- refuses create, update and import with 403 `Catalog.PersonalDataRequired`, because a masked name sent back would overwrite the real one. Archive and restore stay allowed.

The catalogue keeps the personal columns out of the audit trail (`audit.trg_row_audit` arguments) and out of every event, so the history and the outboxes never hold them. The database twins are the catalogue's own:
- column grants that hide the personal columns from `app_read`;
- a masked view;
- a write trigger requiring the same permission;
- an anonymisation function.

## Amendment (product owner, 29 November 2026, PR 7l2b): machines, archive and status

Machines are a catalogue whose records already had a lifecycle (`active`, `inactive`, `decommissioned`):
- **Archiving is decommissioning.** The database sets the status `decommissioned` on archive and `active` on restore, in the same write, and `ck_machine_archived_decommissioned` keeps `is_archived = (status = 'decommissioned')`. Restore always gives `active`; the user sets `inactive` separately (status `active` or `inactive` in the machine's write).
- **Inactive is not decommissioned.** Agricultural machines are seasonal, and an idle machine is still in service. It behaves exactly as an active one: it accepts engine-hours readings, readings draft service orders as usual, and manual service orders are allowed. Its calendar and engine-hour maintenance is still computed, and the due list flags it "inactive". Kit holds still expire after 7 days, so an idle machine cannot tie up stock for long. Only a decommissioned machine refuses readings, drafts and orders.
- **Decommissioning is refused while the machine has open service orders** (SS501, `fleet.machine_archive_reasons`, called by the API guard and the trigger).
- **The name is derived.** The database sets the name from the model and the year on every write and refreshes it when a model is renamed; no client sends it. An optional fleet label (e.g. "Combine #2"), unique per customer when set, is shown instead when set, and search covers the VIN, the name and the label.

Two optional definition hooks serve this: `MapList` (off: the catalogue keeps its own richer list, as `MapDetail` keeps a detail) and `SearchFilter` (what a search text matches beyond the code and the name).

## Amendment (product owner, 29 November 2026, PR 7l1c): one masking rule

This replaces the masked form of the personal-data amendment above. One rule holds for the whole system, in API responses, CSV exports, database views and record history:
- **Names:** a person's name is shown as initials, every word one letter and a full stop ("J. P."), never the full first name. The functions are `util.mask_name` in the database and `SharedKernel.PersonalData.MaskName` in C#.
- **E-mail and phone:** fully hidden (`util.mask_email` and `util.mask_phone` return NULL).
- **Customers:**
  - a company's name is not personal data and is shown as it is;
  - a private farmer's name is shown as the code and the initials ("CUST-000142 · J. P.");
  - for a caller who sees masked data, search covers the code and companies' names (`MaskedSearchFilter`).
- **Record history:** names the colleague who made a change by first name and initial ("Rasa K."). The audit trail must identify which colleague did what, which is the employer's legitimate interest, and masking protects external people. An anonymised employee stays "Anonymised Employee"; the reporting role sees initials in its views (#246). Customers' and contacts' names stay out of the audit trail (product owner, 29 November 2026, after #252).
- **CSV references:** a catalogue CSV may resolve codes through reference sets (`LoadReferences`), so files name other records by code. The customer CSV gives the regional hub as `region_warehouse_code`.

## Amendment (PR 7m1, 30 November 2026): a catalogue record with child rows

Service works (`fleet.service_work`, STAGE_7_PLAN 3.5) are the first catalogue whose record owns child rows, its standard kit (`fleet.service_work_part`). The mechanism stays as it is:
- **One write, the whole record:** the kit is part of the write body and replaces the stored kit in the same transaction. It is mapped as an owned collection, so the mechanism's load, update and save handle it without a hook. A part that stays keeps its row (the key is work and part); a quantity change is an update, not a delete and insert.
- **Permissions:** the kit table carries `util.trg_require_write_permission` too. An insert needs Create or Edit (a new work writes its kit under Create), a change or delete needs Edit.
- **References:** the kit takes parts from Fleet's part copy (a real FK inside the module) and only active ones (SS500, `fleet.trg_service_work_part_active`); a kit keeps a part that becomes inactive later. A work applies to one model, one brand, or any machine; an archived model or brand cannot be chosen (SS500).
- **CSV:** one row per work. The model and the brand are codes, and the kit is one column of `BRAND/OEM-NUMBER*QUANTITY` entries separated by semicolons, because an OEM number alone is not unique across brands.
- **History:** the record history shows the work's own row; kit changes are in the audit trail of the kit table.
- **Data migration in 7m2 (STAGE_7_PLAN 4.3; product owner, 30 November 2026):** every existing plan kit becomes one service work named after its plan.
  - A plan of one of T001's two kinds (engine service; transmission and hydraulic service) gets the norm hours T001 uses for that kind.
  - The plan kit table becomes a view with the same name and columns over the works' kits; an INSTEAD OF INSERT trigger adds a SQL writer's row to the plan's own work (`fleet.plan_service_work`, which the migration uses too), so the demo data and test setups keep writing plan kits as before.
  - **As built:** kits carry no FK to Fleet's part copy, because SQL writers (the demo data, the plan kit view) write kits before the copy is filled and the copy may lag between services; the active-part check reads the copy when it has the part and, like the permission trigger, exempts the table owner (migrations, the demo data), so existing kits keep parts that became inactive.
  - Any other plan's work gets a placeholder value that is never presented as real: the work is marked **"norm hours need review"** (`norm_hours_review` on `fleet.service_work`, shown on the service works screen). The mark clears when an administrator confirms the value or edits it, as "Changed by upgrade" on roles does for upgrade grants (ADR 0028 amendment). Works created through the API or the CSV never carry the mark.

