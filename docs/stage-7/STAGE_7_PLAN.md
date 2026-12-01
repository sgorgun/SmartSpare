# SmartSpare — Stage 7 Plan: Master Data, Employee-Derived Authorization and Procurement

Status: **approved** (27 November 2026, with the review decisions and corrections of section 14; proposed the same day). Stage 7 of the work plan ([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)), tracked in #153. Release target: **v0.7.0**.

Stage 7 turns SmartSpare from a set of workflows over seeded data into a system a dealer can run:
- **people and rights from one source**: employees and positions are the only place where "who is who" is edited; user accounts are created from employees, and every permission is derived (section 1);
- **one master-data mechanism** for every catalogue: code and name, trigram search, paging, If-Match, archive instead of delete, change history, CSV template, import with a dry run, and export (section 2);
- **every catalogue** a dealer needs, each in its owning module, with the documents picking only active entries (sections 3 and 4);
- **the Procurement core**: purchase orders with the four-eyes rule and goods receipt reaching Inventory as an event, which removes the last transitional objects of Procurement (#13, section 5).

**Product owner's decisions, 27 November 2026** (final stage 7 scope, superseding every earlier stage 7 instruction):
- **Scope:** master data + employee-derived authorization + procurement. No catalogue is cut. The conventions follow mature inventory and ERP systems (SAP, Odoo, 1C): codes as business keys, archive instead of delete, validity-dated prices, a primary vendor per part, interchangeability and supersession of parts, reason codes on adjustments.
- **Schedule** (replaces the windows of 27 November): stage 7 **28 November – 6 December**; stage 8 (ML) 7–11 December; stage 9 (Reporting, minimal) 12 December; stage 10 (Azure, first deployment with the cron jobs) 13–14 December; **code freeze 15 December**; thesis and presentation outside the repository 15–23 December; reserve 24 December – 2 January; pre-defence 3 January 2027.
- **Order of work:** authorization rework → generic mechanism → catalogues → document integration → procurement → documentation.
- **Demo-ready `main`:** the expert reviews run 2–10 December. Every PR leaves `main` working and demonstrable; the authorization rework is behind complete tests and a migration.
- **Autonomous delivery** as in stages 4–6 once this plan is approved: implement per plan, CI as the full gate (locally only the changed steps, one at a time), merge on green with a rebase, log on #153; stop only on plan contradictions, decisions not covered here or by an ADR, money or accounts, or date risk.

Inputs, as on `main` (v0.6.0 + the schema-diff gate):
- [MODULE_MAPPING.md](../database/MODULE_MAPPING.md) sections 1.2, 1.3, 1.5, 2, 3.1 (X12–X14), 3.5, 3.6, 4.2;
- [DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md) sections 4.1, 5, 6.3 (procurement functions, US12–US16, WF04), 8;
- [STAGE_3_PLAN.md](../stage-3/STAGE_3_PLAN.md) sections 3 and 9 (policies, brand scope, the parity rule), ADRs 0014 and 0016 (sign-in, claims, internal token), ADR 0024 (acting user of events);
- [STAGE_5_PLAN.md](../stage-5/STAGE_5_PLAN.md) (domain-model pattern, the SQL function as the invariant guard, `DatabaseErrorMapper`, the event publication rule, coverage by layer) and [STAGE_6_PLAN.md](../stage-6/STAGE_6_PLAN.md) (this document's format, the part snapshot, the kit flow);
- the existing CSV import (`Features/Imports`, `CsvImportFile`, `staging.process_batch` with the 5 % gate) and the stock-levels screen with `If-Match` on `xmin` (`StockCommands`, `Versions`, `StockPositionPage`), both reused;
- #152 (SQL resources of applied migrations must never change; the 42P07 on `v_service_kit_shortage`).

**What exists today (facts the plan builds on).** No employee or position table exists. `iam.app_user` carries name, e-mail, phone and one `home_warehouse_id`; roles (`iam.user_role`) and brand scope (`iam.user_brand`) are edited by hand on `/admin/users` (`PUT /users/{id}/access`). Claims: `role`, `ss:brand`, `ss:warehouse` (one value); the BFF re-validates the session every 5 minutes. Brands are Platform reference data (`ref.brand`, no archive, no audit); manufacturers, adjustment reasons, service works and responsible-employee assignments do not exist. `catalog.part_analogue` has no type or direction. Parts are written only by the CSV import; warehouses, suppliers, customers and machines have no write API. Procurement is still the stage 2 table port (`PersistenceModel.cs`, only `/ping`); `procurement.receive_purchase_order_line` writes `inventory.stock_movement` (X12), and the in-transit objects read `procurement` (X13, X14). Nothing reads the audit trail through the API.

---

## 0. Summary of decisions

| # | Decision | Section |
|---|---|---|
| A1 | **Organisation model in Identity:** `iam.position` with a role template (`iam.position_role`), `iam.employee` (the person: number, name, contacts, position, hire and leave dates), and `iam.app_user.employee_id` (`NOT NULL`, unique). An account is created from an employee and never exists without one; an employee needs no account. Name, e-mail and phone move from the account to the employee. | 1.1 |
| A2 | **Rights are derived, never edited:** roles = the position's role template; brand approval scope = "brand manager" assignments on brands; hub access = "keeper" or "service base" assignments on warehouses. One pure domain service (`EffectiveRightsCalculator`) computes them with their **origin**; the claims, the admin screen and the SQL session context all come from it. `PUT /users/{id}/access`, `iam.user_role`, `iam.user_brand` and `app_user.home_warehouse_id` are removed after a shadow period. | 1.2 |
| A3 | **Responsible-employee assignments live with the record they are about** (one table per record kind, in the owning module, with a real FK to the record) and follow one shared pattern. The rights-bearing ones (brand manager, warehouse keeper, service base) reach Identity as the event `ResponsibilitiesChanged`; Identity keeps a read-only projection and derives from it. Granting or revoking a rights-bearing assignment requires the `Administration` policy, whichever module owns the record. | 1.3, 3.7 |
| A4 | **Immediate effect:** every change that alters a user's effective rights (position, role template, assignment, deactivation) rotates the security stamp; the BFF checks the session every **30 seconds** (was 5 minutes), and sign-in checks the employee's status directly. A deactivated employee cannot sign in from the moment the change commits. | 1.4 |
| A5 | **Hub access becomes a list:** `ss:warehouse` may repeat, the session GUC `app.warehouse_ids` replaces `app.home_warehouse_id`, and `util.require_hub(warehouse)` (SS302) replaces the inline checks. Hub access guards **writes only**: reads stay unscoped, as decided in stage 3 (planners and brand managers see stock across every hub and brand). For writes, only `ADMINISTRATOR` is unrestricted; a keeper without a hub assignment has no hub access (least privilege; today a missing home hub meant "unrestricted"). | 1.2, 1.6 |
| M1 | **One master-data mechanism** in BuildingBlocks, ApiContracts and the web client: record base (code, name, archive, `xmin`), Fluent configuration helper (unique code, trigram indexes, audit trigger), an endpoint builder (list with search, filters and paging; detail with `ETag`; create; update and archive/restore with `If-Match`; history; CSV), archive guards, and shared MudBlazor components. New ADR 0025. | 2 |
| M2 | **Archive instead of delete** everywhere: archived records stay referenced by history, cannot be picked by new documents (SS500), and can be restored. Archiving runs the catalogue's guard (e.g. a warehouse with stock or open documents) and is refused with the reasons (SS501). | 2.4 |
| M3 | **Change history** from the existing audit trail: `audit.record_history(table, record_id)` (`SECURITY DEFINER`, personal-data columns already excluded by the trigger) behind `GET /{catalog}/{id}/history`; every catalogue table gets `trg_audit`. | 2.5 |
| M4 | **CSV for every catalogue:** template, export, and import with a **dry run that runs the real import in a transaction and rolls it back**, so the preview and the result can never differ; duplicates in the file are errors, existing codes are updated (upsert by code), unchanged rows are not written, and the existing **5 % error gate** applies. Parts keep their bulk SQL pipeline (`staging.process_batch`) behind the same API shape. | 2.6 |
| C1 | **Brands move from Platform to Inventory** (`ref.brand` → `catalog.brand` with `ALTER TABLE … SET SCHEMA`, ids kept) and become editable; Fleet drops its FK and keeps a brand snapshot fed by `BrandCatalogChanged`. Amends ADR 0011 D3 for this one table (recorded in ADR 0025). | 3.1 |
| C2 | **Part analogues** become typed links: `INTERCHANGEABLE` (symmetric, stored once) or `SUPERSEDES` (directed, new part → old part); no self-links, one link per pair, at most one successor per part, no cycles (trigger, serialised by an advisory lock). Interchangeable groups and the current successor are views for stage 8. New ADR 0027. | 3.3 |
| C3 | **Service works** (operation code, name, norm hours, applicable brand or model, standard kit) in Fleet. Maintenance plans reference works; the plan kit `fleet.maintenance_plan_part` becomes a **view with the same name and columns** over the works' kits, so the drafting function and the kit events stay unchanged. The changes to Fleet flows are listed exactly in 4.3. | 3.5, 4.3 |
| P1 | **Purchase orders** as a domain aggregate over the existing tables and SQL guards: create, lines from the part-supplier records (price valid on the order date, MOQ, pack size, currency), submit, approve, return to draft, export, cancel; **release by threshold**: approval is required above a configurable threshold (a database setting, default €5,000), and whenever it is required the author can never approve their own order (section 14, Q1); brand scope for brand managers. | 5.1 |
| P2 | **Goods receipt as a document** in Procurement (`GR-YYYY-NNNNNN`: supplier, warehouse, delivery note, lines against open PO lines). Posting updates the PO and publishes `GoodsReceiptPosted`; Inventory posts `RECEIPT_PO` movements. `PurchaseOrderApproved` / `PurchaseOrderCancelled` keep `inventory.expected_receipt`; the in-transit objects and the PO overview become module-local. Closes #13 (X12–X14). | 5.2, 5.3 |
| Q1 | **Quality:** employee anonymisation (GDPR), grants and SQL tests for every new table, OpenAPI with ProblemDetails examples and codes, mobile-first accessible screens, "Load demo data" fills every catalogue, E2E at three viewports, coverage by layer without mocks. | 7 |
| S1 | **Stage 8 input:** analogue groups pool demand across interchangeable parts and map superseded history onto the current part; lead times from the primary part-supplier give the reorder point. Recorded in section 8 and exposed through `ISupplierQueries` and the analogue views. | 8 |

---

## 1. People and rights (Identity)

### 1.1 Model

| Table | Columns (new unless noted) | Rules |
|---|---|---|
| `iam.position` | `id smallint`, `code` (`^[A-Z0-9_]{2,30}$`, unique), `name`, `description`, master-data columns (2.1) | Catalogue. Archiving is blocked while an active employee holds the position. |
| `iam.position_role` | `position_id` FK, `role_id` FK → `iam.role`; PK both | The role template. The six roles stay seeded and fixed (`iam.role`): a role is a code-defined set of permissions, not data. |
| `iam.employee` | `id uuid`, `code` = employee number (`^E[0-9]{4,6}$`, unique), `full_name`, `email` (citext, unique, nullable), `phone`, `position_id` FK (not null), `hired_on`, `left_on`, `anonymised_at`, master-data columns | The only place where a person's data and position are edited. Archived = left the company (sets `left_on`). Personal data: masked in `iam.v_employee_masked` for callers without access, excluded from the audit values. |
| `iam.app_user` (changed) | `employee_id uuid NOT NULL UNIQUE` FK → `iam.employee`; `full_name`, `email`, `phone` dropped (7e) | Login data only: user name, password hash, security stamp, lockout, last sign-in, an account-level `is_active` (an administrator may lock an account without changing the employee). |
| `iam.employee_responsibility` | `record_kind` (`brand` \| `warehouse`), `record_id`, `employee_id` FK, `assignment_role`, `source_occurred_at`; PK the first four | **Read-only projection** of the rights-bearing assignments (A3), written only by the `ResponsibilitiesChanged` consumer. |
| `iam.v_effective_right` | view: `user_id`, `kind` (`role` \| `brand` \| `warehouse`), `value`, `origin_kind`, `origin_ref` | What the claims factory and the admin screen read. |

`ref.assignment_role` (Platform, seeded, read-only; FKs to it are allowed by MODULE_MAPPING D3) lists the assignment roles per record kind and whether they grant scope:

| Record kind | Assignment roles (grants scope in bold) |
|---|---|
| brand | **BRAND_MANAGER**, PRODUCT_SPECIALIST |
| warehouse | **KEEPER**, **SERVICE_BASE**, HUB_MANAGER |
| manufacturer | ACCOUNT_MANAGER |
| part | PRODUCT_SPECIALIST, BUYER |
| supplier | BUYER, ACCOUNT_MANAGER |

### 1.2 Derivation rules

`Domain/EffectiveRightsCalculator` (pure; inputs: employee status, position template, projection rows; output: rights with origin):

| Right | Derived from | Origin shown on the admin screen |
|---|---|---|
| Role R | R in the role template of the employee's position | "Role BRAND_MANAGER — from position *Brand manager*" |
| Brand scope B | a BRAND_MANAGER assignment on brand B, **and** the employee holds the BRAND_MANAGER role | "Brand CLAAS — from assignment *Brand manager of CLAAS*"; an assignment without the role is listed as "no effect: the position has no BRAND_MANAGER role" |
| Hub access W | a KEEPER or SERVICE_BASE assignment on warehouse W | "Hub KLP — from assignment *Keeper of KLP*" |
| Nothing | employee archived or anonymised, or account locked | "Account inactive: employee left on 2026-11-30" |

**Claims** keep their types (`role`, `ss:brand`, `ss:warehouse`); `ss:warehouse` may now repeat. The internal token forwards the same claims (ADR 0016 table amended). `/bff/me` returns `HomeWarehouseIds`. **Session context:** `app.warehouse_ids` (sorted, comma-joined); `util.current_warehouse_ids()`; `util.require_hub(p_warehouse)` raises SS302 unless the session has `ADMINISTRATOR` or the warehouse is in the list. `inventory.dispatch_transfer`, `receive_transfer`, the stock adjustment and the new goods-receipt function use it (new migrations, `CREATE OR REPLACE`). The C# side has one `HubAccess` check with the same rule; the parity test covers it. **Hub access guards writes only:** stock movements, adjustments, dispatch and receipt of transfers, and goods receipt. Every read (stock, movements, transfers, service orders, purchase orders, catalogues) stays unscoped across hubs and brands, as decided in stage 3: a planner sees the whole network, and a brand manager sees every brand but approves only their own. `util.require_hub` is called only from write functions; an architecture test fails if a query handler or a read view calls it, and the golden matrix checks the reads.

**Safety rules:** the last active employee whose position grants ADMINISTRATOR cannot be archived or moved to another position, and ADMINISTRATOR cannot be removed from the last such template (409 `Identity.LastAdministrator`); an administrator cannot archive themselves (kept from stage 3).

### 1.3 Assignments reach Identity

- Assignments are edited on the record's page in the owning module (section 3.7). When a rights-bearing assignment of a brand or warehouse changes, Inventory writes **`ResponsibilitiesChanged`** (record kind, record id, the full set of rights-bearing assignments of that record, acting user) to its outbox in the same transaction.
- Identity's consumer `identity.apply-responsibilities` replaces the projection rows of that record when the event is newer than the stored `source_occurred_at` (state transfer: idempotent and order-safe), and rotates the stamps of every user whose rights changed (old ∪ new employees).
- `inventory.responsibility-publish` (a `--job`, like `part-catalog-publish`) republishes every record's set: initial fill and repair after an incident.
- Why not keep the assignments in Identity: "keeper of KLP" is a fact about the warehouse as much as about the person, and the warehouse page is where a dealer edits it (Odoo and SAP keep responsible persons on the object). Keeping them with the record gives one editable source per fact, real FKs to the record and one pattern for all five kinds; the cost is event latency on rights changes (milliseconds over RabbitMQ, one dispatcher cycle in the single host), which is below the 30-second session check and is tested.

### 1.4 Refresh and revocation

| Change | Effect |
|---|---|
| Employee's position changed, template changed, assignment added or removed | Stamp rotated in the same transaction (template: every holder); the next session check (≤ 30 s) rebuilds the claims or ends the session. |
| Employee archived (left) or anonymised | Stamp rotated; sign-in refused at once (`ActiveUserConfirmation` checks the employee); open sessions end at the next check. |
| Account locked by an administrator | As today. |

`BffDefaults.SessionCheckInterval` becomes the setting `Bff:SessionCheckInterval` (default 30 s; one indexed query per active session per interval, through `ValidateSessionAsync`). Tests move a `FakeTimeProvider`.

**Deliberate trade-off (recorded in ADR 0026):** sign-in for a deactivated employee is blocked immediately, but an open session keeps its old rights for at most 30 seconds (plus event delivery for assignment changes). Checking on every request would add a database or HTTP call to every proxied request; 30 seconds is the accepted window (product owner, 27 November 2026).

### 1.5 Admin screens and API

- `/admin/positions`: catalogue (section 2) with the role-template editor; `/admin/employees` and `/admin/employees/{id}`: catalogue, account panel (create account: user name and an initial password the user must change; lock, unlock), the employee's rights-bearing assignments (read from the projection, with links to the records).
- `/admin/users`: accounts with their **effective rights and origin**, read-only. No role or brand checkbox remains anywhere.
- API under `/api/v1/identity`: `positions`, `employees` (generic catalogue endpoints), `POST employees/{id}/account`, `GET users` (effective rights), `POST users/{id}/lock|unlock`, `GET employees/{id}/rights`. `PUT users/{id}/access` and `POST users` are removed. Other modules validate and display employees from their own copy, fed by `EmployeeDirectoryChanged` (ADR 0029 amendment 2, PR 7j1c; first planned as a synchronous `IEmployeeDirectory`).

### 1.6 Migration of the existing data

In three steps so that nothing is destructive until the derived rights are proven equal:

1. **7c (Identity migration, module-local):** one employee per existing user (name, e-mail, phone copied; number `E0001`…); one position per distinct role set (BRAND_MANAGER → *Brand manager*; BRAND_MANAGER + SPONSOR → *Commercial director*; …), template = that set; `employee_id` filled and made `NOT NULL`. Roles are now derived; `iam.user_role` stays as a read-only shadow.
2. **7d (Reporting migration, one-time copy):** `iam.user_brand` → `catalog.brand_responsible` (BRAND_MANAGER) and `app_user.home_warehouse_id` → `inventory.warehouse_responsible` (KEEPER for keepers, SERVICE_BASE for others), then the projection is filled. The Reporting context is the one context allowed to read every schema and already carries the transitional cross-module script; this copy is the only cross-module data step of the stage, runs once before any production database exists (stage 10) and is recorded in ADR 0026 as the only exception, with the reason it goes through Reporting: the migrator applies Reporting last, after Identity and Inventory have created both sides, and Reporting is the one context already allowed to read every schema, so no module migration has to read another module's schema. The copy is **idempotent** (`INSERT … ON CONFLICT DO NOTHING`, skipped when the legacy objects are gone) and covered by `AccessMigrationTests`, which also runs it twice.
3. **7e (Identity migration):** after the drift view `iam.v_access_drift` (legacy vs derived rights) is empty on T001 in CI, `iam.user_role`, `iam.user_brand`, `app_user.home_warehouse_id` and the moved personal-data columns are dropped. The migration refuses to run if legacy rows were never copied (a local database that skips 7d must be reset, README).

**Superseded, marked in place (not rewritten):** STAGE_3_PLAN 3.x on role and brand administration; ADR 0016's claim table (`ss:warehouse` single); MODULE_MAPPING 2.2 (`iam.app_user.home_warehouse_id`) and 3.6 (`app.home_warehouse_id`); DATABASE_DESIGN 8.3 and 8.5 (employee data instead of user data). ADR 0026 lists each.

### 1.7 Tests

| What | Tests |
|---|---|
| Rights derivation | `EffectiveRightsCalculatorTests` (unit): every rule and origin of 1.2, brand assignment without the role, archived employee, empty template, several hubs. |
| Golden access matrix | `AccessMatrixTests` (integration, written first in 7c from `main`): for each T001 user, roles, brands, hubs and the allow/deny result of every policy, of the SS302 hub check for writes, and of the reads across every hub and brand (which must stay allowed for every role that has them today); asserted unchanged after 7c, 7d and 7e, except the listed intended difference (keeper without a hub). |
| Revocation | position change, template change, assignment removed (through the event), employee archived: the session is rebuilt or ended at the next check; sign-in refused at once; `FakeTimeProvider`. |
| Policy/SQL parity | `PolicySqlPermissionParityTests` extended with `util.require_hub` and the new functions; `AppPoliciesTests` for the new policies. |
| No direct editing path | Architecture test: no endpoint in any module writes `position_role`, the projection or account rights except the listed handlers; reflection test: no route under `/identity/users` accepts roles, brands or warehouses; SQL test (T03): `app_write` and `app_admin` cannot write `iam.employee_responsibility` except through the consumer's function; the removed endpoint returns 404. |
| Migration | `AccessMigrationTests`: a database built to the last stage 6 migration with T001 loaded, migrated to the end of 7e, gives the same golden matrix. |
| Events | `ResponsibilitiesChanged` contract test; redelivery and out-of-order delivery are no-ops; topology test: an assignment change in the Inventory service reaches the Identity service over RabbitMQ. |

### 1.8 Permissions, roles as data and guardrails (ADR 0028)

Added at the product owner's second checkpoint (27 November 2026). It follows the model of ASP.NET Core permission-based authorization, ABP and Odoo: permissions are fixed in code, roles are data, and data scope stays as it is. PRs 7x1–7x4, placed right after 7f2. That is before the first procurement catalogue (7k), as asked, and early enough that 7g–7j are built on permissions directly instead of being rewritten.

**Layer 1: permissions in code (the only fixed part).**
- `SmartSpare.ApiContracts.Authorization.Permissions`: a stable catalogue named `<Module>.<Resource>.<Action>`.
  - Actions: `View`, `Create`, `Edit`, `Archive`, plus special ones (`Approve`, `Cancel`, `Dispatch`, `Receive`, `Adjust`, `Import`, `Export`, `ManageAssignments`, `Decide`).
  - Every catalogue and document gets its own set; `ManageCatalog` and the other role policies of section 6 are replaced.
  - Each permission has a module, a group and a description for the UI.
- `iam.permission` mirrors the catalogue (seeded by migration; a test fails if code and table differ). Adding a permission means adding a constant and a seed row in a new migration.
- **API:** `.RequirePermission(Permissions.Inventory.Transfer.Approve)` through a `PermissionPolicyProvider`, which builds the policy `perm:<name>` on demand. No endpoint names a role.
- **SQL:** `util.require_permission('<name>')` reads `app.user_permissions`, which the `SessionContextInterceptor` sets beside `app.user_id`. It raises SS301 like `util.require_role`, which it replaces in all 12 scripts (about 25 calls), by new scripts that redefine the functions. Applied scripts stay untouched (#152).
- **Parity:** `PolicySqlPermissionParityTests` checks that every endpoint fronting a SQL function requires exactly the permission the function checks.

**Layer 2: roles are data.**
- `iam.role` gains `name`, `description`, `is_locked`, archiving and `xmin`; `iam.role_permission (role_id, permission)` holds the bundle.
- Positions keep their role template (`iam.position_role`, one or more roles). Effective permissions are the union of the roles of the employee's position: additive only, no deny rules.
- Administrators edit roles in the UI.
- **Seeded default roles reproduce today's rights exactly.** The six current roles keep their codes, and each gets the permissions of the policies section 6 gives it today.
- **Golden matrix:** the endpoint probes, roles, brands and hubs stay identical. The policy rows become permission rows (policies no longer exist); this is the one intended difference, listed in the test.
- **Transport:**
  - The cookie keeps id, name, stamp and role codes. The BFF adds the permissions per request from a server-side role → permissions map, cached and refreshed at the 30-second session check. Permissions never go into the cookie.
  - The 2-minute internal token to the services carries the permissions; a test measures its size against a budget of 8 KB (the platform limits are far above that). The size goes into ADR 0028.
  - The web client gets its permissions from `/bff/user`.

**Layer 3: data scope stays.** Brand and hub assignments limit writes (ADR 0026), unchanged.

**Guardrails.**
- **Separation of duties:** a short declarative list in code (`DutyConflicts`) of permission pairs no role and no position (the union of its roles) may hold together.
  - First pair: `Procurement.PurchaseOrder.Create` + `Procurement.Supplier.Edit`.
  - Saving a role or a position template that breaks a pair gives 409 `Organisation.DutyConflict` with the pair.
  - Self-approval stays forbidden (four-eyes, 5.1).
- **No self-granting:** this is the second rule asked for ("`Organisation.Role.Edit` + being able to grant yourself rights"). It is a rule rather than a pair, because rights flow from position to role. A user may not:
  - change a role they hold;
  - change the template of their own position;
  - change their own employee's position.

  Each refusal is 403 SS301. Interpretation to confirm, see 14.2.
- **Locks:**
  - the built-in Administrator role is locked: it cannot be edited, archived or deleted;
  - the last active administrator keeps the role (ADR 0026, kept);
  - nobody changes their own roles or position (above).
- **Audit and refresh:** every change to a role, its permissions or a position template is audited by the trigger. It rotates the security stamp of every account that holds the role or position, so sessions take the new rights within 30 seconds.
- **Effective rights screen:** each permission is shown with its origin, permission ← role ← position; scope ← assignment.

**Mapping: old policy → new permissions (PR 7x1).** The default roles hold exactly these. The golden matrix kept its endpoint probes, roles, brands and hubs identical; only its rows changed, from policies to permissions.

| Old policy | Roles | New permission(s) |
|---|---|---|
| `Administration` | ADMINISTRATOR | `Organisation.Employee.View/Create/Edit/Archive/Anonymise`, `Organisation.Position.View/Create/Edit/Archive`, `Organisation.Account.View/Create/Edit`, `Organisation.Role.View/Edit`, `Inventory.Brand.ManageAssignments`, `Inventory.Warehouse.ManageAssignments` |
| `PlanInventory` | BRAND_MANAGER, INVENTORY_PLANNER | `Inventory.Stock.EditLevels`, `Inventory.Demand.Flag`, `Inventory.Transfer.Create`, `Procurement.PurchaseOrder.Create` |
| `ApproveTransfer` | BRAND_MANAGER, INVENTORY_PLANNER | `Inventory.Transfer.Approve` |
| `CancelTransfer` | BRAND_MANAGER, INVENTORY_PLANNER, ADMINISTRATOR | `Inventory.Transfer.Cancel` |
| `MoveStock` | WAREHOUSE_KEEPER, ADMINISTRATOR | `Inventory.Stock.Adjust`, `Inventory.Transfer.Dispatch`, `Inventory.Transfer.Receive`, `Procurement.PurchaseOrder.Receive` |
| `RecordServiceWork` | SERVICE_ENGINEER, ADMINISTRATOR | `Fleet.EngineHours.Record`, `Fleet.ServiceOrder.Start`, `Fleet.ServiceOrder.Complete` |
| `ManageServiceOrders` | SERVICE_ENGINEER, BRAND_MANAGER, ADMINISTRATOR | `Fleet.ServiceOrder.Create`, `Fleet.ServiceOrder.Edit`, `Fleet.ServiceOrder.Cancel` |
| `ApprovePurchaseOrder` | BRAND_MANAGER, SPONSOR | `Procurement.PurchaseOrder.Approve` |
| `CancelPurchaseOrder` | BRAND_MANAGER, SPONSOR, ADMINISTRATOR | `Procurement.PurchaseOrder.Cancel` |
| `DecideRecommendation` | BRAND_MANAGER, INVENTORY_PLANNER | `Forecasting.Recommendation.Decide` |
| `ReadAudit` | SPONSOR, ADMINISTRATOR | `Audit.Log.View` |
| `ImportData` | ADMINISTRATOR, INVENTORY_PLANNER | `Inventory.Import.View`, `Inventory.Import.Run` |
| `ManageCatalog` | INVENTORY_PLANNER, ADMINISTRATOR | `Inventory.AdjustmentReason.Create/Edit/Archive` |
| `ReadInventory` | all six | `Inventory.Part.View`, `Inventory.Brand.View`, `Inventory.Warehouse.View`, `Inventory.Stock.View`, `Inventory.Transfer.View`, `Inventory.AdjustmentReason.View` |
| `ReadFleet` | all six | `Fleet.Machine.View`, `Fleet.ServiceOrder.View` |
| *(hub rule: ADMINISTRATOR unrestricted)* | ADMINISTRATOR | `Organisation.Scope.AllHubs` |
| *(brand scope: unscoped roles per action)* | INVENTORY_PLANNER (approve and cancel transfer, decide), ADMINISTRATOR (cancel transfer and purchase order), SPONSOR (approve and cancel purchase order) | `Inventory.Transfer.ApproveAnyBrand`, `Inventory.Transfer.CancelAnyBrand`, `Forecasting.Recommendation.DecideAnyBrand`, `Procurement.PurchaseOrder.ApproveAnyBrand`, `Procurement.PurchaseOrder.CancelAnyBrand` |

**Not in scope (deliberately; listed in ADR 0028 as considered and rejected):** role inheritance, field-level permissions, deny rules, time-limited grants, external policy engines (OPA, Cedar).

---

## 2. Generic master-data mechanism (ADR 0025)

### 2.1 Record shape and database conventions

Every catalogue row has `code` (business key, format per catalogue, unique; immutable after creation except by an administrator, because codes are what CSV files and other systems use), `name`, `is_archived`, `archived_at`, `archived_by`, `created_at`, `updated_at`, `xmin` as the concurrency token, and `trg_audit`. Existing columns are reused where they exist (`is_active` becomes `NOT is_archived` through a rename migration, so there is one meaning). `MasterDataConfiguration<T>` (Fluent helper) declares the unique code, the trigram GIN indexes on `code` and `name` (and `oem_part_number` for parts) and the archive columns. Real FKs inside a module everywhere; one table per catalogue and per assignment kind; no polymorphic tables.

### 2.2 API shape (identical for every catalogue)

| Method and path | Purpose |
|---|---|
| `GET /{catalog}?search&archived=false&<filters>&sort&page&pageSize` | Search by code, name (and OEM number for parts) with `ILIKE` on the trigram indexes; filters per catalogue; `PagedResponse<T>`. |
| `GET /{catalog}/{id}` | Detail with `ETag: "<xmin>"`. |
| `GET /{catalog}/lookup?search&limit=20` | Active entries only, for autocomplete (code, name, a short description). |
| `POST /{catalog}` | Create; `201 Created` with `Location`. |
| `PUT /{catalog}/{id}` | Update with `If-Match` (missing: 400 `Catalog.VersionRequired`; stale: 409 `Database.ConcurrencyConflict`). |
| `POST /{catalog}/{id}/archive`, `/restore` | With `If-Match`; archive runs the guard (2.4). |
| `GET /{catalog}/{id}/history?page` | Change history (2.5). |
| `GET /{catalog}/csv/template`, `GET /{catalog}/csv?<filters>` | Template (header + one commented example row) and export (UTF-8 with BOM, `;` for spreadsheet compatibility, archived rows only on request). |
| `POST /{catalog}/csv?dryRun=true` | Import (2.6). |
| `GET/PUT /{catalog}/{id}/responsibles` | Only for the five kinds of 3.7. |

`MapCatalog<TRecord, TDto, TWrite>(group, CatalogDescriptor)` builds these endpoints with OpenAPI summaries, descriptions, parameter descriptions, response types and examples (ADR 0019 rule); a catalogue supplies its query, its validator, its archive guard and its CSV column map. The `Versions` helper of the stock-levels screen moves to BuildingBlocks.

### 2.3 Write path

Commands go through the catalogue's aggregate and EF (ADR 0013) with the transaction decorator; events go to the outbox in the same `SaveChanges`. Validators live in ApiContracts and run on the form and the server. Expected errors are `Result` errors mapped to ProblemDetails with `code` and `traceId`.

### 2.4 Archive and guards

| Code | Meaning | HTTP |
|---|---|---|
| **SS500** `Catalog.Archived` | a document or catalogue write references an archived record | 422 |
| **SS501** `Catalog.ArchiveBlocked` | the guard refused; `reasons` lists what blocks (e.g. "on hand 12 at KLP", "3 open transfers") | 409 |
| **SS502** `Catalog.AnalogueRule` | self-link, duplicate pair, second successor or cycle | 422 |
| **SS403** `Procurement.CurrencyMismatch` | part-supplier price currency differs from the purchase order | 422 |

Guards are C# (reading the module's own data and, for warehouses, `IFleetQueries` on the user's request) and, where the rule protects stock, SQL too. Restore re-checks uniqueness. `DatabaseErrorMapper` maps the SQL codes to the same errors.

### 2.5 History

`audit.record_history(p_table text, p_record_id text, p_page int, p_page_size int)` returns time, action, user id, changed columns and old/new values for one record (only tables on an allow-list; the trigger already omits personal-data columns). Granted to `app_read`. The endpoint resolves user names through `IActorNames`, over the module's employee copy since 7j1c (ADR 0029 amendment 2). The panel shows "who, what, when" in plain words ("Rasa K. changed lead time 14 → 21 days").

### 2.6 CSV

- **One parser** (`CsvImportFile` moves to BuildingBlocks): UTF-8 with or without BOM, `,` or `;` from the header, RFC 4180 quoting, header = the catalogue's columns in any order, ≤ 10 MB and 50,000 rows, rate limit as imports today.
- **Rows → upserts by code:** references by code (brand `CLAAS`, unit `PCS`); the API validator per row; a code twice in the file is a `DUPLICATE` error on the later rows (as `validate_part_catalog` does); an archived code is an error (import never archives or restores); unchanged rows are counted, not written.
- **Gate:** errors / rows > 5 % → nothing is written (the rule of `staging.process_batch`).
- **Dry run = the real import rolled back:** the handler runs the whole import in the transaction and rolls back when `dryRun=true`, returning created, updated, unchanged and the errors (row, column, code, message). The preview therefore uses exactly the code that will commit.
- **Parts and demand history** keep the bulk SQL pipeline (`raw` → `staging` → `process_batch`, the import monitor, file deduplication); they gain the dry run (same rollback), the template, the export and the manufacturer column. The API and the screen are the same as for every catalogue.

### 2.7 Web components

`Features/MasterData/`: `CatalogPage<T>` (search as you type on the registered `TimeProvider`, filters slot, archived toggle, paging; cards below `sm`, grid above), `CatalogEditor<T>` (dialog on desktop, full page on phones; ApiContracts validators; a 409 reloads and says what changed), `ArchiveAction` (confirmation, SS501 reasons as a list), `HistoryPanel`, `CsvPanel` (template, export, import with the dry-run preview table, then "Apply"), `CatalogAutocomplete<T>` (lookup endpoint, active only, keyboard and screen-reader support), `ResponsiblesPanel`. Strings through `IStringLocalizer`; touch targets ≥ 44 px; status never by colour alone; errors as plain sentences with "Reference: <traceId>".

---

## 3. Catalogues

Every catalogue below uses section 2; the columns listed are additions or rules beyond the shared shape.

### 3.1 Inventory

| Catalogue | Table | Code / name | Rules, archive guard | Events | Policy (write) |
|---|---|---|---|---|---|
| Brands | `catalog.brand` (moved from `ref.brand`, C1) | `CLAAS` / "CLAAS" | `country_code`; guard: active parts of the brand | `BrandCatalogChanged` (Fleet snapshot) | `ManageCatalog` |
| Manufacturers | `catalog.manufacturer` (new) | `MANN` / "MANN+HUMMEL" | `country_code`, `website`; guard: active parts | — | `ManageCatalog` |
| Parts | `catalog.part` (+ `manufacturer_id` FK, nullable) | OEM number (unique per brand) / description | brand, manufacturer, category and unit (`ref`), weight, unit cost, condition-based; guard: on hand or reserved > 0 anywhere, open transfer lines, open kit holds, open expected receipts | `PartCatalogChanged` on **every** write (`PartCatalogPublication`) | `ManageCatalog` |
| Part analogues | `catalog.part_analogue` (reworked, 3.3) | — (a link) | 3.3 | — | `ManageCatalog` |
| Warehouses | `inventory.warehouse` (+ `updated_at`) | `KLP` / "Klaipėda hub" | code fixed for everyone (14.3 item 9); city, address, coordinates, central hub (single, partial unique); guard: stock, open transfers, open expected receipts, kit holds, active responsibles, and open service orders or machines based there (from `inventory.fleet_hub_reference`, ADR 0029) | `WarehouseCatalogChanged` (Fleet and Identity copies, ADR 0029) | `Inventory.Warehouse.Create/Edit/Archive` |
| Transport routes | `inventory.warehouse_route` (child of a warehouse) | from → to | distance, transit hours, cost; edited on the warehouse page; CSV by code pair; not archived or changed while an open transfer runs between the same pair in its direction | — | `Inventory.Warehouse.Edit` |
| Adjustment reasons | `inventory.adjustment_reason` (new) | `DAMAGED` / "Damaged in storage" | `direction` (in, out, both), `requires_note`; `stock_movement.adjustment_reason_id` FK, required for `ADJUSTMENT_IN/OUT` (CHECK `NOT VALID`, so the immutable ledger history keeps its notes); guard: none (archived reasons stay on history) | — | `ManageCatalog` |

Stock adjustments (`POST /stock-adjustments`) require a reason code of the right direction; the note is required only when the reason says so.

### 3.2 Brand move (C1)

One Inventory migration moves the table (`ALTER TABLE ref.brand SET SCHEMA catalog`, ids and FKs kept; adds the master-data columns and the audit trigger) and the Platform model drops the entity without SQL. Fleet's FK `machine_model → brand` is dropped (now cross-module) and Fleet gets `fleet.brand_snapshot` from `BrandCatalogChanged` (and `brand-catalog-publish` for the initial fill). PL/pgSQL that names `ref.brand` (`staging.validate_part_catalog` and the forecasting and reporting objects) is replaced through new scripts; views follow the table automatically. The 7h PR lists every object it touches; the schema diff allow-list records the move.

### 3.3 Part analogues (C2, ADR 0027)

| Column | Meaning |
|---|---|
| `id`, `part_id`, `analogue_part_id` | both FKs to `catalog.part` |
| `link_type` | enum `catalog.analogue_link_type`: `interchangeable` \| `supersedes` |
| `scaling_factor` | units of the analogue per unit of the part (US15), 0 < f ≤ 10 |
| `valid_from`, `note`, audit columns | — |

- **INTERCHANGEABLE** is symmetric and stored once with `part_id < analogue_part_id` (CHECK).
- **SUPERSEDES**: `part_id` (new) replaces `analogue_part_id` (old) — the direction of today's comment ("new SKU → predecessor"); the existing T001 row becomes a supersession.
- **No self-link** (CHECK), **one link per unordered pair** whatever its type (unique index on `least`, `greatest`), **at most one successor** per part (partial unique index on `analogue_part_id` where `supersedes`), **no cycles** in the supersession graph (`BEFORE INSERT OR UPDATE` trigger with a recursive check, serialised by `pg_advisory_xact_lock` on the table so that two concurrent inserts cannot close a cycle). Violations raise SS502. The C# `AnalogueRules` checks the same first for readable messages.
- Views for stage 8: `catalog.v_part_analogue_group(part_id, group_id)` (connected components of the interchangeable links; `group_id` = the smallest part id) and `catalog.v_part_successor(part_id, current_part_id, chain_length)`.
- Screen: the part page's "Analogues" tab (add by autocomplete, type, factor; the group and the supersession chain shown).

### 3.4 Procurement

| Catalogue | Table | Rules, archive guard | Policy |
|---|---|---|---|
| Suppliers | `procurement.supplier` (existing; + audit trigger, archive) | code / name, country, order e-mail (a shared mailbox), default lead time, currency; guard: open purchase orders | `ManageSuppliers` |
| Part suppliers | `procurement.supplier_part` (existing) + `currency_code`; prices in `procurement.supplier_price` (existing, `daterange` with the EXCLUDE constraint) | several suppliers per part; supplier part number, MOQ, pack size (MOQ a multiple), lead time days, **at most one primary** (`is_preferred`, partial unique index; shown as "primary"); a new price takes a **valid-from date** and closes the open period the day before (`procurement.set_supplier_price`); archive instead of delete; edited on the part's "Suppliers" tab and on the supplier page; CSV by supplier code + part (brand, OEM number) | `ManageSuppliers` |

`procurement.part_snapshot` (from `PartCatalogChanged`, like Fleet's) validates parts and gives the brand for the brand scope. `Procurement.Contracts.ISupplierQueries`: `GetLeadTimes(partIds)` (primary supplier's lead time, else the supplier default, else none) and `GetPrimarySuppliers(partIds)`, set-based, for stage 8.

### 3.5 Fleet

| Catalogue | Table | Rules, archive guard | Policy |
|---|---|---|---|
| Customers | `fleet.customer` (+ `name`, `kind` company \| individual, archive, audit with `name` excluded) | code `CUST-NNNNNN` / name; many farmers are private persons, so the name is personal data: masked for roles without access, removed by the new `fleet.anonymise_customer` (decided, section 14, Q2); guard: active machines | `ManageFleetData` |
| Machine models | `fleet.machine_model` (+ `code`, archive) | `CL-LEX-8900` / "Lexion 8900"; brand (snapshot), machine type (`ref`); guard: active machines, active service works | `ManageFleetData` |
| Machines | `fleet.machine` (existing) | code = VIN / name = model and year; model, customer, operating condition, home hub (Fleet's warehouse copy, ADR 0029), year, commissioning date; engine hours are never edited here (readings only); archive = out of service; guard: open service orders | `ManageFleetData` |
| Service works | `fleet.service_work` (new), `fleet.service_work_part` (new) | operation code (`^[A-Z0-9-]{2,20}$`) / name, norm hours (0 < h ≤ 999.99), applicable model or brand (none = any), standard kit (part from the snapshot, quantity > 0, active parts only); guard: active maintenance plans using it | `ManageFleetData` |

### 3.6 Identity / organisation

Positions and employees: section 1. Both use the generic mechanism (CSV included; employee CSV never contains account data).

### 3.7 Responsible-employee assignments (shared pattern)

One table per record kind, each with a real FK to its record and to `ref.assignment_role`: `catalog.brand_responsible`, `catalog.manufacturer_responsible`, `catalog.part_responsible`, `inventory.warehouse_responsible`, `procurement.supplier_responsible`. Columns: `id`, record FK, `employee_id uuid` (plain: the employee is another module's; validated through `IEmployeeDirectory`), `assignment_role`, `valid_from`, `note`, audit columns; unique (record, employee, role). BuildingBlocks supplies the entity base, the Fluent helper, the `GET/PUT /{catalog}/{id}/responsibles` endpoints and the `ResponsiblesPanel`; a module supplies only the record type. Several employees per record, several roles per employee. Rights-bearing roles (1.1) need `Administration`; the others the catalogue's write policy. Archived employees stay listed as "left".

---

## 4. Documents use the catalogues

### 4.1 Pickers and the active-entry rule

Every document field that references a catalogue uses `CatalogAutocomplete` (active entries only). The server refuses archived references with SS500 in the handler, and the SQL guards that already validate a reference check it too. Documents in scope:

| Document | References |
|---|---|
| Transfer order | part, from and to warehouse (route must exist) |
| Stock adjustment | part, warehouse, adjustment reason |
| Service order | machine, service works, parts (snapshot `is_active`) |
| Purchase order | supplier, warehouse, part supplier (active, of that supplier) |
| Goods receipt | supplier, warehouse, open PO lines (part shown from the line) |

### 4.2 Goods receipt picks part, supplier and warehouse

The receipt form starts from the supplier and the warehouse (the keeper's hubs first), lists the open lines of that supplier's approved POs for that warehouse, and lets the keeper pick parts by autocomplete among them; the quantity defaults to the open quantity.

### 4.3 Fleet: exactly what changes

1. `fleet.maintenance_plan_work` (new): plan ↔ service work.
2. `fleet.maintenance_plan_part` **becomes a view** with the same name and columns, summing the kits of the plan's works. Data migration: every existing plan kit becomes one service work ("<plan name>", norm hours from T001), linked to its plan; then the table is replaced by the view. `fleet.create_service_order_draft` reads it unchanged; the `MaintenancePlan` aggregate maps the kit read-only.
3. `fleet.service_order_work` (new): the works of an order with their norm hours at drafting time. `create_service_order_draft` also inserts the plan's works (new script, `CREATE OR REPLACE`).
4. `POST /service-orders` for a repair accepts `serviceWorkIds`; the lines are the sum of their kits unless lines are given; lines stay editable (6i).
5. Order list and detail, and the plans endpoint, gain works and total norm hours (additive fields).
6. Plans stay OEM reference data maintained by migrations and T001 (6b decision); a changed service-work kit applies to the next drafts, never to existing orders.

Unchanged: readings, the due calculator and its parity test, `ServiceOrderDrafted` and the whole kit-reservation flow, the expiry job, the screens of 6j–6k except the works shown on the order.

---

## 5. Procurement core

### 5.1 Purchase orders (P1)

`Domain/`: `PurchaseOrder` (aggregate; states of `trg_po_status_guard`: draft → pending_approval → approved → exported → partially_received → received; draft, pending_approval, approved, exported → cancelled; pending_approval → draft), `PurchaseOrderLine`, `Supplier`, `SupplierPart` with its prices, `GoodsReceipt`, `ProcurementErrors`. The SQL functions stay the invariant guards (STAGE_5_PLAN I2): the handler asks the aggregate first, then calls the function in the same transaction. `PersistenceModel.cs` is deleted.

| Command | Written by | Policy |
|---|---|---|
| Create draft (supplier, warehouse, urgent with reason — US16) | EF | `PlanInventory` |
| Replace lines (part supplier of the PO's supplier; price valid on the order date unless overridden with a reason; MOQ and pack size with the nearest valid quantity in the message — SS400/SS401/SS402/SS403) | EF; `trg_po_line_validate` guards | `PlanInventory` |
| Submit | `procurement.submit_purchase_order`: sets `approval_required` from the threshold of the order's currency at that moment (total > `procurement.approval_threshold.amount`; no threshold means approval, 14.12); an order at or below the threshold is released at once (→ approved, expected arrival set), as in an ERP release strategy. A release is not an approval (14.12 item 8): `approved_by` stays NULL, and `released_by`, `released_at` and `release_kind = AUTO_BELOW_THRESHOLD` record it | `PlanInventory` |
| Approve | `procurement.approve_purchase_order` (orders with `approval_required` only): **approver ≠ author** (CHECK `ck_purchase_order_four_eyes`: `approved_by IS NULL OR approved_by <> created_by`, and SS301; 14.12 items 4 and 8), sets `released_by` = `approved_by`, `released_at` and `release_kind = APPROVED`, brand scope for brand managers (all line brands from the part snapshot), expected arrival = approval date + the longest lead time of the lines | `ApprovePurchaseOrder` |
| Return to draft (with a reason) | EF (status guard) | `ApprovePurchaseOrder` |
| Export (sent to the supplier; CSV of the lines for the supplier) | `procurement.export_purchase_order` | `PlanInventory` |
| Cancel (reason; refused once anything was received) | `procurement.cancel_purchase_order` | `CancelPurchaseOrder` |

`allowedActions` per order for the current user (four-eyes included: the author never sees "Approve").

**Approval threshold (Q1; superseded by 14.12: one threshold per currency, `procurement.approval_threshold`, no FX, a currency without a threshold always requires approval).** `procurement.approval_policy` (one row: `threshold_amount numeric(14,2)`, `currency_code`, audited) holds the setting, default **€5,000** (the current constant). It lives in the database because the SQL guard must enforce the same value as the handler. `GET/PUT /api/v1/procurement/settings/approval` (`Administration`, If-Match). `purchase_order.approval_required` is stored at submission, so a later change of the threshold never changes the rule for an order already submitted. The constant `5000` disappears from the CHECK, `approve_purchase_order` and `v_purchase_order_overview` (new scripts, #152). `procurement.v_purchase_order_overview` becomes module-local and returns ids (X14); codes and names are resolved in C#.

### 5.2 Goods receipt (P2, X12)

`procurement.goods_receipt` (number `GR-YYYY-NNNNNN` from `util.trg_assign_document_number('GR')`, supplier, warehouse, delivery note number, received at, posted by) and `procurement.goods_receipt_line` (PO line FK, quantity > 0). `procurement.post_goods_receipt(p_receipt)` (`SECURITY DEFINER`, roles of `MoveStock`, `util.require_hub(warehouse)`): locks the PO lines in id order, refuses more than the open quantity (CHECK), updates `received_qty` and the PO status. The handler writes **`GoodsReceiptPosted`** in the same transaction. The transitional `procurement.receive_purchase_order_line` is dropped.

### 5.3 Events and Inventory's copies (X13)

| Publisher | Event | Payload | Consumer |
|---|---|---|---|
| Procurement | `PurchaseOrderApproved` | PO id, number, supplier id, warehouse id, expected date, lines (line id, part id, open quantity), actor | Inventory: `inventory.expected_receipt` rows |
| Procurement | `PurchaseOrderCancelled` | PO id, line ids, reason, actor | Inventory: remove the rows |
| Procurement | `GoodsReceiptPosted` | receipt id, number, warehouse id, PO id, lines (receipt line id, PO line id, part id, quantity, unit cost), actor | Inventory: `inventory.post_goods_receipt` posts `RECEIPT_PO` (lineage `purchase_order_line_id`, idempotent per receipt line), lowers the expected receipt |
| Inventory | `ResponsibilitiesChanged`, `BrandCatalogChanged`, `PartCatalogChanged` | sections 1.3, 3.2, 3.1 | Identity; Fleet; Fleet and Procurement |

All carry the acting user (`IActedByUser`, ADR 0024); consumers check at most `util.require_app_user`. A receipt never fails in Inventory (stock only grows). `inventory.fn_in_transit_qty`, `v_in_transit` and `v_stock_overview` move from the Reporting transitional script into Inventory SQL reading `expected_receipt` (new scripts and migrations, never edits of applied ones, #152). The T02 receipt assertions move to C# integration tests; T001 posts its receipts through the functions as the consumers would. Two new consumer queues per direction, within the CloudAMQP budget (ADR 0017 §5). The topology test gains `GoodsReceiptPosted` over RabbitMQ.

### 5.4 Screens

`/procurement/orders` (status tabs, supplier and hub filters, urgent chip), `/procurement/orders/{id}` (lines with price source, MOQ hints, totals; timeline; actions from `allowedActions`; four-eyes explained in plain words when the creator looks at their own order), `/procurement/orders/new`, `/procurement/receipts` and `/procurement/receipts/new` (4.2), `/procurement/suppliers` and the supplier page (part suppliers and prices with validity). Mobile-first: the keeper receives on a phone at the dock.

---

## 6. Policies

**Superseded by permissions (1.8, PR 7x1).** The table stays as the definition of the seeded default roles: each role gets the permissions of every policy listed for it. `ManageSuppliers` is the exception (14.2).

| Policy | Roles | Fronts (SQL parity) | New? |
|---|---|---|---|
| `Administration` | ADMINISTRATOR | employees, positions, accounts, rights-bearing assignments, `iam.anonymise_employee`, the approval threshold | existing, wider |
| `ManageCatalog` | INVENTORY_PLANNER, ADMINISTRATOR | brands, manufacturers, parts, analogues, adjustment reasons, other Inventory assignments | new |
| `ManageWarehouses` | ADMINISTRATOR | warehouses, routes | new |
| `ManageSuppliers` | BRAND_MANAGER, INVENTORY_PLANNER, ADMINISTRATOR | suppliers, part suppliers, `procurement.set_supplier_price` | new |
| `ManageFleetData` | SERVICE_ENGINEER, ADMINISTRATOR | customers, machine models, machines, service works, `fleet.anonymise_customer` (ADMINISTRATOR only) | new |
| `PlanInventory` | BRAND_MANAGER, INVENTORY_PLANNER | PO create, lines, submit, export | existing |
| `ApprovePurchaseOrder` / `CancelPurchaseOrder` | as today (brand-scoped for BRAND_MANAGER) | approve, return to draft / cancel | existing |
| `MoveStock` | WAREHOUSE_KEEPER, ADMINISTRATOR, plus hub access | goods receipt, adjustments, dispatch, receive | existing |
| `ReadProcurement` | all six roles | PO, receipt, supplier reads | new |
| `ReadMasterData` | all six roles | catalogue reads and lookups (employee personal data only through `Administration`) | new |

---

## 7. Quality and security

- **GDPR:** `iam.anonymise_employee(id)` replaces `iam.anonymise_user`: overwrites the employee's personal data, ends the account (stamp, hash, lockout), keeps ids and history; refuses the acting administrator. `fleet.anonymise_customer` for individuals (Q2). Audit values exclude personal-data columns; telemetry stays free of personal data (ADR 0018).
- **Database:** every new table, view and function has grants in its module's grants script (`app_read` read, `app_write` through functions or column grants, no `DELETE` on catalogues: archive only) and a row in the stage 10 per-module role plan (MODULE_MAPPING 4.2). New SQL suite file **T05_master_data.sql** (analogue rules incl. a concurrent cycle attempt, archive guards for stock, the reason requirement, the four-eyes CHECK, the hub check, the history function's allow-list, employee anonymisation, grants); T03 extended (no direct writes to the rights projection). Schema diff allow-list entries per PR.
- **OpenAPI:** every new endpoint with summary, description, parameter descriptions, response types, examples for 200/201 and the main ProblemDetails (400, 403, 404, 409 SS300/SS501, 400 `Catalog.VersionRequired`, 422 SS400–SS403/SS500/SS502); `ApiDocumentationTests` cover them; API_DOCUMENTATION lists the error codes.
- **Screens:** mobile-first (390 px phone, 820 px tablet, desktop), plain-language errors with the Reference, keyboard operation (autocomplete, dialogs, tabs), labels and live regions for screen readers, status never by colour alone, focus moved to the first error.
- **Demo data:** "Load demo data" (T001) fills every catalogue: about 9 positions (two without roles), 20 employees (the 12 demo users and 8 without an account), brand and warehouse assignments reproducing today's rights, 10 manufacturers, 60 analogue links (interchangeable groups across brands, supersession chains up to three steps), 6 adjustment reasons, part suppliers with currency and price history, customers with names (companies and individuals), machine models with codes, 20 service works with kits (the plan kits), purchase orders in every state with goods receipts, **on both sides of the approval threshold** (released at once below it, approved by a second person above it); every demo keeper has the hub assignment matching today's home hub. The T001 guards and `mart.v_data_quality` gain checks: every catalogue non-empty, every active part has a primary supplier, analogue rules hold, every demo user's effective rights equal the README table.
- **E2E (three viewports: 1280 × 800, 820 × 1180, 390 × 844):** (A) rights — an administrator moves an employee to the brand-manager position and assigns a brand on the brand page; the user's effective rights show both with their origin; after archiving the employee the user is signed out within the check interval. (B) procurement — a planner creates a PO from part-supplier data (price and MOQ prefilled), submits it and cannot approve it; a brand manager of that brand approves; a keeper receives part of it at their hub; the stock position shows the receipt and less in transit. (C) master data — a CSV import with a dry-run preview, apply, an archive refused with reasons, a restore.
- **Coverage** by layer (STAGE_5_PLAN 7): the domain of Identity (rights calculator), Procurement (`PurchaseOrder`, `GoodsReceipt`, price selection), Inventory (`AnalogueRules`, archive guards) and Fleet (service-work kit sum) is pure and unit-tested; data access stays in `Infrastructure`. No mocks are written to raise the number. Each PR states its unit coverage.
- **Infrastructure:** no new Container App; Bicep gets the gateway's `Bff__SessionCheckInterval` and the new consumer settings; Grafana: a procurement panel (POs created, approved, received per day) on the business dashboard and an "authorization" panel (stamp rotations by cause, session checks, rejected sessions); metrics `smartspare.identity.rights_refreshed`, `smartspare.procurement.purchase_orders`, `smartspare.masterdata.imports`. No new alert rule; no new cron job (the publish jobs are manual `--job`s).

---

## 8. Stage 8 input: analogue groups and lead times

**Demand pooling across analogues.**
- **History is never rewritten.** `inventory.stock_movement` stays append-only (`trg_stock_movement_immutable`); no row is moved, re-keyed or copied to another part. Pooling happens **at forecast time**, in the query that builds the training series: a mapping view joins each movement's part to its current successor and analogue group, and the series are aggregated over that mapping. Removing a link changes the next forecast, never the ledger.
- *Supersession:* when the training series are built, the demand of a superseded part is attributed to its current successor through `v_part_successor`, multiplied by the link's scaling factor, so a new part number starts with the history of the parts it replaces (US15). Forecasts and recommendations are produced for current parts only.
- *Interchangeable groups:* intermittent demand (most spare parts, ADI > 1.32) is forecast more reliably at group level. For a group from `v_part_analogue_group`, stage 8 forecasts the pooled series (sum of the members' demand in the base unit, scaled), classifies it with `fn_classify_demand`, and splits the forecast back to the members by their share of the last 52 weeks (the stocked member gets the rest when a share is zero). The benchmark compares pooled and per-part forecasts on the holdout; pooling is used where it is better (thesis material).
- *Recommendations:* an interchangeable part in stock at the same hub covers a shortage before a transfer or a purchase is proposed.

**Lead times and the reorder point.**
- Lead time *L* of a part: the primary part-supplier's `lead_time_days`, else the supplier's default, else the recommendation is flagged "no supplier" (`ISupplierQueries.GetLeadTimes`, set-based, one call per run; replaces the transitional read of `supplier_part` in `fn_stock_position`, X15).
- Reorder point per part and hub: **ROP = d̄ · L + SS** with d̄ the forecast daily demand over the lead time and **SS = z · σ_d · √L** (z from the target service level, default 95 % → 1.65; σ_d from the forecast error on the holdout). Order quantity rounded up to the primary supplier's MOQ and pack size. The recommendation's NFR08 explanation keeps its components (base, maintenance, lead-time buffer, safety stock).
- Expected receipts (`inventory.expected_receipt`, 5.3) feed the in-transit term of the net position.

---

## 9. Documentation and diagrams

Docs are updated **in the PR that changes the behaviour** (ADRs with their implementation, API_DOCUMENTATION, FRONTEND and MODULE_MAPPING rows per PR); the last PRs only consolidate and regenerate.

| Document | Content | PR |
|---|---|---|
| ADR 0026 Employee-derived authorization | A1–A5; superseded parts of ADR 0014/0016, STAGE_3_PLAN, MODULE_MAPPING, DATABASE_DESIGN marked "superseded by ADR 0026" in place | 7c |
| ADR 0025 Generic master-data mechanism | M1–M4, C1 (amends ADR 0011 D3 for brands) | 7f |
| ADR 0027 Part analogue model | C2 and the stage 8 use | 7i |
| `docs/requirements/REQUIREMENTS.md` + `TRACEABILITY.md` | the BA use cases and user stories as recorded (UC01–UC08, US01–US18 and W01–W02, NFR01–NFR09, TR-01–TR-03, the localisation and compliance rules; 14.19), the stage 7 requirements (people and rights, master data, procurement), and a matrix requirement → code → test | 7t |
| ERD, DDL, data dictionary | regenerated from a database migrated to the end of stage 7 (`db/ddl/smartspare_schema.sql`, `DATA_DICTIONARY.md`, `docs/database/diagrams`) | 7u |
| MODULE_MAPPING, architecture and module context diagrams, event flow diagrams (Mermaid: rights, PO → receipt, catalogue events) | X12–X14 done, new tables and events, new copies | 7u |
| API_DOCUMENTATION, FRONTEND.md user flows (Mermaid) | every new endpoint and error code; flows for rights, catalogues, PO and receipt | per PR, consolidated in 7w |
| README | demo users table (user, employee, position, roles, brands, hubs; the password is the AppHost parameter `demo-user-password`, never a value) and one line: stage 7 in progress in December | 7e (table), 7w |
| CHANGELOG, BACKEND_REQUIREMENTS, ARCHITECTURE_DECISIONS §3/§13, CLAUDE.md (local, not committed) | release notes, evidence | 7w |

---

## 10. GitHub

- **Stage issue #153** with the running log comment.
- **One issue per PR** in milestone v0.7.0, created when this plan is approved (the breakdown may change in review).
- **Issues rewritten or closed** on approval: #13 rewritten to the receipt-document design (5.2, 5.3) and closed by 7q; #14 (stage 8) gets section 8; #53 (database-level brand scope) and #51 (security event log) stay `future`, with a note that rights changes are now audited on the source records.
- **#152** (migration checksums) exists, in v0.11.0. Its first part, the PR-time manifest guard, moves into this stage as **7b**, because stage 7 adds many migrations and replaces several SQL objects: an edited applied script must fail CI with a clear message, not a raw 42P07 on a developer's database. The runtime check (part 2) stays in #152.
- **Milestones moved when this plan merges:** v0.7.0 → 6 Dec, v0.8.0 → 11 Dec, v0.9.0 → 12 Dec, v0.10.0 → 14 Dec; v0.11.0 (review fixes) stays 23 Dec.

---

## 11. Schedule

| Day | PRs | State of `main` at the end of the day |
|---|---|---|
| Sat 28 Nov | 7a, 7b, 7c | plan merged; employees and positions; roles derived |
| Sun 29 Nov | 7d, 7e | all rights derived; legacy access removed |
| Mon 30 Nov | 7f, 7g | generic mechanism with adjustment reasons; CSV |
| Tue 1 Dec | 7h, 7i | brands, manufacturers, parts, analogues |
| Wed 2 Dec | 7j, 7k | warehouses, routes, suppliers, part suppliers — **expert reviews start** |
| Thu 3 Dec | 7l, 7m, 7n | Fleet master data and service works; documents use the catalogues |
| Fri 4 Dec | 7o, 7p, 7q | purchase orders, expected receipts, goods receipt |
| Sat 5 Dec | 7r, 7s, 7v | procurement screens, E2E, infrastructure |
| Sun 6 Dec | 7t, 7u, 7w | documentation, release v0.7.0 |

*Revised at the second checkpoint (27 November 2026, evening).* 7a–7f1 were merged on 27 November, a day and a half ahead of the table above. The permissions PRs go right after 7f2:

| Day | PRs | State of `main` at the end of the day |
|---|---|---|
| Sat 28 Nov | 7f2, 7x1, 7x2 | catalogue screens; endpoints and SQL check permissions |
| Sun 29 Nov | 7x3, 7x4, 7g | roles as data with guardrails and the matrix screen; CSV |
| Mon 30 Nov | 7h, 7i | brands, manufacturers, parts, analogues |
| Tue 1 Dec | 7j, 7k | warehouses, routes, suppliers, part suppliers |
| Wed 2 Dec | 7l, 7m | Fleet master data and service works — **expert reviews start** |
| Thu 3 Dec | 7n, 7o | documents use the catalogues; purchase orders |
| Fri 4 Dec | 7p, 7q, 7r | expected receipts, goods receipt, procurement screens |
| Sat 5 Dec | 7s, 7v, 7t | E2E, infrastructure, requirements |
| Sun 6 Dec | 7u, 7w | documentation, release v0.7.0 |

---

## 12. Pull requests

Effort: **S** ≈ a quarter day, **M** ≈ half a day, **L** ≈ a full day, at the pace of stage 6. Each PR: CI green (full gate), rebase-merge, 3-line log entry on #153; locally only the changed steps of `tools/check.sh`, one at a time.

| PR | Scope | Effort | Depends on | Acceptance |
|---|---|---|---|---|
| **7a** | This plan; stage issue; ARCHITECTURE_DECISIONS §13 schedule | S | — | merged; on approval: per-PR issues, issue rewrites, milestone dates |
| **7b** (#155) | #152 part 1: `db/sql/applied.sha256` manifest of every SQL resource a migration references, a test that fails with "<file> belongs to the applied migration <name>; add a new migration", the rule in CONTRIBUTING | S | 7a | an edited applied script fails CI with the message |
| **7c** (#156) | A1, A2 (roles): positions, role templates, employees, account link, `EffectiveRightsCalculator`, claims from it, the golden matrix (first), migration step 1, `/admin/positions`, `/admin/employees`, `/admin/users` read-only rights; role editing removed; `anonymise_employee`; ADR 0026 | L | 7b | golden matrix unchanged; role derivation and revocation tests; no role editing path |
| **7d** (#157) | A2 (scope), A3, A5: shared assignment pattern (entity, helper, endpoints, panel), `catalog.brand_responsible` (FK to `ref.brand` until 7h), `inventory.warehouse_responsible`, `ResponsibilitiesChanged`, Identity projection and consumer, stamp rotation, `app.warehouse_ids`, `util.require_hub`, migration step 2, publish job; topology round trip | L | 7c | golden matrix equal except the listed keeper case; event redelivery and order tests; parity incl. hub |
| **7e** (#158) | A4: 30-second session check setting; drift view must be empty; migration step 3 (drops); "no direct path" architecture and SQL tests; README demo users table | M | 7d | legacy tables gone; revocation within the interval; drift empty in CI |
| **7f** (#159) | M1–M3: record base, Fluent helper, `MapCatalog`, guards, history function and panel, `Versions` in BuildingBlocks, web components; first catalogue **adjustment reasons** + required reason on adjustments; ADR 0025 | L | 7e | generic endpoints tested once on the real catalogue; SS500/SS501; history shows who, what, when |
| **7x1** (#189) | 1.8 layer 1 and 2 read side: `Permissions` catalogue, `iam.permission`, `iam.role_permission` with the default bundles, `PermissionPolicyProvider` and `RequirePermission`, every endpoint and the web client switched from role policies to permissions, server-side permission resolution in the BFF, internal token size measured; ADR 0028 | L | 7f2 | golden matrix: probes, roles, brands, hubs identical; policy rows → permission rows; code/table parity test |
| **7x1b** | Compact permission set in the internal token: stable codes, versioned bitset, expansion on validation, pinned code list (ADR 0028) | S | 7x1 | worst case far under 8 KB; services with an older catalogue ignore unknown bits |
| **7x2** (#190) | `util.require_permission`, `app.user_permissions`, every SQL function switched (new scripts), `PolicySqlPermissionParityTests`, T03 | M | 7x1 | parity test; SQL suite green; no `util.require_role` call left outside the frozen scripts |
| **7x3** (#191), split into 7x3a and 7x3b | Roles as data: role API (create, edit permissions, archive; Administrator locked), `DutyConflicts` (409 with the pair), no self-granting (SS301), stamp rotation on role and template changes, audit | M | 7x2 | SoD, lock, self-grant and refresh tests (fake clock); matrix unchanged |
| **7x4** (#192) | Roles × permissions matrix screen (grouped by module, search), effective rights with origin (permission ← role ← position, scope ← assignment), demo data docs | M | 7x3 | bUnit; a role edit refreshes a session within 30 s (integration) |
| **7g** (#160) | M4: shared CSV parser, template, export, import with rolled-back dry run, duplicates, gate, upsert; parts and demand-history pipeline gain dry run, template, export | M | 7f | dry run = commit result (test); 5 % gate; parts import unchanged otherwise |
| **7h** (#161) | C1 brand move, manufacturers, `part.manufacturer_id`, `BrandCatalogChanged` + Fleet snapshot, brand and manufacturer responsibles | M | 7g | schema diff with the move recorded; Fleet machine list shows brands from the snapshot |
| **7i** (#162) | Parts CRUD (create, edit, archive with guard, `PartCatalogChanged` on every write), part responsibles, analogue rework (C2) with views and the part page tabs; ADR 0027 | L | 7h | SS502 rules incl. a concurrent cycle; snapshots updated on edit; archive guard |
| **7j** (#163), split into 7j1 and 7j2 (requirements in 12.2, decisions in 14.3 item 9) | Warehouses and routes CRUD; warehouse copies in Fleet and Identity and Inventory's projection of Fleet's hub references (ADR 0029); archive guard incl. the Fleet conditions; warehouse responsibles screen | L | 7i | guard reasons in the API and the database; a renamed hub reaches Fleet's and Identity's copies by event |
| **7k** (#164), split into 7k0–7k3 (requirements in 14.3 item 13, ADR 0030) | Suppliers with contacts, part suppliers, prices as an append-only history with currency, primary supplier, `procurement.part_snapshot`, supplier responsibles, lead times as copies for stage 8 | L | 7i | one primary; past prices immutable; price at a date = latest valid_from; supplier archive guard in API and DB; CSV round trip |
| **7l** (#165) | Customers (names, masking, anonymisation), machine models, machines CRUD | M | 7h | personal data masked; machine archive guard |
| **7m** (#166) | Service works and kits; Fleet changes 4.3 (plan works, kit view, order works) | L | 7l | parity test and the kit flow unchanged; drafts carry works; T001 kits identical |
| **7n** (#167) | 4.1: autocomplete in every document; SS500 on archived references in every document write | M | 7m, 7k | each document refuses an archived reference |
| **7o** (#168) | P1: Procurement domain, PO API with `allowedActions`, four-eyes, brand scope, module-local overview (X14); line prices fixed at creation, a warning with both prices at approval when a different price has taken effect, re-pricing only by an audited "refresh prices" action (ADR 0030 amendment) | L | 7n | role × action matrix; four-eyes in C# and SQL; MOQ/price/currency errors; no silent re-pricing |
| **7p** (#169) | `PurchaseOrderApproved`/`Cancelled`, `inventory.expected_receipt`, in-transit objects module-local (X13); open expected receipts block warehouse archiving (a reason in `inventory.warehouse_archive_reasons`, so the API guard and the trigger both refuse; product owner, 28 November 2026) | M | 7o | in transit from the copy; redelivery no-op; archiving a warehouse with an open expected receipt refused (SS501) in the API and the database |
| **7q** (#170) | P2: goods receipt document, `post_goods_receipt`, `GoodsReceiptPosted` → `RECEIPT_PO`, transitional function removed, T02 → C# tests, topology round trip; closes #13 | M | 7p | partial and full receipt; over-receipt refused; hub check; no Procurement object writes another schema |
| **7r** (#171) | Procurement screens (5.4) | L | 7q | bUnit states and actions; phone layout |
| **7s** (#172) | E2E scenarios A–C at three viewports | M | 7r | green in CI |
| **7t** (#173) | REQUIREMENTS.md, TRACEABILITY.md | M | 7s | every stage 7 requirement traced to code and a test |
| **7u** (#174) | ERD, DDL, data dictionary regenerated; MODULE_MAPPING; architecture, context and event-flow diagrams | M | 7q | generated from the end-of-stage database |
| **7v** (#175) | Bicep settings, metrics, dashboard panels | S | 7q | `what-if` clean (read-only, the owner's terminal if needed); dashboards provisioned locally |
| **7w** (#176) | API_DOCUMENTATION, FRONTEND flows, README, CHANGELOG, BACKEND_REQUIREMENTS, exit-criteria evidence; tag v0.7.0, release, close the milestone | M | all | released |

**7c is split into three PRs (28 November 2026),** each green and merged before the next, as 6g and 6h were: **7c1** the golden access matrix only, recorded on `main` before any authorization code changes (`AccessMatrixTests`, `AccessMatrix/access-matrix.json`); **7c2** the organisation model, migration step 1 and derived roles, with `/admin/users` read-only so `main` stays demo-ready; **7c3** the position and employee screens and ADR 0026. All three belong to #156.

**As built, 7c2 (#179):** `iam.position` with `iam.position_role`, `iam.employee`, `app_user.employee_id` (required, unique); `EffectiveRightsCalculator` feeds the claims, `GetRolesAsync` and the users list, each right with its origin; `POST /users` and role editing removed, accounts only through `POST /employees/{id}/account`; a new position, a changed template (every holder), leaving and restoring rotate the stamp, and sign-in checks the employee. Migration step 1 (`identity/0007_organisation.sql`) seeds seven standard positions and turns every user into an employee whose position's template equals the old roles (a position of its own for an unusual role set; anonymised users become anonymised employees who left); `iam.anonymise_employee` erases employee and account. A template-only change also touches the position row, so every write checks `If-Match`. Raw SQL through `SqlQueryRaw` must not contain `{}` (format placeholders): empty arrays are written `ARRAY[]::text[]`. Tests: the golden matrix unchanged, `AccessMigrationTests` (legacy users, second run a no-op), `OrganisationRulesTests` on T001 (last administrator, leaving blocks sign-in at once), `OrganisationTests`, the reworked `UserAdministrationTests`.

**As built, 7c3:** ADR 0026 (with the 30-second trade-off and the reason the one-time copy of 7d goes through Reporting); superseded parts marked in STAGE_3_PLAN 3.1, ADR 0016, MODULE_MAPPING 2.2 and 3.6, DATABASE_DESIGN 8.3 and 8.5. The Organisation area (`/admin/employees`, `/admin/positions`, `/admin/users` as tabs; menu entry Organisation): employees with position filter, leaving date, restore, account creation and anonymisation; positions with the role-template editor; every write sends the version read. bUnit: `OrganisationPagesTests`.
**7d is split into two PRs (28 November 2026),** each green and merged before the next: **7d1** hub access as a list for writes only (`app.warehouse_ids`, `util.require_hub`, `HubRights`/`HubAccess` with C#/SQL parity, a keeper without a hub writes nowhere), still fed by the legacy home hub; **7d2** the shared assignment pattern, `catalog.brand_responsible`, `inventory.warehouse_responsible`, `ResponsibilitiesChanged`, the Identity projection, migration step 2 and the topology round trip. Both belong to #157.

**7d2 is split again (28 November 2026):** **7d2a** the backend (assignment roles in `ref.assignment_role`, `catalog.brand_responsible`, `inventory.warehouse_responsible`, `IEmployeeDirectory`, `ResponsibilitiesChanged` with Identity's projection and watermark, the `inventory.responsibility-publish` job, migration step 2 in Reporting, T001, the topology round trip; the legacy brand and home-hub editing on users is removed because it no longer has any effect); **7d2b** the screen for brand and hub responsibilities.

**As built, 7e:** the drift guard of migration step 3 refuses to run unless every account's legacy roles equal its position's template and every legacy brand and home hub has a projected assignment (tested: a database that skipped the copy of step 2 is refused and keeps its tables). Then `iam.user_role`, `iam.user_brand` and `app_user.home_warehouse_id` are dropped. The account's `full_name`, `email` and `phone` were emptied in 7e and are **dropped** by the follow-up Reporting migration `DropAccountPersonalColumns`, which first redefines `audit.v_audit_log_masked` over the employee (the applied InitialReporting script reads `app_user.full_name`, and on a fresh database only Reporting runs after it; no applied script is edited, #152). `AccessMigrationTests` covers the path from the stage 6 schema. **Projection writes are enforced by grants:** `iam.apply_responsibilities` (SECURITY DEFINER) is the only write path, `app_write` has no direct INSERT, UPDATE or DELETE, and EXECUTE goes only to `smartspare_api` and `smartspare_identity` (T03); `RightsSourceTests` is an extra layer. The session check is the setting `Bff:Session:CheckInterval` (default 30 s, at most 5 minutes). `RightsSourceTests` prove that only the consumer writes the projection and no code writes roles, brands or hubs onto an account; the README has the demo users table.

**As built, 7f (split into 7f1 and 7f2, as stage 6 split its large PRs):** 7f1 (#159) is the mechanism without the screens:
- **Shared pieces:** `MasterRecord<TId>`, `MapMasterRecord`, `CatalogDefinition` and `MapCatalog`, the shared errors, and the record history (`audit.record_history` with its allow-list, names through `IEmployeeDirectory.FindAccountOwnersAsync`). `Versions` was already in BuildingBlocks since 7c2.
- **First catalogue: adjustment reasons**, five seeded. Every new adjustment names a reason that allows its direction; a note is needed only when the reason says so. The ledger's insert trigger enforces the reason, and `ck_stock_movement_source_document` accepts the reason in place of the note. Old rows keep their notes; the ledger is never rewritten.
- **Screens in 7f1:** only a reason picker on the adjustment form. The generic web components (`CatalogPage`, `CatalogEditor`, `ArchiveAction`, `HistoryPanel`, `CatalogAutocomplete`) and the reasons screen are 7f2.
- **Deviation from 3.1:** the reason rule is an insert trigger rather than a `CHECK NOT VALID`, because the ledger is append-only and partitioned; the effect is the same.
- **New policy:** `ManageCatalog` (planners, administrators). It only adds rows to the golden matrix; no existing right changed.

**7j is split into two PRs (product owner, 28 November 2026),** each green and merged before the next: **7j1** the warehouse copies in Fleet and Identity, the two events, the two publish jobs and Inventory's projection of Fleet's hub references, with the golden matrix unchanged; **7j2** the warehouse and route catalogues, their permissions, the archive guards, the responsibles screen and the docs. Both belong to #163.

**7j2 is split in three (28 November 2026),** as the large PRs before it: **7j2a** the warehouse catalogue with its permissions, archive guard and publication; **7j2b** transport routes (API, database guard, CSV); **7j2c** the warehouses screen with routes and the responsibles panel. All belong to #163.

**7l is split in four (29 November 2026),** as the large PRs before it, each green and merged before the next; all belong to #165:
- **7l1a:** Fleet's employee copy, for the names in the history of Fleet's catalogues (ADR 0029 amendment 2 foresaw it);
- **7l1b:** customers: names, kinds, the two personal-data permissions, masking, anonymisation (14.5);
- **7l2:** machine models and machines, with the API side of the archived home hub (7j1); split again into **7l2a** machine models and **7l2b** machines (29 November 2026);
- **7l3:** the three screens; split again into **7l3a** the read-only machine-type and operating-condition lookups, the machine model and customer screens, and **7l3b** the machine list, editor and card with the due list's "inactive" badge (product owner, 29 November 2026, 14.8).

The Identity policy, part 2 (12.3) follows as its own refactoring PR, so that no feature PR mixes in a refactoring.

**7m is split in three (30 November 2026),** as the large PRs before it, each green and merged before the next; all belong to #166:
- **7m1:** the service work catalogue: `fleet.service_work` and its standard kit `fleet.service_work_part`, the four `Fleet.ServiceWork` permissions, the archive guard, service works as a reason not to archive a machine model, the API with CSV and history, and two demo works;
- **7m2:** plans and orders carry works (4.3 items 1–3 and 5): `fleet.maintenance_plan_work`, the data migration after which `fleet.maintenance_plan_part` is a view with the same kits (norm hours from T001 for the two known plan kinds; any other converted work marked "norm hours need review" until an administrator confirms or edits it, product owner, 30 November 2026, ADR 0025 amendment), `fleet.service_order_work` written by `create_service_order_draft`, works and norm hours on the plans and orders endpoints, T001 kits identical, the due-calculation parity test and the kit flow unchanged;
- **7m3:** repairs from works (4.3 item 4, `serviceWorkIds`) and the screens: the service work catalogue with its kit, and works on plans and orders. Split again (30 November 2026) into **7m3a** the API of repairs from works with its database twin and **7m3b** the screens; 7m3b closes #166.

**As built, 7m1 (part of #166; STAGE_7_PLAN 3.5; ADR 0025 amendment of 30 November 2026):**
- **Catalogue:** operation code (`^[A-Z0-9-]{2,20}$`), name, norm hours (0 < h ≤ 999.99), one model or one brand or neither (any machine), and the standard kit, written in full with the work (an owned collection; a part that stays keeps its row). The CSV names the model and brand by code and the kit as `BRAND/OEM-NUMBER*QUANTITY` entries.
- **Permissions:** `Fleet.ServiceWork.View` for every role; `.Create`, `.Edit`, `.Archive` for service engineers and administrators (the former `ManageFleetData`), granted through `iam.grant_default_permission`; the golden access matrix only gained rows.
- **Database twins:** `util.trg_require_write_permission` on both tables (the kit under Create or Edit), an archived model or brand and an inactive part refused (SS500), `fleet.service_work_archive_reasons` shared by the API guard and the trigger (empty until 7m2 adds the plans), and `fleet.machine_model_archive_reasons` now also lists active service works. T03 +6 (250 SQL assertions).
- **Demo data:** a pre-season inspection for any machine and a CLAAS engine oil change with its kit; the endpoint smoke test covers the new paths.

**As built, 7m2 (part of #166; STAGE_7_PLAN 4.3 items 1–3 and 5; ADR 0025 amendment):**
- **Plan works:** `fleet.maintenance_plan_work`; every plan's kit became its own service work (`PLAN-<id>`, named after the plan, for its model) through `fleet.plan_service_work`. Norm hours: 2.5 h for "Engine service" and 4.0 h for "Transmission & hydraulic service" (the demo data's kinds); any other plan's work gets a 1 h placeholder marked `norm_hours_review`, shown in the API (`normHoursReview`) and cleared by the next save (owner decision, 30 November 2026).
- **Kit view:** `fleet.maintenance_plan_part` is a view with the same name and columns summing the works' kits; an INSTEAD OF INSERT trigger adds a SQL writer's row to the plan's own work, so the demo data and the test setups write plan kits as before. T001 kits are identical by construction (each plan has one work holding its former kit).
- **Order works:** `fleet.service_order_work` keeps each order's works with the norm hours of the day; `fleet.create_service_order_draft` writes them, the kit lines still come from the view; existing planned orders and the demo data's imported history got their plan's works.
- **API (additive):** plans list `works` and `totalNormHours`; order details list `works`, order rows carry `totalNormHours`; service works carry `normHoursReview`. Breaking SQL change in the CHANGELOG: `app_write` no longer writes plan kit rows.
- **Guards:** a work that active plans use cannot be archived (SS501, shared reasons); T03 +6 (256 SQL assertions).
- **Unchanged:** readings, the due calculator and its parity test, `ServiceOrderDrafted` and the kit reservation flow (the Fleet topology round trip passes; its seed writes the kit in a second statement, because the view's trigger cannot see a plan inserted by a sibling CTE of the same statement).

**As built, 7m3a (part of #166; STAGE_7_PLAN 4.3 item 4):**
- **Request:** `POST /service-orders` takes `serviceWorkIds` for a repair (additive); a repair gives works, lines or both. Without lines its kit is the works' standard kits summed per part; the order keeps the works with today's norm hours. A repair whose works have no parts and that gives no lines is refused as before (`Fleet.NoLines`).
- **Rules:** `RepairWorks` (pure, `Domain/Maintenance`): every work exists (404 `Fleet.ServiceWorkNotFound`), is active (422 SS500) and applies to the machine (any machine, its brand or its model; 422 `Fleet.ServiceWorkNotApplicable`), in that order; unit-tested with the summed kit.
- **Database twin:** `app_write` may insert order works under `Fleet.ServiceOrder.Create` (`util.trg_require_write_permission`), and `fleet.trg_service_order_work_valid` refuses an archived work or one for another model or brand (SS500); T03 +3 (259 SQL assertions).

**As built, 7m3b (closes #166):**
- **Service works screen** (`/fleet/service-works`, a Fleet tab) on the shared catalogue components: code, name, norm hours with the "Norm hours need review" badge and its explanation, what the work applies to (model, brand or any machine) and the kit size; the editor has the scope pickers and a kit editor with part pickers, shows the review note, and saving a marked work confirms it.
- **Orders:** the order page lists its works with their norm hours and the total; the repair form picks service works, and without parts the server takes their kits.
- **Tests:** `ServiceWorkPagesTests` and an order-page test; the bUnit project 20 runs in a row green (186 tests); `TestStyleTests` caught a find-after-click in a new test before the PR.

**Machine archive and status (product owner, 29 November 2026, before 7l2):** archiving a machine is decommissioning.
- Archiving sets status `decommissioned` and restoring sets `active`, in the same write. A CHECK keeps `is_archived = (status = 'decommissioned')`.
- `inactive` stays, because agricultural machines are seasonal and idle is not decommissioned. The user sets `inactive` separately.
- An inactive machine still accepts engine-hours readings.
- Calendar maintenance is still computed for an inactive machine, and the due list flags it "inactive".
- Decommissioning is refused while open service orders exist.
- Recorded in the ADR 0025 amendment with 7l2b.
- A machine's name (model and year) is derived, never sent by the client. An optional editable **fleet label** (e.g. "Combine #2", "JD-3"), unique per customer when set, is shown instead when set, and search covers both (product owner, 29 November 2026).
- An inactive machine behaves exactly as an active one: readings draft orders as usual and manual orders are allowed; only the due-list flag differs. Kit holds expire after 7 days, so idle machines cannot tie up stock for long (product owner, 29 November 2026).

**As built, 7l1c (part of #165; plan 14.7; ADR 0025 and ADR 0030 amendments of 29 November 2026):**
- **One masking rule:**
  - `util.mask_name` gives initials ("J. P.") and `util.mask_email` and `util.mask_phone` hide fully (`platform/0011`), so every masked view follows;
  - `SharedKernel.PersonalData.MaskName` is the C# twin;
  - record history named people by initials; reverted to colleagues' first name and initial by 14.7 item 6.
- **Customers:**
  - a company's name is shown as it is; a private farmer's as "CUST-000142 · J. P.", in the API (`nameMasked`), the CSV export and `fleet.v_customer`;
  - a caller who sees masked data searches codes and companies' names (`MaskedSearchFilter`).
- **Contact persons:**
  - `Procurement.Supplier.ViewPersonalData` (administrators, brand managers, inventory planners; Superadministrator);
  - without it a contact shows initials only (`masked`);
  - adding or changing one needs it with `.Edit`, in the API and the database (`trg_contact_personal_data`).
- **Customer CSV:** `region_warehouse_code` instead of the id, through the new `CsvReferences` (codes resolved once per file; an unknown code is UNKNOWN_REF).
- **Finding (12.1):** the contact list failed with 500 since 7k2; fixed and tested.
- **Golden matrix:** 12 rows gained, none lost.
- **Tests:**
  - SQL T03 +2 (244 assertions), with the masked forms updated;
  - `CustomerCatalogTests` +2 (company unmasked and searchable; CSV by hub code);
  - `SupplierCatalogTests` +1 (contact masking);
  - `PersonalDataTests`, contact handler tests, and the history name test.
- **Coverage:** 73.9 % (6,485 of 8,765 lines; gate 71 %), unchanged.

**As built, 7l2b (part of #165; STAGE_7_PLAN 3.5; ADR 0025 amendment of 29 November 2026):**
- **Catalogue:** `fleet.machine` on the shared mechanism beside the machine list and card, which stay (new definition hooks `MapList` and `SearchFilter`).
  - Lookup, history, register, change, decommission, restore and CSV are under `/api/v1/fleet/machines`.
  - The VIN is the code and never changes.
  - The name (model and year) is set by a trigger and refreshed when a model is renamed.
  - The optional `fleet_label` is unique per customer. The list shows `displayName` and searches the VIN, the name and the label.
  - The card carries the editable `record` with its version.
- **Archive = decommissioned:** a trigger sets the status on archive (`decommissioned`) and on restore (`active`); `ck_machine_archived_decommissioned` keeps the two together. The user sets active or inactive in the write.
- **Inactive = active with a flag:**
  - the reading trigger refuses only a decommissioned machine (SS102);
  - `fn_maintenance_due` (so drafting), the due inputs and the card view cover inactive machines;
  - service orders are refused only for a decommissioned machine;
  - the due list keeps inactive machines with `machineInactive`;
  - the customer's archive guard and Inventory's hub references count every machine in service.
- **Database twins:**
  - the write permissions;
  - an archived model or customer is refused (SS500; the archived home hub since 7j1);
  - `fleet.machine_archive_reasons` (open service orders) is called by the API guard and the trigger (SS501);
  - no application role may update `vin` or `name`.
  - Every write publishes the machine's `HubReferencesChanged` (open unless decommissioned).
- **Permissions:** `Fleet.Machine.Create`, `.Edit` and `.Archive` (service engineers and administrators). The golden matrix gained 36 rows and lost none.
- **Tests:**
  - SQL T03 +9 (242 assertions);
  - `MachineCatalogTests` (3 host integration tests: derived name, label search and uniqueness; an inactive machine's reading drafts and the due list flags it; decommission, restore and the open-order guard);
  - `MachineRecordTests` and `MachineTests` (an inactive machine accepts readings);
  - the Fleet endpoint table.
- **Coverage:** 73.6 % → 73.9 % (6,461 of 8,734 lines; gate 71 %).

**As built, 7l2a (part of #165; STAGE_7_PLAN 3.5):**
- **Catalogue:** `fleet.machine_model` on the shared mechanism, at `/api/v1/fleet/machine-models`.
  - The name stays in `model_name`. The new `code` (e.g. CL-LEX-8700) is backfilled from the brand code and the model name, as is the code of a SQL insert that gives none, so the demo data and test setups need no change. T001 gives its models real codes.
  - The brand and name pair is a unique index, so a model can be renamed or move brand.
- **Permissions:** `Fleet.MachineModel.View` (every role), `.Create`, `.Edit` and `.Archive` (service engineers and administrators; the former "ManageFleetData"). Granted through `iam.grant_default_permission`; the golden matrix gained 48 rows and lost none.
- **Database twins:**
  - the catalogue write permissions (`util.trg_require_write_permission`);
  - an archived brand in Fleet's brand copy is refused (SS500);
  - `fleet.machine_model_archive_reasons` (machines that are not decommissioned; service works join in 7m) is called by the API guard and the trigger (SS501).
- **Tests:**
  - SQL T03 +4 (233 assertions);
  - `MachineModelCatalogTests` (3 host integration tests);
  - `MachineModelTests` (domain rules and the write mapping);
  - the Fleet endpoint table.
- **Coverage:** 73.4 % → 73.6 % (6,297 of 8,552 lines; gate 71 %).

**As built, 7l1b (part of #165; STAGE_7_PLAN 3.5 and 14.5; ADR 0025 amendment of 29 November 2026):**
- **Catalogue:** `fleet.customer` on the shared mechanism.
  - The code stays in `customer_code` (CUST-NNNNNN), which views, reports and the demo data use, and never changes, for administrators too.
  - `name`, `kind` (company | individual) and `anonymised_at` are added; the archive columns replace `is_active`. Existing rows were named after their code.
  - An archived regional hub is refused (SS500, Fleet's warehouse copy). Archiving a customer with active machines is refused by `fleet.customer_archive_reasons`, in the API and the trigger (SS501).
  - CSV template, export and import (the hub by id).
- **Permissions (14.5):** `Fleet.Customer.View` (every role), `.Create`, `.Edit`, `.Archive` and `.ViewPersonalData` (service engineers, administrators), `.Anonymise` (administrators). The Superadministrator holds all six. Granted through `iam.grant_default_permission`; the golden access matrix only gained rows (72). The roles screen warns when Create or Edit lacks ViewPersonalData.
- **Masking in the mechanism (ADR 0025 amendment):** a definition names its personal-data permission and its masks. Without the permission:
  - every record and lookup entry is masked (`J. P***`, the rule of `util.mask_name`), the CSV export too;
  - search ignores the name, and sorting by name sorts by code;
  - create, update and import are refused (403 `Catalog.PersonalDataRequired`), so a masked name is never written back; archive and restore stay allowed.
- **Database twins:**
  - `app_read` reads every column but `name` and `erp_ref_hash`;
  - `fleet.v_customer` masks the name for a session without the permission;
  - the trigger `trg_customer_personal_data` refuses a write without it (SS301) and any change to an anonymised customer but archiving (SS503);
  - `util.trg_require_write_permission` checks the catalogue permissions.
- **Anonymisation:** `POST /customers/{id}/anonymise` and `fleet.anonymise_customer` (`Fleet.Customer.Anonymise`, idempotent) erase the name and the ERP hash; the row, code, machines and history stay.
  - As section 6 says, only a private farmer is anonymised. A company is refused: 422 `Fleet.CustomerNotIndividual` in the API, `SS504` (new, a personal-data rule) in the database.
  - The audit trail leaves out the name and the ERP hash, and no event carries them, so nothing else holds them.
- **Tests:**
  - SQL T03 +13 (229 assertions);
  - `CustomerCatalogTests` (8 host integration tests: masking in detail, list, lookup and export; no search by name; writes refused without the personal-data permission; anonymisation leaves the name in no audit row or outbox; a company is not anonymised; the archive guard; the archived hub; the Superadministrator through "every permission");
  - `CustomerTests` (domain rules, mask parity with `util.mask_name`, the catalogue's write mapping);
  - the Fleet endpoint table.
- **Documentation:** the generated data dictionary, DDL and diagrams still describe the pseudonymised customer of V016; 7u (#174) regenerates them.
- **Coverage:** 73.1 % → 73.4 % (6,201 of 8,445 lines; gate 71 %).

**As built, 7l1a (part of #165; ADR 0029 amendment 2):**
- **Copy:** `fleet.employee_snapshot` (employee id, code, display name, active, account id) follows Inventory's and Procurement's.
  - It is fed by `EmployeeDirectoryChanged` through the consumer `fleet.employee-snapshot` and filled the first time by `identity.employee-publish`.
  - It is written only by `fleet.apply_employees` (SECURITY DEFINER, newest event wins), which only `smartspare_api` and `smartspare_fleet` may execute.
  - `EmployeeNames` gives the history of Fleet's catalogues its names. Fleet calls no other module.
- **Personal data:** Identity's anonymisation reaches this copy through its own event, as it reaches Inventory's. Fleet's inbox holds no payload.
- **Project reference:** Fleet now references `SmartSpare.Modules.Identity.Contracts`, and `deploy-fleet.yml` was regenerated.
- **Tests:**
  - SQL T03 +1 (211 assertions): only the Fleet logins apply employee changes;
  - `EmployeeCopyTests` check Fleet's copy too: every change and the anonymisation reach it, the publish job refills it, an older event never overwrites a newer one, and it is read-only for the application login.
- **Coverage:** 73.1 % (gate 71 %), unchanged; the change is infrastructure.

**As built, 7k4b (coverage plan 12.3; ADR 0028 amendment of 29 November 2026):**
- **Pure policy:** the rights rules of positions and roles are decided by `OrganisationPolicy` (Identity `Domain/Organisation`): position change (locked, own position, conflict of duties, last administrator), position archive (locked, held by an active employee), role change (locked, held by the user, conflict), role archive (held by a template) and role copy (never the Superadministrator).
- **Handlers:** they gather the facts and ask the policy. The answers and their order are unchanged.
- **Evidence:** the golden access matrix is unchanged; the Identity integration tests (35) and the role, position, organisation, employee and superadministrator host tests (76) pass.
- **Tests:** `OrganisationPolicyTests` cover every rule and their precedence.
- **Coverage:** 72.8 % → 73.1 % (gate 71 %). The gain is small, because the handlers still gather the facts; the decisions are now covered.
- **Next:** part 2 (employees and accounts) follows in a later PR.

**As built, Identity policy part 2 (after 7l3b; coverage plan 12.3; ADR 0028 amendment):**
- **Pure policy:** `OrganisationPolicy` also decides the rules of employees and accounts: hiring (available position, the Superadministrator position only by a superadministrator), uniqueness (code before e-mail), moving an employee (own employee, available position, the Superadministrator position, last superadministrator, last administrator), leaving and anonymising (oneself, last administrator, last superadministrator), opening an account, deactivating an account and no change to an anonymised account. `UserErrors` moved into the domain.
- **Handlers:** they gather the facts and ask the policy; the answers and their order are unchanged.
- **Evidence:** the golden access matrix is unchanged; the Identity integration tests (35) and the identity host tests (99: access matrix, organisation rules, roles, superadministrator, user administration, employee copy, sign-in and session checks, positions and employees) pass.
- **Tests:** `EmployeeAccountPolicyTests` cover every rule and their precedence.
- **Coverage:** 74.1 % → 74.4 % (6,572 of 8,828 lines; gate 71 %). That is +44 covered lines against the planned +150: as in part 1, the handlers still gather the facts through the database, so only the decisions became unit-testable. The ≥ 75 % target for the end of stage 7 needs about 50 lines more, from 7m–7p's own code at 80 % or more and their handler guards as pure checks.

**As built, 7k4a (closes the supplier part of #164; STAGE_7_PLAN 3.7):**
- **7k4 split (29 November 2026):** 7k4a holds supplier responsibles, moved from 7k2; 7k4b holds the Identity policy, part 1 (12.3).
- **Supplier responsibles:**
  - `procurement.supplier_responsible` follows the shared pattern: record kind `supplier`, composite FK to `ref.assignment_role` (BUYER, ACCOUNT_MANAGER, already seeded, neither grants rights), FK to the supplier, unique per supplier, employee and role, audited.
  - The write-permission trigger requires `Procurement.Supplier.Edit`.
  - `GET`/`PUT /api/v1/procurement/suppliers/{id}/responsibles`: the PUT is the whole new set; employees are checked against Procurement's employee copy; an archived supplier gets none (SS500).
  - The pure rule `SupplierResponsibleRules.Replace` normalises roles and returns the added and removed pairs.
  - The shared `ResponsiblesPanel` gained a `Module` parameter and appears on the supplier editor.
- **Tests:**
  - SQL T03 +2 (210 assertions: permission, role of another kind);
  - `SupplierResponsibleTests` (2 host integration tests, 4 unit tests);
  - the supplier page test checks the panel reads from the Procurement API.
- **Coverage:** 73.1 % → 72.8 % (gate 71 %). The new handler is mostly database paths (about 55 % of its lines covered). 7k4b's pure Identity policy carries the plan.

**As built, 7k3d (part of #164; ADR 0030 decisions 1, 3, 4 and 7, amendment 2):**
- **Screens:**
  - `/procurement/suppliers` on the shared catalogue components (list, archive, history, CSV). Every role reads; only a supplier maintainer gets the editing.
  - Editing a supplier shows its contact persons (anonymising asks first; an anonymised contact cannot be edited) and the parts it offers: conditions, today's price, the primary chip, "Make primary", archive and restore, and archived part suppliers on request.
  - Each part supplier opens its price history (past, current, future), with the correction hint from ADR 0030 amendment 2, "add price" from today, and "withdraw" for a future price only.
  - `/procurement` shows the default lead time (editable by a maintainer, read-only otherwise) and says that purchase orders come later in stage 7.
  - A typed `ProcurementClient`; `ProcurementTabs`. Every form uses the shared validators of `ApiContracts`.
- **Tests:**
  - `ProcurementPagesTests` (9 bUnit tests);
  - the coverage slice of 12.3: `CatalogDefinitionTests` (an exported row reads back exactly as the definition's write example; same values update nothing; the template row imports) for brands, manufacturers, warehouses, adjustment reasons and suppliers, and `ContractValidatorTests` (18) for the shared validators of responsibles, analogues, employees and roles.
- **Coverage:** 72.1 % → 73.1 % (gate 71 %). The catalogue definitions gave less than the planned +120, because most of their uncovered lines are archive-guard and publish functions that need the database, which is orchestration. The shared validators made up part of the gap. 7k4 (the Identity policy) carries the rest towards 75 %.

**As built, 7k3c2 (part of #164; ADR 0030 decision 4):**
- **Default lead time:** `procurement.lead_time_policy`, one row (CHECK `id = 1`), starting at 30 days. The `LeadTimePolicy` aggregate, `GET`/`PUT /api/v1/procurement/lead-time-policy` with `If-Match`. Audited; the write-permission trigger requires `Procurement.Supplier.Edit`.
- **Events** (`Procurement.Contracts`):
  - `PrimarySupplierChanged` (per part: the primary supplier and its lead time, or none) is queued in the same transaction when a part supplier is offered as primary, made primary, archived while primary, or changes its lead time while primary, and for every part a CSV import touches.
  - `LeadTimeDefaultChanged` is queued when the default changes.
- **Publish job** `procurement.lead-time-publish` sends both for the initial fill and as a repair tool; added to #85.
- **Forecasting:**
  - `forecast.primary_supplier_copy` and `forecast.lead_time_default_copy`, written only by the SECURITY DEFINER apply functions (newest event wins), with their consumers;
  - `ILeadTimes` resolves a part's lead time through the pure `LeadTimeResolution`: the primary's, else the default, else none while no copy has arrived;
  - Forecasting now references `Procurement.Contracts`, and its deploy workflow was regenerated.
- **Tests:**
  - SQL T03 +4 (208 assertions);
  - `LeadTimeCopyTests` (2 host integration tests: the copy follows offer, change and archive; the default reaches Forecasting);
  - a new `SmartSpare.Modules.Forecasting.UnitTests` (5) and Procurement lead-time unit tests (policy, snapshots, publication, validator, version guard).
- **Coverage:** 72.1 % (gate 71 %). This PR's new lines are about 72 % covered; the remainder is the handlers' database paths and the publish job.

**As built, 7k3c1 (coverage plan 12.3):**
- **Pure checks:** `WarehouseRouteCsv.Check` and `PartAnalogueCsv.Check` check every row against loaded data without the database. Open transfers come per pair from one query, `WarehouseRouteHandler.OpenTransfersByPairAsync`. `PartKey` and `PartKeys` became internal records.
- **Unit tests:** `CatalogCsvRuleTests` (19), covering references, archived records, duplicates, open transfers (`IN_USE`), retyping (`RETYPE`) and the analogue rules.
- **Coverage:** 70.6 % → 72.0 % (5,784 of 8,024 lines). The gate is at 71 in `tools/check.sh`, the gate action comment and the README.
- **SQL suite line:** "Database rules: 204 SQL assertions + concurrency test" is printed next to the gate and added to the CI step summary. The count is read from `tools/verify_database.sh`.

**As built, 7k3b (part of #164; ADR 0030 amendment 2):**
- **Part-supplier CSV:** `/api/v1/procurement/supplier-parts/csv` (template, export, import with dry run), by supplier code, brand and OEM number from Procurement's part copy.
  - A row creates a part supplier or changes its conditions.
  - `primary` is authoritative, with at most one primary per part in the file. The import saves twice in one transaction, demotions first and promotions second, so the partial unique index holds at every moment.
  - The export holds the active part suppliers. An import never archives or restores.
- **Price CSV:** `/api/v1/procurement/supplier-prices/csv`, with the whole history.
  - An import only adds prices: equal rows are unchanged; a different price on a stored day and a price starting before today are `RULE` errors.
- **Shared parts:** both use `ProcurementCsv` (keys, 5 % gate, rolled-back dry run, endpoint mapping) and the catalogue CSV shape, so the shared CSV panel works.
- **Owner decision (29 November 2026), ADR 0030 amendment 2:** a price in effect is corrected only by a new price from today, and the wrong one stays in history for its period, audited. The 7k3d price screen shows a hint saying so; the CSV error says the same.
- **Tests:** `ProcurementCsvTests` (3 host integration tests: authoritative primary and the gate, prices only added and the dry run, export imports back unchanged); the endpoint-table unit tests cover the new endpoints.

**As built, 7k3a (part of #164; ADR 0030 decisions 1 and 3):**
- **Part suppliers:** `procurement.supplier_part` becomes an aggregate (`SupplierPart`), archived instead of deleted. At most one active primary per part, by the partial unique index `is_preferred AND NOT is_archived`; an archived part supplier is never primary (`ck_supplier_part_archived`).
  - Read: `GET /suppliers/{id}/parts`, `GET /parts/{partId}/suppliers`, with today's price.
  - Write: `POST /suppliers/{id}/parts`, `PUT /supplier-parts/{id}`, and `.../primary`, `.../archive`, `.../restore`, with `If-Match`.
  - Making one primary demotes the previous one in the same transaction.
- **Database rules,** `procurement/0009`:
  - `trg_supplier_part_guard` refuses a new or primary part supplier of an archived supplier or part (SS500).
  - Archiving is refused while open purchase-order lines order the part from the supplier: `procurement.supplier_part_archive_reasons`, shared with the API (SS501).
  - The write-permission trigger (#232) is on part suppliers and prices (`Procurement.Supplier.Edit`).
  - Purchase-order lines refuse an archived part supplier (SS500).
- **Prices:** `GET /supplier-parts/{id}/prices` marks each price past, current or future. `POST .../prices` adds a price; an empty currency means the supplier's. `POST .../prices/{priceId}/withdraw` removes a future price only.
  - A new price starts today or later (`NewPrice`, and `trg_supplier_price_new` in the database, SS503; the table owner may back-date for the seed and tests).
  - Never two prices on one day (409); never on an archived part supplier (SS500).
- **Tests:**
  - SQL T03 +7 (204 assertions);
  - `PartSupplierTests` (4 host integration tests);
  - unit tests of the aggregate and the price rule (62 in the Procurement project).
- **Breaking changes:** SQL, see the CHANGELOG.

**As built, #232 (before 7k3, product owner, 29 November 2026):**
- **Database check of catalogue writes:** `platform/0010`.
  - `util.trg_require_write_permission` takes three arguments: the permission to insert, to change or delete, and to archive. An argument may list alternatives with `|`.
  - `util.require_any_permission` backs it.
  - Only the table owner is exempt.
- **Where it is attached:**
  - `inventory/0029`: adjustment reasons, brands, manufacturers, parts, warehouses and routes (routes need `Inventory.Warehouse.Edit`).
  - `identity/0024`: positions, position-role templates (`Organisation.Position.Create` or `.Edit`), employees, roles and role permissions (`Organisation.Role.Edit`).
  - `procurement/0008`: suppliers and contacts. It replaces the 7k2 trigger and its "no session user" exemption.
- **Guard:** a T03 assertion lists every table with archive columns that `app_write` or `app_admin` may write without the trigger, and must find none. Its self-test drops one trigger in a savepoint and expects that table to be reported.
- **Tests:** SQL T03 +17 (197 assertions): one per catalogue, the links, a write without a session user, a permitted write, the guard and its self-test.
- **Imports:** a parts import writes `catalog.part` as the importing user, so it also needs `Inventory.Part.Create` and `.Edit`. This is documented on the endpoint.
- **Roles screen:** `PermissionDependencies` (ApiContracts) lists permissions that need others. The roles screen warns on save naming the missing ones and grants nothing; a unit test keeps every default role free of such gaps.
- **Breaking changes:** SQL, see the CHANGELOG.

**As built, 7k2 (part of #164; ADR 0030 decisions 5 to 7):**
- **Supplier catalogue:** `procurement.supplier` moves to the shared catalogue mechanism. The archive columns replace `is_active`, and unique and trigram indexes replace the unique constraints. Record history and audit are on.
  - API: `/api/v1/procurement/suppliers` (list, detail, lookup, history, CSV export, template, import; create, change, archive, restore).
  - Fields: country, the shared order mailbox, default lead time and an ISO 4217 currency of `ref.currency`. An unknown currency is `422 Database.ForeignKeyViolation`.
- **Permissions:** `Procurement.Supplier.View` goes to every role. `.Create` and `.Archive` join `.Edit` for the Administrator and Superadministrator only (`identity/0023`, through `iam.grant_default_permission`). The golden access matrix only gains rows. The database checks the same permissions: `procurement.trg_supplier_permission` (SS301, table owner exempt).
- **Archive guard:** `procurement.supplier_archive_reasons(id)` lists open purchase orders (draft, pending approval, approved) and active parts the supplier is primary for (from `procurement.part_snapshot`). The API and `trg_supplier_catalogue_guard` both use it (409 SS501 with every reason).
- **Contact persons:** `procurement.supplier_contact` holds personal data.
  - API: list, add, change (`If-Match`), anonymise.
  - The audit trigger leaves out the personal columns, and no event carries them.
  - `procurement.anonymise_supplier_contact` (SECURITY DEFINER, `Procurement.Supplier.Edit`, idempotent) erases them and keeps the row. An anonymised contact is never changed again (422 in the API, SS503 in the database).
- **Procurement's copies:** `procurement.part_snapshot` (fed by `PartCatalogChanged`) and `procurement.employee_snapshot` (fed by `EmployeeDirectoryChanged`, for history names). Their only write paths are `procurement.apply_parts` / `apply_employees`, newest event wins. The existing publish jobs fill them the first time, so #85 needs no new job. The Procurement deploy workflow now also watches the Inventory and Identity contracts.
- **Tests:**
  - SQL T03 +8 (180 assertions);
  - 5 host integration tests;
  - a new `SmartSpare.Modules.Procurement.UnitTests` with the aggregates and the endpoint table;
  - parity, bitset and policy tables extended.
- **Finding:** the Inventory catalogues check their permissions only in the API (12.1, #232).
- **Deviation:** supplier responsibles move to 7k4 (they need the employee copy, built here).
- **Breaking changes:** SQL, see the CHANGELOG.

**As built, 7k1 (part of #164; ADR 0030 decisions 1 and 2):**
- **Currencies:** `ref.currency` (Platform) holds 10 ISO 4217 currencies. Prices, suppliers and purchase orders reference it.
- **Price history:** `supplier_price` is append-only, with `valid_from`, `currency_code`, `created_at` and `created_by`. The migration keeps every row (`valid_from = lower(valid_during)`, the currency from the supplier), drops the `daterange` column with its EXCLUDE constraint, and then creates the unique index on `(supplier_part_id, valid_from)`.
- **Immutable:**
  - `trg_supplier_price_immutable` refuses every UPDATE, and every DELETE of a price already in effect, with the new code SS503 (409);
  - a future price may be withdrawn;
  - `app_write` keeps only INSERT and DELETE.
- **Price lookup:** `procurement.price_at(supplier_part_id, date)` returns the row with the latest `valid_from` on or before the date. `trg_po_line_validate` (new script) takes the default line price from it, and only in the order's currency; anything else is SS402. A line keeps its own price, so a later price never changes it.
- **Migration order:** the price migration waits for the Platform currency migration (`[MigrationDependsOn]`).
- **Tests:** SQL T01 +5 (one price per day, no change, no removal in effect, price at a date, a future price withdrawn, unknown currency), T03 +1 (no UPDATE grant), 172 assertions; the persistence test checks the unique index instead of the EXCLUDE constraint; the v0.6.0 upgrade keeps every price.
- **Breaking changes:** SQL, see the CHANGELOG.

**As built, 7j2c (closes #163; 7j complete):**
- **The warehouses screen** (`/inventory/warehouses`, a new Inventory tab) is built on the shared catalogue components:
  - list, search and archive with the reasons;
  - an editor for name, city, address, coordinates and the central-hub flag; the code is fixed after creation;
  - CSV of warehouses.
- **For one warehouse, three panels:**
  - its **transport routes**, leaving and arriving, with open transfers. A route in use has no change or archive action, and a tooltip says why. New routes go only to active warehouses without a route yet; the shared validator runs first, then the server's rules;
  - the **CSV of routes**;
  - the **responsible employees** (the shared panel), which is the warehouse responsibles screen.
- **Validator message:** a missing route destination now reads "Choose the warehouse the route goes to."
- **Tests (bUnit):** the list marks the central hub; a planner creates a warehouse with the shared validator (coordinates both or none); a keeper gets no editing; a route in use offers no actions; a new route needs a destination.
- **Breaking changes:** none.

**As built, 7j2b (part of #163; plan 12.2 requirement 4):**
- **Routes as maintained data.** The domain entity `Domain.Catalog.WarehouseRoute` keeps the pair as its key, because transfers refer to it, and gains the archive columns.
  - `GET /warehouses/{id}/routes` lists the routes leaving and arriving at a warehouse, each with its open transfers.
  - Under `/warehouse-routes`: create, change (distance, transit time, cost), archive and restore with `If-Match`, and CSV by code pair (template, export, import with a rolled-back dry run).
  - Writes need `Inventory.Warehouse.Edit`.
- **Rules, in the API and in `trg_warehouse_route_guard`:**
  - the pair never changes (no UPDATE grant on the key columns; `app_admin`'s table-wide UPDATE replaced);
  - a route needs two active warehouses (SS500);
  - while an open transfer (proposed, approved, dispatched) runs between the same pair in the route's direction, the route can be neither changed nor archived (SS501).
- **An archived route gets no new transfers:** 422 SS500 from the transfer command, and `trg_transfer_route_not_archived` in the database.
- **Tests:**
  - integration: the route lifecycle, an archived route refusing a transfer, the refusals (second route, archived warehouse, keeper, pair), the CSV dry run and import; on the demo data, a route with an open transfer is refused in the API;
  - unit: `WarehouseTests` (warehouse and route rules);
  - SQL: T03 +2 (fixed pair, route in use), 166 assertions.
- **Breaking changes:** SQL only, see the CHANGELOG.

**As built, 7j2a (part of #163; plan 14.3 item 9):**
- **Warehouses on the shared mechanism** under `/api/v1/inventory/warehouses`: list, lookup, detail with `ETag`, create, change, archive, restore, history and CSV.
  - The aggregate `Domain.Catalog.Warehouse` has the code, name, city, address, central-hub flag and coordinates.
  - The archive columns replace `is_active` (backfilled, then dropped; no SQL object read it).
- **Code fixed for everyone:** the new `CatalogDefinition.CodeFixedForEveryone` answers 422 `Catalog.CodeImmutable`, administrators included. In the database, no application role has UPDATE on `code` (column grants; `app_admin`'s table-wide UPDATE was revoked, see 12.1).
- **Permissions:** `Inventory.Warehouse.Create`, `.Edit` (routes too) and `.Archive` (codes 67–69), held by the Administrator, the Inventory planner and the Superadministrator through `iam.grant_default_permission`. The golden access matrix gains these three rows; no existing entry changed.
- **Archive guard:** `inventory.warehouse_archive_reasons(id)` lists every reason in the API's words:
  - the central hub;
  - stock on hand or reserved;
  - open transfers from or to it;
  - kit holds;
  - open service orders and active machines, from the Fleet hub references (ADR 0029);
  - responsible employees.

  The API guard and `trg_warehouse_catalogue_guard` both call it, so they refuse for the same reasons (SS501). Open expected receipts join with 7p, when the table exists.
- **Publication:** every write publishes `WarehouseCatalogChanged` with the real archived flag, so Fleet's and Identity's copies follow.
- **Detection view:** `inventory.v_archived_hub_in_use` shows archived hubs with open Fleet references (ADR 0029 decision 5); it is expected to be empty.
- **New warehouse:** until a keeper is assigned, only "any hub" (`Organisation.Scope.AllHubs`) writes at it (`util.require_hub`); a T03 test proves it.
- **Web client:** the hub pickers read the catalogue list. The warehouses screen is 7j2b.
- **Tests:**
  - integration (`WarehouseCatalogTests`): create, change, archive and restore reach both copies; the code is refused in the API and the database; the reasons in the API and the same reasons from the trigger; a keeper cannot create;
  - SQL: T03 +6 (new warehouse and "any hub", fixed code, archive refused and allowed, detection view), 164 assertions;
  - test cleanup also drops the test hub's pending outbox events, which would otherwise recreate the copies through the next test's host.
- **Breaking changes:** the warehouse list and SQL, see the CHANGELOG.
- **Follow-ups (14.3 item 12), built right after:**
  - open expected receipts are a 7p requirement (the 7p row and #169);
  - the detection view is monitored: `ArchivedHubMonitor` publishes its row count as the gauge `smartspare.inventory.archived_hubs_in_use`, and the Grafana rule `ss-archived-hub-in-use` alerts above zero (ADR 0029 amendment 3, test `ArchivedHubMonitorTests`).

**As built, 7j1c (part of #163; ADR 0029 amendment 2; product owner, 14.3 item 11):**
- **Employee copy in Inventory** instead of the synchronous call to Identity:
  - `inventory.employee_snapshot` (employee id, code, display name, active, account id), fed by the new `EmployeeDirectoryChanged`. Identity writes it with every employee change: create, edit, leave, restore, account creation, and anonymisation from either the employee or the user page.
  - `inventory.apply_employees` (SECURITY DEFINER, newest event wins) is the only write path; the job `identity.employee-publish` fills it the first time (added to #85).
  - The responsibles write (active employees only, no self-granting), the responsibles list and the history names read the copy.
- **No self-granting in the database:** the row trigger `trg_no_self_grant` on the brand and warehouse responsibles refuses a rights-bearing assignment of the acting account's own employee (SS301), reading the copy. This closes an "API checked, database did not" gap.
- **Removed:** `IEmployeeDirectory`, `HttpEmployeeDirectory`, the internal endpoints `employee-lookups` and `account-owners`, `CallerTokenForwardingHandler` (no module calls another module now), and the tests of 7j1b that used them. The only synchronous calls left are the gateway's three calls to Identity, listed in the ADR with their timeouts, failure behaviour and cold start.
- **Personal data in payloads:** listed in the ADR. Consumers' inbox rows hold no payload, so only Identity's outbox does, for 7 days after delivery. `iam.anonymise_employee` (new script `identity/0021`) now also redacts the employee's name in every `EmployeeDirectoryChanged` row of `iam.outbox_message`, delivered or pending. What remains is a message in flight, or one in a dead-letter queue until its alert is handled; this is accepted in the ADR.
- **Topology fixture:** every test user reaches Inventory's copy through the Identity publish job over RabbitMQ.
- **Tests:**
  - integration (`EmployeeCopyTests`): every employee change reaches the copy; anonymisation reaches it and leaves no payload with the name; the publish job refills the copy and an older event never overwrites a newer one; the copy is read-only; an employee the copy shows as left gets no assignment;
  - SQL: T03 +3 (read-only copy, apply function limited to the Inventory logins, self-granting refused in the database), 158 assertions.
- **Breaking changes:** none (internal endpoints only).

**As built, 7j1b (part of #163; ADR 0029 amendment; product owner's follow-ups of 14.3 item 10):**
- **A reading is never lost:**
  - `fleet.log_engine_hours` (new script `fleet/0013`) stores the reading and drafts nothing when Fleet's copy marks the home hub archived.
  - `POST /machines/{id}/readings` answers 201 with `warnings: [Fleet.HubArchived]` when a service is due. The engineer's entry shows the warning in place of the drafted orders.
  - The due list row has `hubArchived`; the page shows a "Hub archived" chip and offers no new order for that machine.
- **`IWarehouseQueries` removed** with its HTTP client, its in-module implementation and `/internal/v1/inventory/warehouses`; Inventory maps no internal endpoint now.
  - The cross-service read tests moved to `HttpEmployeeDirectory`: client unit tests (internal path, no request for no ids, 500/401 and unreachable are 503) and the caller-token integration test.
- **#85** lists the five publish jobs as one-time post-deployment steps.
- **Tests:** integration (the reading is stored with the warning and no order, the due list flags the machine); bUnit (warning on the entry; chip and no order button on the due list); SQL T02 +2, 155 assertions.
- **Breaking changes:** none. The new response fields are additions; the removed endpoint was internal and never described.

**As built, 7j1 (part of #163; ADR 0029):**
- **ADR 0029** records the model and the accepted event-lag window (decision 1 of 14.3 item 9).
- **Warehouse copies:** `fleet.warehouse_snapshot` and `iam.warehouse_snapshot` (id, code, name, central hub, archived) with Inventory's ids.
  - They are fed by the new `WarehouseCatalogChanged` (newest event wins) and filled by the job `inventory.warehouse-catalog-publish`.
  - `fleet.apply_warehouses` / `iam.apply_warehouses` (SECURITY DEFINER) is the only write path, executable only by `smartspare_api` and the module's own login.
  - Fleet's machine and service order lists and Identity's user list and form read hub codes and names from the copies. The Fleet and Identity services no longer call Inventory; `IWarehouseQueries` and its internal endpoint were removed in 7j1b.
  - Until 7j2 publishes on every write, the copy's archived flag is `NOT inventory.warehouse.is_active`.
- **Fleet's archived-hub guard:** a new service order at a hub the copy marks archived is refused with SS500, in the API (`POST /service-orders`) and in the database (`trg_service_order_hub_not_archived`); so is a machine created with, or moved to, an archived home hub (`trg_machine_home_hub_not_archived`).
  - The API side of the machine rule comes with the machine editor in 7l, which is the first API that sets a home hub.
  - As first built, a reading that would draft an order at an archived hub was refused by the trigger, reading included. 7j1b changed this: the reading is always stored.
  - A hub missing from the copy is allowed, so a database upgraded before the publish job ran keeps working.
- **Fleet hub references in Inventory:** `inventory.fleet_hub_reference` (one row per service order or machine: hub, open), fed by the new `HubReferencesChanged` and filled by the job `fleet.hub-reference-publish`.
  - Fleet writes the event in the same transaction as every draft (reading, create, completion's follow-up drafts), completion and cancellation.
  - `inventory.apply_fleet_hub_references` (SECURITY DEFINER, newest event wins per record) is its only write path.
  - It holds records, not per-hub counts, because a count taken inside a Fleet transaction misses a concurrent order (ADR 0029 decision 2).
- **T001 and the test fixtures** fill the copies and the projection as if the publish jobs had run.
- **Tests:**
  - integration (`WarehouseCopyTests`): the publish job fills both copies and an older event never overwrites a newer one; the copies are read-only; the user form offers only active hubs; SS500 from the API and from the trigger (reading, machine move); a draft and a cancellation reach the projection; the Fleet publish job fills it and a late event never reopens a record;
  - unit: the hub references of an order and their outbox round trip;
  - SQL: T01 +3 (the guard and the missing-hub rule), T03 +6 (read-only copies and projection, apply functions limited to the owning logins), 153 assertions.
- **Golden access matrix:** unchanged.
- **Breaking changes:** SQL only, see the CHANGELOG.

**7i is split into four PRs (28 November 2026),** each green and merged before the next: **7i1a** parts on the shared catalogue mechanism (API, database, permissions); **7i1b** the parts screen and part responsibles; **7i2** the analogue rework (C2, ADR 0027) with CSV; **7i3** analogues on a service order's kit shortage, read-only. All belong to #162.

**As built, 7i3 (closes #162):**
- **Direct analogues of short parts, read-only:** `GET /parts/{id}/direct-analogues?warehouseId=` and the batch form `GET /direct-analogues?partIds=…&warehouseId=` (`Inventory.Stock.View`).
  - They return the direct interchangeable links and the current successor (the end of the supersession chain), never indirect group members, because transitivity is a forecasting assumption (ADR 0027), not confirmed compatibility.
  - `available` is on hand minus reserved at the hub.
  - Archived parts are left out.
- **Service order screen:** under the kit, for every short line, the page shows the stand-ins and their availability at the order's hub, from one batch request.
  - This is UI composition through the gateway; the Fleet service never calls Inventory.
  - Nothing is substituted: substitution in reservations is #220.
- **Archive rule (product owner):** a part that is another part's successor, or has interchangeable links, cannot be archived (SS501 with the reason, in the API guard and in `trg_part_catalogue_guard`, `inventory/0024`). An old, superseded part may be archived. Recorded in ADR 0027.
- **Tests:**
  - integration: direct only (an indirect group member is left out), the successor at the end of a two-step chain, 10 on hand − 4 reserved = 6, batch order; the archive rule in the API and the database, with the superseded part still archivable;
  - bUnit: a short line shows its stand-ins from one request for the order's hub; a fully reserved kit asks nothing.
- **Breaking changes:** none (additions only).

**As built, 7i2b (part of #162; ADR 0027 decision 7):**
- **CSV of links:** `GET /part-analogues/csv/template`, `GET /part-analogues/csv` and `POST /part-analogues/csv?dryRun=`, in the shape of the catalogue CSV endpoints, so the shared CSV panel works unchanged.
  - A row names a pair by brand and OEM number (`valid_from` and `note` optional).
  - It creates the link, or updates the factor, date and note of the same link.
  - An import never removes or retypes a link, because both need the user's reason (`RETYPE` row error).
  - Rows are checked against the existing links and the earlier rows with the API's rules. Errors name the line, column and rule: `UNKNOWN_REF`, `ARCHIVED`, `INVALID`, `DUPLICATE`, `RULE`, `RETYPE`.
  - The 5 % gate and the rolled-back dry run are those of every catalogue.
  - The export imports back unchanged.
- **Screen:** an analogues panel in the part editor, below the responsibles:
  - links seen from the part, its group and its supersession chain;
  - linking by part autocomplete, relation (interchangeable, replaces, replaced by) and factor;
  - a removal whose confirmation asks for the required reason;
  - the analogue CSV panel below the parts list.
- **Tests:**
  - integration: a preview with an error of each kind writes nothing; a clean file applies; the export round trip;
  - bUnit: links, group and chain; a removal without a reason sends nothing; read-only without the edit permission;
  - e2e green.
- **Breaking changes:** none (additions only).

**As built, 7i2a (part of #162; ADR 0027):**
- **Schema:** `catalog.part_analogue` gets a surrogate id, `link_type` (existing links became supersessions), note and audit columns.
  - One link per pair (`least`/`greatest` index); one successor per part (partial unique index).
  - `trg_part_analogue_rules`: self-link, duplicate pair, second successor and supersession cycle raise SS502; an archived part raises SS500. It is serialised by an advisory lock; the integration test races two writers.
  - The views follow ADR 0027 decision 5: `v_part_successor` resolves each part to the end of its chain, `v_part_analogue_group` gives its connected interchangeability component, and `v_part_demand_key` applies both in that order.
- **API:**
  - `GET /parts/{id}/analogues`: the links seen from the part, its group and its chain;
  - `POST /part-analogues`, `PUT /part-analogues/{id}` and `POST /part-analogues/{id}/remove`, with `Inventory.Part.Edit`.
- **Reason:** retyping or removing a link needs the user's reason, which the API contract requires (`400 Inventory.ReasonRequired`). `AuditReason` only passes that text to the audit inside the transaction.
- **Why a POST action for remove:** the catalogue convention for state changes; DELETE bodies get dropped; a reason in a URL would land in logs.
- **Tests:**
  - unit tests of `AnalogueRules`;
  - integration: both directions, group, chain, every SS502 rule, the concurrent cycle race, reasons in the audit, the mixed case (A ≈ B, A → C: the demand key sums to the total), archived part;
  - T01 +4 (144 assertions);
  - upgrade from v0.6.0 green.
- **Breaking changes:** the table shape, for SQL writers only (CHANGELOG).

**As built, 7i1b (part of #162):**
- **Parts screen:** the Inventory page lists the parts catalogue on the shared components (search, archived switch, history). For planners and administrators it adds the editor:
  - brand and OEM number are fixed after creation;
  - category and unit come from the new read endpoints `GET /part-categories` and `GET /units-of-measure` (`Inventory.Part.View`);
  - the manufacturer can be cleared here;
  - the responsibles panel sits below the editor.
- **Part responsibles:** `catalog.part_responsible` is the fourth kind of the shared pattern (3.7), with `GET/PUT /parts/{id}/responsibles`.
  - Roles: product specialist and buyer, which give no rights, so `Inventory.Part.Edit` is enough and nothing goes to Identity.
  - The permission is also checked in the database (SS301).
  - Responsibles block archiving with a reason in both the API and the database guard, so the two list the same four conditions (#215 rule).
  - The responsibles code takes `long` record ids, because part ids are `bigint`.
- **Tests:**
  - integration: buyer named, no Identity event, keeper refused, archive blocked; reference lists;
  - bUnit: list, editor with brand and number fixed, the shared validator, keeper read-only;
  - T03 +1 (140 assertions);
  - e2e selectors moved to the shared grid;
  - the API documentation table and the drift guard cover the new routes.
- **Breaking changes:** none (additions only).

**As built, 7i1a (part of #162):**
- **Parts catalogue:** `/api/v1/inventory/parts` uses the shared mechanism (ADR 0025):
  - the code is the OEM number, the name is the description (up to 300 characters);
  - lookup, create, update, archive, restore and history;
  - the list replaces the former search. Its rows keep the former fields, so pickers are unchanged; they gain the reference ids and codes, the manufacturer, the archive flag and the version.
- **What stays outside the shared mechanism:**
  - `GET /parts/{id}` keeps the part with its stock per warehouse;
  - the bulk import keeps its own pipeline.
- **Shared mechanism, extended:**
  - `CodeScope`: a code may be unique within a scope (parts: per brand);
  - `MapDetail`: a catalogue may keep its own detail route;
  - `Publish` became asynchronous with the services, because a part's snapshot needs codes from the database.
- **Brand:** part of the key; a write naming another brand is refused (422 `Inventory.PartBrandFixed`).
- **Archiving:** `is_active` is replaced by the archive columns, one meaning (plan 2.1). This takes three migrations, ordered by `[MigrationDependsOn]`:
  1. Inventory `PartsAsCatalogue` adds the columns, backfilled from `is_active`.
  2. Reporting `PartArchiveInDataQuality` repoints `mart.v_data_quality`.
  3. Inventory `DropPartIsActive` drops the column.
- **Database rules** (`trg_part_catalogue_guard`):
  - an archived brand or manufacturer cannot be chosen (SS500);
  - a part with stock on hand or reserved cannot be archived (SS501).

  `DatabaseErrorMapper` maps SS500 and SS501. The parts import treats an archived brand as unknown (UNKNOWN_REF).
- **API archive guard:** stock per hub, open transfers and kit holds, each listed as a reason. Part responsibles come with 7i1b.
- **Events:** every write publishes `PartCatalogChanged`, so Fleet's part copy follows.
- **Permissions:**
  - `Inventory.Part.Create`, `.Edit` and `.Archive` (codes 64–66), for Administrator, Inventory planner and the Superadministrator;
  - granted through `iam.grant_default_permission`, the first use of #211;
  - the golden matrix gains only these three rows.
- **Tests:**
  - integration: unique per brand, reaches Fleet, manufacturer cleared in the editor, brand fixed, archived manufacturer refused, stock blocks archiving, keeper refused;
  - unit tests of `Part`;
  - T03 +2: the database rules hold for the application login, so the SQL suite has 137 assertions;
  - the upgrade from v0.6.0 is green.

**After 7h, responsibles permissions in SQL:** the endpoints already required `Inventory.Brand.ManageAssignments`, `Inventory.Warehouse.ManageAssignments` and `Inventory.Manufacturer.Edit`, but the tables had only plain grants. A statement trigger (`inventory/0019_assignment_permissions.sql`) now requires the same permission from the session (SS301), with the table owner exempt for migrations and seeds. A brand-manager assignment carries approval rights, so an inventory planner may edit the brand record but neither the API nor the database lets them assign its responsibles (integration test and T03).

**After 7h, editable seeded roles (product owner, 28 November 2026; ADR 0028 amendment):**
- **Roles:** seeded roles were already editable through the API, and the roles screen allowed ticking their permissions. Only the locked Administrator and Superadministrator roles are read-only. What was missing:
  - renaming and describing a role on the screen;
  - **Reset to default** (`POST /roles/{id}/reset`, back to the shipped `DefaultRoles` bundle, audited, with the SoD and own-role rules);
  - **Copy role** (`POST /roles/{id}/copy`, any role but the Superadministrator).
  - `RoleSummary` gains `HasDefault` and `IsDefault`, and the screen marks a seeded role "Changed from default".
- **Positions:** positions other than the locked Superadministrator were already renamed and had their role template changed on the screen, and a change rotates the employees' stamps. Two gaps are fixed:
  - The template offered only the six seeded roles, so new roles and copies could not be chosen. It now lists every active role by name, never the Superadministrator.
  - The locked position showed edit buttons that the server refused. `PositionSummary` now has `IsLocked`, and the screen shows the lock instead.
- **Tests:**
  - **Session refresh:** a renamed position with a changed template ends its employees' sessions within 30 s, and their next sign-in carries the new roles.
  - **Matrix:** an edit of the planner role followed by "Reset to default" gives exactly the golden matrix.
- **Upgrade grants (#211, follow-up PR):** a permission migration calls `iam.grant_default_permission`, which audits the grant as the system user ("granted by upgrade <version>") and marks a customised seeded role "Changed by upgrade" until an administrator confirms it. 7i1 is the first migration that uses it.

**As built, 7h4 (closes #161):**
- **Manufacturer responsibles:** `catalog.manufacturer_responsible` is the third record kind of the shared responsibles pattern (3.7), alongside brands and warehouses. It is audited, with `GET/PUT /manufacturers/{id}/responsibles`, and the responsibles panel appears in the manufacturer editor.
- **Rights:** its one role, `ACCOUNT_MANAGER`, grants no rights. So the catalogue's edit permission is enough to change it (no ManageAssignments), nothing goes to Identity, and the golden matrix is unchanged.
- **Archive guard:** a manufacturer with responsible employees cannot be archived (SS501), as for brands.
- **Not built:** part responsibles (3.7) wait for the parts catalogue on the shared mechanism, and supplier responsibles for the supplier catalogue (7k).

**As built, 7h3 (part of #161):**
- **Manufacturer catalogue:** `/api/v1/inventory/manufacturers` (code, name, optional country and website) on the shared mechanism, with CSV and a Manufacturers tab. A manufacturer with active parts cannot be archived (SS501). Nothing is published, since only Inventory uses manufacturers.
- **Permissions:** `Inventory.Manufacturer.View` (60) for every role that sees parts, and `.Create`, `.Edit`, `.Archive` (61–63) for Administrator, Inventory planner and the Superadministrator. The golden matrix gains only these rows.
- **Parts:** `catalog.part.manufacturer_id` (nullable FK). T001 seeds three makers and gives John Deere's oil filters to MANN+HUMMEL.
- **Parts import:** an **optional** `manufacturer_code` column. The shared CSV reader learned optional columns, so old files import unchanged. An unknown or archived code is a row error (UNKNOWN_REF, counted by the 5 % gate), and an empty or missing code keeps the stored manufacturer, so a file cannot clear it: a part's manufacturer is removed in the part editor (parts CRUD, 7i). The import page and the API description say so. The template and export end with the column.

**As built, 7h2 (part of #161):**
- **Brand catalogue:** `/api/v1/inventory/brands` uses the shared mechanism, with CSV (`code,name,country_code`). Its paged list replaces the read-only list of PR 7d. The web client's brand list and the responsibilities page use it, and the Inventory area has a Brands tab.
- **Permissions:** `Inventory.Brand.Create`, `.Edit` and `.Archive` (codes 57–59), held by Administrator, Inventory planner and the Superadministrator. The golden matrix gains these three rows, and every existing entry is identical.
- **Publishing:** every write publishes `BrandCatalogChanged` in its transaction (new `CatalogDefinition.Publish` hook, also for an applied CSV import; a dry run publishes nothing), so Fleet's and Identity's copies follow.
- **Archive guard:** archiving a brand with active parts or responsible employees is refused with SS501 and the reasons.
- **Moved to 7h3:** manufacturers (`catalog.manufacturer`, `part.manufacturer_id`) and the manufacturer column of the parts files. That column changes the parts CSV header, which the bulk import requires to match exactly.

**As built, 7h1 (part of #161):**
- **The move:** `ref.brand` becomes Inventory's `catalog.brand`. One script (`inventory/0016_brand_move.sql`) moves the table, so ids, rows, grants, foreign keys and views are kept. The table gains the master-data columns, triggers and grants, and the two staging validation functions read it there. The Platform model drops the entity without SQL.
- **Golden access matrix:** byte-identical.
- **Upgrade:** the `upgrade` step migrates the v0.6.0 database with demo data across the move with all 8 brand ids and every dependent row unchanged.
- **Read-only copies with the same ids:** `fleet.brand_snapshot` (the machine card view and Fleet's lists read it) and `iam.brand_snapshot` (the user list's codes, and the user form, which offers only active brands).
  - No login may write them. `fleet.apply_brands` / `iam.apply_brands` (SECURITY DEFINER, newest event wins) is the only write path, called by the `BrandCatalogChanged` consumers.
  - `inventory.brand-catalog-publish` backfills them. T001 and the test fixtures fill them as if it had run.
  - Fleet's foreign key to the brand table is gone.
- **Archived brands:** assigning responsibles to an archived brand is refused (SS500), and clearing them stays possible.
- **Runner:** older migrations that name `ref.brand` (Fleet's initial FK and view, Reporting's transitional views) must run before the move on a fresh database. `BrandMove` declares them with `[MigrationDependsOn]`, so no applied migration changed.
- **In 7h2:** the brand catalogue's endpoints, permissions and screen, archiving with the SS501 guard (active parts, active assignments), and manufacturers.

**As built, 7g (#160):**
- **One CSV reader and writer** (`SmartSpare.Infrastructure.Csv.CsvFile`). The parts and demand-history import uses it through a thin wrapper, so its error codes are unchanged.
- **Catalogues:** a catalogue opts in with a `CatalogCsv` part of its definition (columns, row to write, record to row, example). `MapCatalog` then adds:
  - `GET …/csv/template` and `GET …/csv` (export of the active records, which imports back unchanged);
  - `POST …/csv?dryRun=`: upsert by code, DUPLICATE, ARCHIVED and INVALID row errors, unchanged rows not written, and the 5 % gate.
- **The dry run is the import, rolled back.** It runs in one transaction, is saved so the database checks answer too, and is committed only when it is not a dry run and within the gate. A test shows that the preview's counts equal the commit's.
- **Rights:** the import needs both the edit permission (the endpoint's single policy) and the create permission (checked in the handler, 403).
- **Parts and demand history:** `POST /imports?dryRun=true` uses a savepoint inside the command's transaction, so the batch, its rows and the load roll back and the file is not recorded as imported. Also added: `GET /imports/template` and `GET /imports/export`.
- **Web:** a `CsvPanel` on `CatalogPage` (`HasCsv`) with the template and export links, a dry-run preview table, and Apply only within the gate. It is on the adjustment reasons page.
- **Moved to 7h:** the manufacturer column of the parts files, because manufacturers arrive in 7h (#161).

**As built, 7x4 (#192):**
- **Roles screen** (`/admin/roles`, Organisation tab "Roles"): one column per role and one row per permission, grouped by module and searchable. Locked roles are read-only. A holder of `Organisation.Role.Edit` ticks permissions and saves one role with its version, or creates a role. A refusal (separation of duties, the own role, a stale version) is shown with its reason, and the pending change is kept.
- **Effective rights with origin** on the users page: each account lists its permissions as "permission ← role ← position".
- **Live propagation:** a role edit rotates its holders' stamps, so their sessions end at the next session check (within 30 s) and the next sign-in carries the new bundle. The BFF's role → permission map now ages on the registered `TimeProvider` (stage 6 lesson), and a host test moves the fake clock to prove it.

**As built, 7x3b (#191):**
- **The Superadministrator** is a locked position (`iam.position.is_locked`) whose locked role holds every permission. The reader returns the whole catalogue for it, so permissions added later are included.
- **Refused:**
  - editing or archiving the position or the role (422);
  - putting the role in any other template (422 `Identity.SuperadministratorRole`);
  - moving anyone into or out of the position unless the caller is a superadministrator (403 `Identity.SuperadministratorOnly`), and never oneself (403 SS301);
  - removing, deactivating or anonymising the last active one (409 `Identity.LastSuperadministrator`).
- **Demo data:** `superadmin.smartspare` (E0013), with its password from the new Aspire parameter `superadmin-password` (`SMARTSPARE_SUPERADMIN_PASSWORD`); the Key Vault secret comes with stage 10 (#85).
- **Tests:** T03 shows that it holds every permission and writes at every hub, but stays bound by the four-eyes rule (SS301) and the ledger (SS200). The golden matrix gains this user only.
- **Not built:** the log-based Grafana alert on its sign-in, which is not a one-line change (no sign-in log event exists yet), filed as #199.

**As built, 7x3a (part of #191; 7x3 is split as stage 6 split its large PRs, and 7x3b adds the superadministrator with its guards):**
- **Roles as data:** `Role` is an aggregate holding its permissions, with lock and archive flags. The API under `/api/v1/identity/roles` lists, reads (ETag), creates, edits permissions (If-Match), archives and restores roles; `/permissions` serves the catalogue. Permissions `Organisation.Role.View` and `.Edit`.
- **Locked Administrator:** the built-in Administrator role cannot be edited or archived (422).
- **Separation of duties:** the `DutyConflicts` list (first pair: `Procurement.PurchaseOrder.Create` + `Procurement.Supplier.Edit`) is checked for a role and for every position whose template holds it, and for position templates (409 `Identity.DutyConflict` with the pair). `Procurement.Supplier.Edit` joins the catalogue now, held only by Administrator by default; the golden matrix gains this one row.
- **No self-granting (403 SS301):** editing a role you hold; editing your own position's template; moving your own employee to another position; changing your own rights-bearing brand or hub assignments.
- **Archive rules:** a role in a template cannot be archived (409 SS501), and an archived role cannot be put in a template (422 SS500).
- **Refresh and audit:** a permission change rotates the stamps of every account whose position holds the role; `iam.role` and `iam.role_permission` are audited. Position templates accept any well-formed role code, because roles are data.

**As built, 7x2 (#190):**
- **SQL checks:** `util.require_permission` and `util.current_app_permissions` read `app.user_permissions`, which the interceptor now sets with the request's permissions. The 17 business functions were redefined from their latest definitions with the permission their endpoint requires, generated by script into one new file per module (applied scripts untouched).
- **Hub check:** `util.require_hub` opens every hub for `Organisation.Scope.AllHubs`.
- **Tests:** `PolicySqlPermissionParityTests` (the renamed parity test) compares exact permission names. T03 adds two assertions: the ADMINISTRATOR role code alone opens no hub, and no business function calls `util.require_role` any more. The SQL test helpers derive permissions from the role bundles.

**As built, 7x1 (#189):**
- **Permissions:** 55 permissions in code (`Permissions`), `iam.permission` and `iam.role_permission` seeded from them, `PermissionPolicyProvider`, and every endpoint, page and menu entry on permissions. Brand and hub scope are permissions too. Brand scope uses an any-brand variant per action, not one global "all brands" permission, so a brand manager who is also a sponsor stays brand-scoped for transfers, as before.
- **Transport:** permissions are added server-side per request from the role codes (`PermissionClaimsTransformation`, 30-second cache, `IRolePermissions` in process or over HTTP for the gateway). They are never in the cookie. They reach the internal token (worst case 3,062 bytes, budget 8 KB, tested), the client's authentication state and `/bff/me`.
- **Golden matrix:** the endpoint probes, roles, brands and hubs are identical; the rows are now permissions. The superadministrator follows in 7x3 together with its guards, so that no window lets an administrator move into that position.

**As built, 7f2 (#187):**
- **Components in `Features/MasterData`:** `CatalogClient` (any catalogue route), `CatalogPage<T>`, `CatalogEditor`, `ArchiveAction`, `HistoryPanel` and `CatalogAutocomplete`, used by the adjustment reasons screen (`/inventory/adjustment-reasons`, a new Inventory tab).
  - `CatalogPage<T>` has search as you type, the archived switch, paging, and cards below `sm`.
  - `ArchiveAction` asks for confirmation and lists the SS501 reasons, which the client now reads from the problem details.
  - `HistoryPanel` shows "Rasa K. changed it", each field old → new, with older changes on request.
  - `CatalogAutocomplete` offers active entries only and is a combobox for keyboard and screen readers.
- **Deviation from 2.7:** the editor is an **inline panel** above the list, as on the existing organisation screens, not a dialog that turns into a full page on phones. It is full width on a phone and needs no viewport detection; a 409 shows the current version with a notice.

Total: 3 S, 15 M, 9 L (7x1–7x4 added at the second checkpoint) ≈ 14.75 PR-days of nominal effort in 9 calendar days.

---

### 12.1 Found during the stage

| PR | Finding | Kind | Fix |
|---|---|---|---|
| #273 | **The demo data broke the brand scope the API enforces.** T001 handed recommendation decisions round-robin to the brand managers, whatever the part's brand, so it approved transfers no brand manager may approve. The API never ran this path, so nothing noticed. Once the database checked the brand scope (#53), loading the demo data failed. | integrity | Each brand's manager decides that brand's recommendations, and the planner (who holds "any brand") decides the rest. |
| after #273 | **Allowlist entries that did nothing.** Twice a regex word boundary reached `tools/schema_diff.allow` as a backspace, a valid regex that never matches. A note in session memory protects only the next session, not the build. | test design | The schema diff refuses an entry with a control character or one that does not compile, and an entry that matches no difference. 27 stale entries were removed. |
| 7o2 | **Two #53 assertions passed for the wrong reason.** The demo data never filled Procurement's part copy, so every purchase-order line had no brand (-1) in the SQL suite, and the urgent order the assertions picked had been released automatically at submit since 7o1b, so the subquery returned NULL. `util.require_brand_scope` refuses an empty brand set before the order is looked up, so the expected SS301 came anyway: "a brand manager cannot cancel a purchase order of another brand" proved nothing. Found when return to draft, checked by the status after the scope, refused a brand manager's own JD order. | test design | T001 fills `procurement.part_snapshot` as if the part publish job had run. The assertions use an open order with a CLAAS line, guarded by an assertion that such an order exists. |
| after 7o2 | **The rule behind the finding above** (product owner, 30 November 2026): every SQL assertion that expects a refusal first asserts that its fixture exists and is in the expected state. | test design | `pg_temp.expect_error` and `expect_error_containing` take the fixture condition as a required first argument, so a refusal without one cannot be written; `expect_denied` covers only PostgreSQL's own privilege refusal, which comes before any row is read. All 128 refusals of T01–T03 now state their fixture (41 are privilege refusals); every fixture held, so no other assertion had passed for the wrong reason. Five checks that a trigger or function raises as 42501 were moved from the privilege form to fixtures. |
| #280 (CI) | **Flaky integration seed.** `FleetSeed.MachineAsync` drew a random six-digit customer code, which can meet a demo customer or another test's seed; CI failed once on `uq_customer_code` in an unrelated test. | test design | The seed draws a new code when the code is taken (only on that constraint, at most ten tries). |
| 7q1 | **Readers placed in Features, unnoticed.** ARCHITECTURE_DECISIONS section 3 puts read-only query handlers and read models in Infrastructure, and Inventory, Fleet and Identity follow it (`Infrastructure/Queries`: `TransferQueries`, `StockQueries`, `PartQueries`, `FleetReadModels`, `UserQueries` and others). Nothing enforced it: 7q1 first put the goods-receipt reader in Features and its EF read model in Domain, and nine older readers (seven in Procurement from 7k and 7o, `WarehouseRouteHandler`, `LookupMachineServiceWorksQueryHandler`) sit in Features too. Only the coverage figure showed it (73.7 % before the move, 74.3 % after). | architecture | 7q1 moves its reader and read model to Infrastructure and keeps their two decisions (the page bounds, the receivable statuses) as pure, unit-tested `GoodsReceiptRules` in Domain. `ReadModelPlacementTests` now fails on any query handler outside Infrastructure. The nine older ones are a shrinking exception list, tracked in #285; their move will raise the figure and is reported as a move, not as new tests. |
| #53 fix (before 7o2) | **Security fix, the fourth "API checked, database did not" after #186, #210 and #232.** Brand scope was checked only by the API (`BrandScopedActionHandler`). `inventory.approve_transfer` and `cancel_transfer`, and `procurement.approve_purchase_order` and `cancel_purchase_order`, checked the permission but not the brands. A brand manager reaching them past the endpoint could approve or cancel documents of any brand, and the session context did not carry the brands at all. The demo data did exactly that: it handed recommendation decisions round-robin to brand managers whatever the part's brand. Found while designing the brand scope of 7o2. | security | The session context carries `app.brand_ids` (the `ss:brand` claims). `util.require_brand_scope(any_brand_permission, brand_ids)` repeats the API's rule and sentence (SS301). The four functions call it with their line brands; purchase orders resolve brand ids through Procurement's new brand copy (`BrandCatalogChanged`). Tests: T03 +4, `BrandScopeParityTests` (403 and the same sentence on both sides), and an architecture guard that fails when a brand-scoped action's SQL function lacks the call. Forecasting's decision is listed as pending stage 8. The demo data lets each brand's manager decide. The golden matrix is identical. Closes #53. |
| during 7n2b | **Flaky bUnit test, third case: the guard missed an assignment.** `OrganisationPagesTests.The_template_offers_every_active_role…` failed once in 5 runs of the bUnit project. It clicked `FindAll(...)[0]` and then read the template with `var template = page.Find(...)` after a blank line; the `TestStyleTests` pattern only knew a `Find` straight on the next line, so the same race also hid in `UserPagesTests`. | test design | Both tests wait (`WaitForAssertion` on the template's content, `WaitForElement` for the permissions); the guard also catches an assignment after blank lines, with a self-test; 20 runs of the bUnit project in a row green (194 tests). |
| 7n1b | **Guard parity, "API checked, database did not".** A service order for a decommissioned machine was refused only by the API (SS102); the reading trigger and the due calculation kept drafts away, but any application login could insert an order for a decommissioned machine straight into `fleet.service_order`. Found while adding the archived-customer rule. | integrity | `fleet.trg_service_order_machine_active` raises SS102 with the API's sentence for writers that are not the table owner; T03 and the parity test assert it. |
| 7n1a | **An archived hub could still receive transfers.** Archiving a warehouse does not archive its routes, and transfers checked only the route, so an active route led to an archived hub in the API and the database. | integrity | Transfers check both hubs in the API and the database (`trg_transfer_order_warehouses_active`), with the shared SS500 sentence. |
| #186 | **Security fix.** The rights projection (`iam.employee_responsibility`, `iam.responsibility_source`) was writable by `app_write`, so every application login, including the Inventory and Fleet service logins, could change anyone's brand scope and hubs directly. 1.7 asked for exactly this T03 test, and 7d did not deliver it. | security | Direct privileges revoked; `iam.apply_responsibilities` (SECURITY DEFINER) is the only write path, executable only by the logins that host Identity; T03 +4; the privilege self-check flags direct writes. |
| #210 | **Security fix, the second "API checked, database did not" finding after #186.** The responsibles endpoints required `Inventory.Brand.ManageAssignments`, `Inventory.Warehouse.ManageAssignments` and `Inventory.Manufacturer.Edit`, but `catalog.brand_responsible`, `inventory.warehouse_responsible` and `catalog.manufacturer_responsible` only had plain INSERT and DELETE grants to `app_write`. Any application login could therefore write a brand-manager assignment, which carries approval rights, without the permission. | security | A statement trigger requires the endpoint's permission from the session (`util.require_permission`, SS301), with the table owner exempt for migrations and seeds; integration test (a planner edits a brand but cannot assign its manager) and T03 +3. Rule for the rest of the stage: every new write path gets a T03 assertion next to its endpoint test. |
| #214 | **Guard parity.** The API refused to archive a part with stock, open transfers or kit holds, but the database only with stock. Because documents cannot use archived entries (SS500), a part archived outside the API with an open transfer or a kit hold would make the receipt or the issue fail later. | integrity | `trg_part_catalogue_guard` raises SS501 for all three conditions with every reason in the API's words (`inventory/0021_part_archive_guard_parity.sql`); T03 +2 with a helper that checks the message. Rule: a catalogue's archive guard and its database guard list the same conditions. |
| #214 | **Hand-ordered migration test.** `AccessMigrationTests` repeated the runner's cross-module order by hand and broke on the next cross-module migration (the part archive steps). | test design | It now applies `DatabaseMigrator.Plan` (catalogue order and `[MigrationDependsOn]`) up to the step it inspects. |
| #214 | **API documentation drift.** The endpoint table of API_DOCUMENTATION.md had fallen behind (brands, manufacturers, roles, the new parts catalogue were missing or shorthand). | docs | Rewritten with absolute operations; `ApiDocumentationTests` fails when a generated operation is missing from the table or the table names one that does not exist. Breaking API changes go into the CHANGELOG as they merge (until 10 December). |
| 7j2a | **Code protection gap.** `app_admin` had UPDATE on the whole `inventory.warehouse` table since `inventory/0004`, so an administrator session could change a hub code in the database, which the product owner's rule forbids for everyone. | security | Table-wide UPDATE revoked; `app_write` and `app_admin` get UPDATE on every column but `code` (`inventory/0027`); T03 asserts 42501. |
| #232 | **Security fix, the third "API checked, database did not" finding after #186 and #210.** Catalogue endpoints required their Create, Edit and Archive permissions, but the tables accepted the same writes from any application login past the endpoint: the Inventory catalogues (adjustment reasons, brands, manufacturers, parts, warehouses, routes, found in 7k2) and, found by the new guard, Identity's positions, employees and roles with the position-role and role-permission links behind them (rights-bearing). | security | One platform row trigger `util.trg_require_write_permission` (create, change, archive permission per table; only the table owner exempt) on every catalogue table; a T03 assertion per catalogue; a T03 guard (with a self-test) fails when an application role may write a table with archive columns that lacks the trigger, so the next catalogue cannot repeat it. A parts import now also needs the part permissions in the database; the roles screen warns when an import permission lacks them. |
| #232 | **"No session user, so allowed."** The supplier permission trigger of 7k2 let a session without an application user (`app.user_id` unset) write suppliers and contacts, so any application login could bypass the permission by not setting the session context. | security | Replaced by the platform trigger, which exempts only the table owner; a T03 assertion refuses a write without a session user. |
| 7m2 | **Kit FK to the part copy broke SQL writers.** 7m1 gave `fleet.service_work_part` an FK to `fleet.part_snapshot`. The demo data writes plan kits about 500 lines before it fills the copy, and between services the copy may lag the catalogue, so converting plan kits into works failed. | design | The FK is dropped (the old plan kit table never had one); the active-part check reads the copy when it has the part and exempts the table owner, as the permission trigger does. |
| 7m2 | **A new column without its column grant.** `app_write` has column-level UPDATE grants on `fleet.service_work`; the new `norm_hours_review` was not granted, so saving a work marked for review failed with 42501 (403). The integration test that confirms a converted work found it before the PR. | correctness | `GRANT UPDATE (norm_hours_review)` in `fleet/0021`. Rule: a new column on a table with column grants gets its grant in the same script. |
| after #260 | **Flaky bUnit test, second case: the #257 fix was too narrow.** A new run of 20 found `OrganisationPagesTests.A_refused_template_change_shows_the_servers_sentence` failing once (`save-position` not found). #257 had fixed the click-then-find pattern only in the six catalogue page tests; the same pattern was in 27 places in nine test files (positions, roles, responsibles, analogues, transfers, service orders, suppliers, warehouses, the catalogue components). | test design | Every lookup right after a click waits for the element (`WaitForElement`); `TestStyleTests` scans the bUnit sources and fails on a `Find` right after a `Click()`, with a self-test; 30 runs of the bUnit project in a row green (182 tests). Lesson: fix the pattern everywhere and guard it, not only where it was seen. |
| after #255 | **Flaky bUnit test.** `BrandsPageTests.The_list_shows_code_name_and_country_and_a_planner_creates_a_brand_with_the_shared_validator` failed 2 times in 20 runs of the bUnit project (seen once, unnamed, during 7l3a). The test clicked "New" and looked for the editor at once, but bUnit's `Click()` is not awaited, and when the click lands while the grid's server-data load is still re-rendering, the editor appears a moment later. The same click-then-find pattern was in five other catalogue page tests. | test design | Every catalogue test waits for the editor (`WaitForAssertion`) after clicking New or Edit, and the anonymise test waits for its confirmation; 20 runs in a row green. Rule: after a click that re-renders, wait for the result instead of finding it at once. |
| after #252 | **The parts history never answered, and nothing called every endpoint.** Since 7i1, `GET /api/v1/inventory/parts/{id}/history` answered 500, because `catalog.part` was never added to `audit.history_table`. The new endpoint smoke test found it on its first run; that test exists because of the contact-list bug below. | correctness, test design | `inventory/0032` allow-lists the table. `EndpointSmokeTests` calls every GET of the generated OpenAPI documents as the Superadministrator on demo data, with path and required query parameters from real rows, and fails on any 5xx and on a parameter it cannot fill. It runs in CI's integration job. |
| 7l1c | **The contact list never answered.** `GET /api/v1/procurement/suppliers/{id}/contacts` sorted after projecting into the positional `SupplierContactDto`. EF cannot translate that, so the endpoint failed with 500 for everyone since 7k2. No test listed contacts. | correctness | The query sorts the entities before the projection; `SupplierCatalogTests` now lists contacts (masked and unmasked). |
| #251 (fix after #250) | **Integrity fix, deadlock between the kit-hold expiry and completions.** The stage 6 rule says to lock every `stock_balance` row first, in (part_id, warehouse_id) order. `reserve_service_kit` and `issue_service_kit` follow it, but `expire_soft_reservations` and `release_service_kit` locked the reservation rows first, and `trg_stock_reservation_sync` then updated the balances. The expiry job racing completions could therefore deadlock (40P01), seen intermittently in `KitExpiryTests.Expiry_racing_a_completion_expires_or_consumes_each_hold_never_both`. The function's comment claimed the same order. | integrity | `inventory/0031`: both functions lock the balances of the holds they change first, in the same order, and change only holds whose balance they locked. Every kit function now takes balance then reservation. |
| #246 (fix after 7l1a) | **Security fix (personal data), personal data readable by the reporting role.** "app_read: business data yes, personal data only masked" held for `iam.employee`, but the employee copies of Inventory (7j1c), Procurement (7k2) and Fleet (7l1a) granted `app_read` the whole table, display names included, and so did the supplier contacts (7k2) with name, job title, e-mail, phone and note. The privilege self-check listed only iam's columns and counted only table-wide grants, so it pushed modules towards granting everything. Found while designing customer masking (14.5). | security | Column grants without the personal columns for `app_read`; the logins that host each module read the whole rows through `app_write`; `procurement.v_supplier_contact_masked`; the self-check accepts column grants and lists every module's personal-data columns, `fleet.customer.name` included before 7l1b adds it; T03 +5. |
| 1 Dec (during 7s2) | **A tap on Post receipt was lost.** In the procurement scenario the keeper's tap on Post at the dock sent nothing about half the time: no request, no busy state, no console error. The scenario had passed on 30 November, when the demo data had no other open line, so the keeper did not tap Skip first. Measured: a synthetic click posted 6 of 6, a real pointer click 4 of 10, the same with the ripple off on Skip, All open and Post 10 of 10. During a tap, MudBlazor's ripple (JavaScript changing the button's DOM) can make Blazor WebAssembly lose the click; quick successive taps make it likely. | UX | The goods-receipt screen's buttons have no ripple. The scenario waits after every click (each Skip until its field reads 0, Post until it counts one line), and a write that does not reach its next page now fails with the screen's error, the console errors and the API responses. Whether other screens need the same is tracked in #294 (stage 11). |
| 1 Dec (after 7s) | **Nothing proved the demo data works on another day** (product owner, 1 December 2026). T001 dates everything relative to the day it runs and its guards check the result, but CI only ever loaded it on the day of the run. The review tag `review-2026-12-01` was checked first: its own database and "Load demo data" (T001 at 2,000 SKUs) pass with the database clock at 1, 2, 5 and 10 December 2026, so no new review tag was needed. On `main`, loading T001 on other days found 3 January 2027 (the pre-defence) failing with 4.1 % and 2 January with 10.5 %. Three causes: the history was spread in 30.4-day months but checked in calendar months; machines below their first threshold kept fixed commissioning dates (1 April of their year), so they drifted into overdue; and the fleet itself changed with the date, because the steps before it draw a calendar-dependent number of random values. | test data, test design | T001: the fleet gets its own seed; the history is placed in calendar terms from "today minus one interval" (about 5 % of plans 4-33 days overdue, the rest 4+ days inside, margins for month-length rounding); commissioning dates move with the day the script runs. The share is now 7.0 % of the same 783 plans on every date and at 300 and 2,000 SKUs. Guard: `tools/demo_dates.sh` (step `demo-dates`, CI integration job) loads T001 under libfaketime (`tools/docker/postgres-faketime`, only the running server preloaded) at today + 1, 7, 30, 60 and 90 days and on 2 and 3 January and 16 February 2027; every T001 guard and `mart.v_data_quality` must pass, and a date whose clock did not move fails the step. All pass at 300 and 2,000 SKUs, plus month ends to 30 June 2027. |
| demo refresh | **TRUNCATE bypassed the append-only guards unseen** (product owner, 1 December 2026). The stock ledger, the audit trail and the price history refuse UPDATE and DELETE by row triggers, which TRUNCATE does not fire, and the privilege self-check never looked at TRUNCATE. No application role held it, but nothing would have noticed a grant. | security | `util.v_privilege_findings` reports a TRUNCATE privilege of any application or service role (`reporting/0010`); only the owner holds it, and the demo refresh is the one place that truncates, under the owner role and the demo mark (ADR 0032). |
| demo refresh | **The demo data depended on the planner's row order.** The same T001 with the same seed gave a different dataset after a refresh than on a freshly migrated database: other parts for the same supplier-part ids, other machines for the same VINs' ids. 42 `INSERT ... SELECT` statements and 6 row-by-row calls had no `ORDER BY`, so the plan decided which row drew which `random()` value and which id. TRUNCATE keeps the table statistics, so the plan after a refresh differed. Found by the equivalence test (psql load vs refresh), which the stable-identity requirement asked for. | test data | Every insert and row-by-row call in T001 has an explicit order. `DemoRefreshTests` compares every table (counts, highest id, content) and the named records after two refreshes. |
| demo refresh | **A drafted service order's lines were numbered in the planner's order.** `fleet.create_service_order_draft` inserted the plan's works and kit lines without an order, so the same plan could give its lines different ids, and a different order on screen, depending on table statistics. | integrity | `fleet/0024`: works in service-work order, kit lines in part order. Import errors keep the validation plan's order; nothing refers to their ids, and the test compares them without the id. |
| demo refresh | **The migrations image would not rebuild for a demo-data change.** The MigrationRunner image now embeds T001 and the seed snapshot, but `deploy-migrations.yml` triggered only on the runner, the bootstrap and platform SQL. | delivery | The generator lists `db/testdata/T001__demo_dataset.sql` and `db/demo/**` for the migrations deployment. |
| 1 Dec (during 7s2) | **The demo data broke on a date.** T001's guard that 5-10 % of the generated fleet is calendar-overdue failed on 1 December 2026 with 10.6 %, so the SQL suite, and with it every PR and `main`, went red without any change. | test data | First fix (#293): the service history spread over 105 % instead of 107 % of each interval. **Its claim was wrong**: a one-off probe that shifted the loaded dates, instead of loading T001 on each day, reported 8.7 % on every day to 28 February 2027; the real check below (`tools/demo_dates.sh`) found 3 January 2027 failing at 4.1 %. The causes and the lasting fix are in the next row. |
| 7s2 | **A role without a display name.** The users page showed the Superadministrator's role as "Role Role.SUPERADMINISTRATOR": `Role.SUPERADMINISTRATOR` was missing from the client's resources, because the role is not in `AppRoles.All`. Found in the screenshots of the rights scenario. | UX | The resource exists, and `RoleNamesTests` requires a `Role.<code>` entry for every role code, the Superadministrator included. |
| 7s1 | **A phone layout and the demo data hid problems no test looked at.** The first screenshots of the layout check showed (1) the Procurement and Inventory tab bars, a fixed-height `MudToolBar`, wrapping on a phone so that their second row covered the heading below (FleetTabs had been fixed the same way before), and (2) every purchase order and receipt in the demo data without its hub, because T001 filled Fleet's and Identity's warehouse copies but not Procurement's (added in 7o1a). The automatic checks passed: neither is a horizontal scroll, a hidden primary action or a console error. | UX, demo data | Both tab bars are a wrapping `nav` like FleetTabs; T001 fills `procurement.warehouse_snapshot` as if the publish job had run and counts it in its summary. The screenshots of the layout check are looked at, not only its assertions. |
| 7r1 | **A screen offered what the server refuses.** The supplier contacts panel (7k3d) offered Edit and New to every holder of `Procurement.Supplier.Edit` and never read the `masked` flag. A user without `Procurement.Supplier.ViewPersonalData` got an edit form filled with initials, and saving it was refused by the API and the database (14.7). No data was at risk, but the screen did not reflect the server's rule. Found while checking that the 7r screens reflect the masking rule. | UX parity | The panel takes `MayViewPersonalData`: adding or changing a contact needs it as well as Edit, a masked row offers no edit, and a note names the permission in words (as 14.8 item 4). bUnit test `Masked_contacts_offer_no_form_and_say_why`. |
| 7l2a | **Collation order.** The Superadministrator's permission list came back in the database collation's order, the other roles' in ordinal order. `PermissionCatalogueTests` compared in ordinal order. The first permission names that the two orders sort differently (`Fleet.Machine.View`, `Fleet.MachineModel.*`) broke it. | test design | `RolePermissionReader` orders every list ordinally in memory, and the test compares in ordinal order. |
| #186 | The account kept emptied copies of the employee's name, e-mail and phone (7e deviation). | privacy | Dropped by a forward-only Reporting migration after the masked audit view moved to the employee. |
| #188 | A one-statement save outside the command pipeline runs without a transaction, so the session context is never set and the audit row has no user. | audit | Catalogue writes run in an explicit unit-of-work transaction. |
| #183 | A sign-in that met a concurrent stamp rotation failed with 500. | correctness | The sign-in retries on the fresh row. |
| #195 | **Authorization design.** A single global "all brands" permission would have widened rights: a brand manager who is also a sponsor would have approved transfers of every brand, because the sponsor's unscoped right on purchase orders leaked onto transfers. Found by an existing unit test before it shipped. | security | One "any brand" permission per brand-scoped action (`…ApproveAnyBrand`, `…CancelAnyBrand`, `…DecideAnyBrand`), which reproduces the old per-role rules exactly. |
| 7x1b | **Token growth.** As names, permissions cost about 40 bytes each in the internal token: 3,062 bytes at 55 permissions, an estimated 6.9 KB at 150 (end of stage 7) and over the 8 KB budget near 200. | capacity | Decided before the test failed: stable permission codes and a versioned bitset in the token (ADR 0028); 886 bytes now. |
| #204 | **Upgrade path.** Stage 7's migrations could not upgrade a v0.6.0 database in one pass: the runner applied Identity's `DropLegacyAccess` (step 3 of 1.6) before Reporting's copy (step 2), and the drift guard refused. Development databases never showed it, because they applied the steps PR by PR. | correctness | The runner holds a migration until the other module's migration it depends on has run; no applied migration changed. Each dependency is declared with `[MigrationDependsOn]` beside the migration that needs it, and `MigrationDependencyTests` guards the declarations (existing targets, no cycle, order respected). New check step `upgrade` builds v0.6.0 with demo data and migrates it with every PR (ADR 0020 amendment). |
| 7h | **Brands are read by Identity too** (codes in the user list and form, brand assignment), which plan 3.2 did not cover. | boundary | Product owner, 28 November 2026: `iam.brand_snapshot`, the same pattern as Fleet (read-only, event-fed, ids kept, backfilled by the publish job). Brand assignment refuses archived brands (snapshot flag in Identity, checked again in Inventory); archiving a brand with active assignments is refused with SS501 and the reasons. 7h is split: **7h1** the move, `BrandCatalogChanged` and both snapshots, with the golden matrix unchanged; **7h2** the brand and manufacturer catalogues with their new permissions. |
| 7u | **The supplier file of an exported purchase order was never built.** Plan 5.1 lists export as "sent to the supplier; CSV of the lines for the supplier", and the cut that would have dropped the file (13.3 item 5, 14.4 item 4) never fired. `POST /api/v1/procurement/purchase-orders/{id}/export` only moves the order to `exported`; no endpoint or screen produces the lines for the supplier. Found while drawing the architecture diagram, which now labels the edge "PO export (status)". | scope | Product owner, 1 December 2026: **built before 7w** (14.19 item 4); the cut trigger never fired, so the item was never cut. JSON and PDF go to #302 (`future`). |
| 7t | **The audit trail is never purged.** `audit.purge_expired` (180-day retention, BA 2.8 and US18) exists and is tested in the SQL suite, but no job runs it: no Quartz job in the single host and no cron entry for stage 10, although ARCHITECTURE_DECISIONS section 8 lists the audit purge. | compliance | The job `reporting.audit-purge` (Reporting owns the audit jobs, ARCHITECTURE_DECISIONS section 8), daily through `JobRunner`; `platform/0015` makes the procedure run as its owner and refuse a retention under 180 days, callable by `app_write` and `app_audit` (#316); the cron entry recorded on #85 (14.20). |
| 7t | **Brand and manufacturer archive guards had no database twin.** Archiving a brand or manufacturer with active parts or responsible employees is refused only by the C# guards; the database accepts `is_archived = true`. The fifth "API checked, database did not" after #186, #210, #232 and #53. | integrity | One reason function per table, called by the API guard and a trigger, with T03 assertions (#315), before the next feature PR. |
| 7t | **Two stage 7 commitments were never built:** the T001 and `mart.v_data_quality` checks of section 7 (catalogues non-empty, a primary supplier per active part, analogue rules, demo users' rights), and the OpenAPI example check for the procurement and identity documents (exit criterion 8 is asserted only for inventory and fleet). | scope | Built in stage 7 before 7w (#317). |
| #322 (CI) | **Flaky cleanup in `PurchaseOrderApiTests`.** `DisposeAsync` deleted the test's expected receipts and then its parts while the host was still running; its outbox dispatcher delivered a late `PurchaseOrderReleased`, Inventory added an expected receipt for a test part in between, and deleting the part failed on `fk_expected_receipt_part`. Unrelated to the PR it failed on. | test design | The host is stopped before the cleanup, and the expected receipts are deleted by the test's parts as well as by its orders. |

### 12.2 Status and next steps (handoff after 7i, 28 November 2026; superseded by 12.4)

**Done.** Each PR was merged on green CI and logged on #153:

| Step | PRs | Issue |
|---|---|---|
| 7a–7g | plan, #155–#160, 7x1–7x4 (#195–#202), #203, #204, #206 | #155–#160, #189–#192 closed |
| 7h | #205, #207, #208, #209 | #161 closed |
| After 7h | #210 (assignment permissions in SQL), #212 (editable seeded roles, reset, copy), #213 (upgrade grants audited and marked) | #211 closed |
| 7i | #214 (7i1a), #215 (follow-up), #216 (7i1b), #217 (7i2a, ADR 0027), #219 (7i2b), #221 (7i3) | #162 closed |

**Next: 7j (#163), warehouses and transfer routes** (section 3.1). The product owner's requirements of 28 November 2026 add to the table row and section 3.1:

1. **Code:** the warehouse code is immutable after creation (the shared rule: only an administrator changes a code); the name and the other fields are editable.
2. **Archive guard:** archiving a warehouse is refused (SS501 with the reasons, in the API and the database) while it has any of:
   - stock (on hand or reserved);
   - open transfers (from or to it);
   - kit holds;
   - open service orders;
   - active responsible assignments;
   - machines whose home hub it is.
3. **Writes to a new warehouse:** until a keeper is assigned, only holders of the "any hub" permission (`Organisation.Scope.AllHubs`) and superadministrators may write at it (`util.require_hub` already behaves so). A test proves it.
4. **Routes:** a transfer route cannot be archived or changed while open transfers use it.
5. **Copies in other modules:** Fleet's and Identity's warehouse copies are read-only and event-fed, the same pattern as brands (snapshot table written only by a SECURITY DEFINER apply function, newest event wins, a publish job for the initial fill). This replaces "no event, `IWarehouseQueries` caches" of the 3.1 table for those two modules.
6. **Golden access matrix:** it only gains new rows.
7. **Docs:** OpenAPI, API_DOCUMENTATION.md and the CHANGELOG breaking-changes section in the same PR.

**Decided at the start of 7j (product owner, 28 November 2026; 14.3 item 9).** Requirement 2 asks for database parity, but two of its conditions (open service orders, machines based at the hub) are Fleet's data, and the Inventory database cannot read Fleet's schema (ADR 0003). Option (a) was chosen: an event-fed Inventory projection of Fleet's hub references that both the API guard and the trigger read, plus a Fleet-side guard against an archived hub; the event-lag window is accepted in ADR 0029. Option (b), API-only, was rejected, because the Inventory API cannot read Fleet's schema either. 7j1 builds the copies, the projection and the Fleet-side guard; 7j2 the catalogues and the archive guards that read the projection.

**Remaining:** 7k (#164) to 7w (#176) as in the table above. Follow-ups:
- #218: stage 8 measures `v_part_demand_key` on the demo catalogue and materializes it if slow;
- #220 (future): analogue substitution in reservations;
- #174 (7u): diagrams and data dictionary;
- #199 (future): Grafana alert on superadministrator sign-in.

**1 December checkpoint: review snapshot for the expert reviews (2–10 December).**
1. **README "For reviewers" section**, at the top, through a normal PR:
   - review against the tag `review-2026-12-01`, because `main` keeps moving with stages 7 and 8;
   - how to run it (AppHost, "Load demo data");
   - the demo users table;
   - links to the diploma criteria documents, the API documentation, the ADRs and the CHANGELOG "Breaking changes" section.
2. **Annotated tag `review-2026-12-01`** on a green `main`, after that PR. It is not a release, and the CHANGELOG gets no version.
3. **Report** the tag and the README diff to the product owner, who notifies the experts.

### 12.3 Unit-test coverage plan (product owner, 29 November 2026)

**Why.** Business-logic unit coverage fell from 80.1 % (v0.6.0, 2,983 of 3,722 lines) to 70.6 % (after #237, 5,658 of 8,006). Coverable lines more than doubled, and the new stage 7 code came in at about 62 %, because most of its tests are integration tests.

Uncovered lines grew by 1,609: Inventory +720, Identity +487, Procurement +325. The largest blocks are:
- Identity's employee, position and role administration handlers;
- the Inventory CSV importers;
- the route, analogue and responsibles handlers;
- the Procurement part-supplier and price handlers.

The 2,348 uncovered lines split into:
- about 1,310 lines of orchestration covered by host integration tests;
- 425 lines of Identity administration where rules sit inside handlers;
- 308 lines of domain, validators and contracts;
- 189 lines of CSV row rules;
- 114 lines of catalogue-definition functions.

The rules in SQL (107 functions, 101 triggers) are not in the .NET figure at all; 204 SQL assertions and the concurrency test check them.

**Decisions.**
1. **Targets:** about 72 % at the review tag, at least 75 % at the end of stage 7, at least 78 % at the 15 December freeze. The figure is reported in every PR and log entry.
2. **Gate:** it only goes up, one point below each reached milestone, so an urgent fix during the reviews is not blocked by 0.1 %: 71 after 7k3c1, 74 at the end of stage 7, 77 at the freeze.
3. **Coverage definition (#63) unchanged:** the catalogue definitions are tested in the modules, not `Infrastructure/MasterData`.
4. **Identity rules:** they move into a pure policy class (7k4 and on), an architecture improvement recorded in ADR 0028. The golden access matrix stays unchanged at every step.
5. **SQL suite line:** "Database rules: N SQL assertions + concurrency test" is printed next to the gate output and shown in the README.

**Plan, spread over the remaining PRs.** Each PR brings its own new code in at 80 % or more.

| PR | Unit tests of decision logic | About |
|---|---|---|
| 7k3c1 | CSV row rules of warehouse routes and part analogues | +130 |
| 7k3c2 | Lead-time policy and resolution | new code |
| 7k3d | Catalogue-definition functions; responsibility domain classes | +120 |
| 7k4 | Identity policy, part 1: positions and roles | +100 |
| 7l–7n | Identity policy, part 2: employees and accounts; `Role`, `Employee` and Fleet domain gaps | +150 |
| 7o, 7p, stage 8 | New code; Procurement handler guards | rest |

### 12.4 Status and next steps (handoff after 7k and the review tag, 29 November 2026)

**Done.** Each PR was merged on green CI and logged on #153 (the earlier steps are in 12.2):

| Step | PRs | Issue |
|---|---|---|
| 7j | #223 (7j1), #224 (7j1b), #225 (7j1c), #226 (7j2a), #227 (hub alert), #228 (7j2b), #229 (7j2c) | #163 closed |
| 7k | #230 (7k0, ADR 0030), #231 (7k1), #233 (7k2), #236 (7k3a), #237 (7k3b), #238 (7k3c1), #239 (7k3c2), #240 (7k3d), #241 (7k4a), #242 (7k4b) | #164 closed |
| Security and tooling | #234 (generated deploy workflows marked and checked), #235 (#232: every catalogue write checks its permission in the database) | #232 closed |
| Review snapshot | #243 (README "For reviewers"); annotated tag [`review-2026-12-01`](https://github.com/sgorgun/SmartSpare/tree/review-2026-12-01) on `78d51cf`, `main` CI green | — |

**Quality at the tag:** unit coverage of business logic 73.1 % (6,023 of 8,240 lines), gate 71 %; database rules: 210 SQL assertions + concurrency test. No PR is open and nothing is half-done.

**Remaining: 12 items.** Effort in the plan's sizes (S = 0.25, M = 0.5, L = 1 PR-day):

| Item | Delivers | Effort | Depends on | Never cut because | Fallback cut inside it |
|---|---|---|---|---|---|
| **7l** (#165) | Customers (masked names, anonymisation), machine models, machines CRUD and screens | M | 7h ✓ | user-mandated catalogue | 2: CSV import of machine models |
| **7m** (#166) | Service works with kits; plans, kit view and orders carry works (4.3) | L | 7l | user-mandated catalogue | 4: works on repair orders |
| **7n** (#167) | Documents pick only active entries; SS500 on archived references in every document write | M | 7m, 7k ✓ | documents use active entries | — |
| **7o** (#168) | Purchase orders: domain, API, release by threshold, four-eyes in C# and SQL, brand scope; the line-price rule of ADR 0030 amendment 1 (14.3 item 13.9) | L | 7n | purchase orders with four-eyes | 5: supplier CSV export of a PO |
| **7p** (#169) | `PurchaseOrderApproved`/`Cancelled`, expected receipts in Inventory; open receipts block warehouse archiving | M | 7o | needed by goods receipt | — |
| **7q** (#170) | Goods receipt document, `GoodsReceiptPosted` → `RECEIPT_PO`, topology round trip | M | 7p | closes #13 | — |
| **7r** (#171) | Procurement screens (5.4) | L | 7q | — | 1: history panel (also on the new 7l/7m screens) |
| **7s** (#172) | E2E scenarios A–C at three viewports | M | 7r | — | 3: scenario C at phone width |
| **7t** (#173) | REQUIREMENTS.md and TRACEABILITY.md | M | 7s | documentation | — |
| **7u** (#174) | ERD, DDL, data dictionary, MODULE_MAPPING, diagrams | M | 7q | documentation and diagrams | — |
| **7v** (#175) | Bicep settings, metrics, dashboard panels | S | 7q | infrastructure | — |
| **7w** (#176) | Documentation consolidation, CHANGELOG, release v0.7.0 | M | all | release | — |

Total 7.25 PR-days; critical path 7l → 7m → 7n → 7o → 7p → 7q → 7r → 7s → 7t → 7w (about 6.5), with 7u and 7v beside it after 7q.

**Estimate at the actual pace.** 59 PRs merged from #154 to #243 in about 38 hours, 10.75 PR-days of plan effort in about 1.6 days (about 6.7 PR-days a day), plus the unplanned #232, coverage and policy work. The remaining 7.25 PR-days take about 1.1 days at that pace; with 7o and 7q at twice their size, slower E2E CI and half capacity once the expert reviews start on 2 December, about 2–2.5 days, so **done by 2–3 December**, and by about 4 December even at twice every estimate.

**Decisions (product owner, 29 November 2026):** no cut; the never-cut list, the fallback cut order and its trigger, and what happens if stage 7 finishes early are in 14.4.

**Coverage plan for the remaining PRs (12.3):**
- **7l–7n:** Identity policy, part 2 (employees and accounts) as pure decisions in `OrganisationPolicy`, like part 1 in 7k4b, with the golden access matrix unchanged at every step; `Role`, `Employee` and Fleet domain gaps; about +150 lines.
- **7o, 7p:** new code at 80 % or more; Procurement handler guards as pure checks.
- **End of stage 7:** at least 75 % (about 160 lines more than today), then the gate goes to 74 in 7w.
- **Freeze:** at least 78 %, gate 77. Every PR and log entry reports the figure.

**Where the open rules are built:**
- 7o: purchase-order line prices are fixed at creation; at approval a warning shows both prices when a different price has taken effect; re-pricing only through the audited "refresh prices" action, never silently (ADR 0030 amendment 1, issue #168).
- 7p: open expected receipts block warehouse archiving in the API and the database (14.3 item 12.1, #169).

**Follow-ups outside stage 7:** #218 (stage 8: measure `v_part_demand_key` on the demo catalogue, materialize if slow), #85 (stage 10: first deployment with the cron jobs and the one-time publish jobs, including `procurement.lead-time-publish`), #220 and #199 (`future`).

**Next: 7l (#165)**, from a fresh session. Superseded by 12.5 (handoff after the 7l API).

### 12.5 Status and next steps (handoff after the 7l API, 29 November 2026; superseded by 12.6)

**Done.** Each PR was merged on green CI and logged on #153:

| Step | PR | What | Issue |
|---|---|---|---|
| 7l1a | #245 | Fleet's employee copy for the names in record history | part of #165 |
| Security fix | #246 | Personal data hidden from the reporting role (employee copies, supplier contacts); the privilege self-check covers every module (12.1) | — |
| 7l1b | #247 | Customer catalogue, names masked, anonymisation of private farmers | part of #165 |
| 7l2a | #248 | Machine model catalogue | part of #165 |
| 7l2b | #249 | Machine catalogue: archive = decommissioned, inactive with a flag, fleet label | part of #165 |
| Integrity fix | #251 | Kit-hold expiry and release lock stock balances first: no deadlock with completions (12.1) | — |
| 7l1c | #252 | One masking rule (14.7): initials everywhere, customers by kind, contact persons masked with a new permission, customer CSV by hub code | part of #165 |

The product owner accepted the 7l API, #246 included (29 November 2026). No PR is open, and nothing is half-done.

**Quality:** unit coverage of business logic 73.9 % (6,461 of 8,734 lines); database rules: 242 SQL assertions + concurrency test; the golden access matrix only gained rows (72 + 48 + 36).

**Next, in order (each from a fresh session):**
1. **7l3** (#165): the customer, machine model and machine screens. It closes #165. Generic catalogue pages are used where they fit. It also delivers:
   - customer names shown masked (`nameMasked`) and the anonymise action (administrators);
   - the machine editor reads `MachineDetails.record` for its version; status is active or inactive, and the fleet label is shown as `displayName`;
   - the due list shows the "inactive" flag.
2. **Identity policy, part 2** (12.3): employees and accounts as pure decisions in `OrganisationPolicy`, as its own refactoring PR; golden access matrix unchanged.
3. **7m** (#166): service works with kits. It adds the service-works reason to `fleet.machine_model_archive_reasons`.

The rest of 12.4 is unchanged (7n–7w; trigger: 7q merged by the end of 3 December; no cut).

**Coverage ratchet (12.3):**

| Point | Target | Gate |
|---|---|---|
| Now | 73.9 % | 71 |
| End of stage 7 (7w) | ≥ 75 % (about 100 lines more) | 74 |
| 15 December freeze | ≥ 78 % | 77 |

Identity policy part 2 (about +150 lines) is the next lever. Every PR and log entry reports the figure.

**Open question, settled (product owner, 29 November 2026):** one masking rule for the whole system (14.7), built in **7l1c** before 7l3.

### 12.6 Status and next steps (handoff after masking and the smoke test, 29 November 2026; superseded by 12.7)

**Done since 12.5.** Each PR was merged on green CI and logged on #153:

| Step | PR | What | Issue |
|---|---|---|---|
| Integrity fix | #251 | Kit-hold expiry and release lock stock balances first, so they no longer deadlock with completions (12.1) | — |
| 7l1c | #252 | One masking rule (14.7); contact persons masked behind `Procurement.Supplier.ViewPersonalData`; customer CSV by hub code; contact list 500 fixed (12.1) | part of #165 |
| Follow-up | #253 | Colleagues named in record history again (14.7 item 6); `EndpointSmokeTests` over every documented GET, which found the parts history 500 (12.1) | — |

The product owner accepted #251, #252 and #253. No PR is open, and nothing is half-done.

**Quality:**
- Unit coverage of business logic: 73.9 % (6,485 of 8,765 lines), gate 71.
- Database rules: 244 SQL assertions + concurrency test.
- Golden access matrix: only gained rows.
- `EndpointSmokeTests` runs green in CI.

**Next, in order (each from a fresh session):**
1. **7l3** (#165, closes it): the customer, machine model and machine screens, plus read-only `GET /api/v1/fleet/machine-types` and `GET /api/v1/fleet/operating-conditions`. Document the lookups as usual and add them to `EndpointSmokeTests` if they take parameters. The screens must show:
   - **masking:** the API's value with `nameMasked`, the code always visible, a note on why; create, edit and import hidden without the permission; anonymise for administrators, individuals only;
   - **fleet label:** `displayName` everywhere a machine is listed; the label field in the editor; the duplicate-label conflict explained;
   - **inactive flag:** active or inactive in the editor; decommission is the archive action and restore gives active; an "inactive" badge with an icon on the machine list and the due list; open-order reasons shown when archiving is refused;
   - **editable machine card:** `MachineDetails.record` gives the values and the version for If-Match; VIN, engine hours and name are read-only; a stale version prompts a reload.
   - Also: the generic catalogue page for machine models (brand and machine-type pickers); history panels (fallback cut 1); bUnit tests.
2. **Identity policy, part 2** (12.3): employees and accounts as pure decisions in `OrganisationPolicy`, as its own refactoring PR; golden access matrix unchanged.
3. **7m** (#166): service works; it adds the service-works reason to `fleet.machine_model_archive_reasons`.

The rest of 12.4 is unchanged: 7n–7w, 7q merged by the end of 3 December, no cut.

**Coverage ratchet (12.3):**

| Point | Target | Gate |
|---|---|---|
| Now | 73.9 % | 71 |
| End of stage 7 (7w) | ≥ 75 % (about 100 lines more) | 74 |
| 15 December freeze | ≥ 78 % | 77 |

Identity policy part 2 is the next lever, and 7l3's bUnit tests do not count towards business logic.

**Open questions:** none.

*Since 12.6:* 7l3a merged (#255: the lookups, the machine model and customer screens, decisions in 14.8); the flaky catalogue tests fixed (12.1); #256 (permission display names served by the API) added to v0.7.0. 7l3b builds the machine screens and closes #165: the display name (fleet label, else model and year) on the machine list, the due list and the service orders (`displayName` added to the due rows and `machineDisplayName` to the order rows, additive), the inactive and decommissioned badges, the status filter, registering a machine, and the editable card (VIN, name and hours read-only, version from `MachineDetails.record`, duplicate label explained, stale version reloaded, decommission and restore with the open-order reasons, history). Identity policy part 2 (#259) moved the employee and account rules into `OrganisationPolicy`. 7m is split in three (7m1 the service work catalogue, 7m2 plans and orders carry works, 7m3 repairs from works and the screens); 7m1 (#260), 7m2 (#262), 7m3a (#263) and 7m3b (#264, the screens) are merged, closing #166; #261 fixed the second flaky bUnit case and guards the pattern.

### 12.7 Status and next steps (handoff after 7m, 30 November 2026; superseded by 12.8)

**Done since 12.6.** Each PR was merged on green CI and logged on #153:

| Step | PR | What | Issue |
|---|---|---|---|
| 7l3a | #255 | `GET /api/v1/fleet/machine-types` and `/operating-conditions` (under `Fleet.MachineModel.View`), the machine model and customer screens with the masking note (14.8) | part of #165 |
| Flaky fix | #257 | Catalogue editor tests wait after the click (12.1) | — |
| 7l3b | #258 | Machine list with the display name, status filter and badges; registering a machine; the editable card (VIN, name and hours read-only, version from `MachineDetails.record`, duplicate label explained, stale version reloaded); decommission and restore with the open-order reasons; history; `displayName` on the due rows and `machineDisplayName` on the order rows (additive) | closes #165 |
| Identity policy, part 2 | #259 | Employee and account rules as pure decisions in `OrganisationPolicy`; golden access matrix unchanged | — |
| 7m1 | #260 | Service work catalogue (code, name, norm hours, model or brand scope, standard kit; CSV), `Fleet.ServiceWork.*` (codes 87–90), ADR 0025 amendment | part of #166 |
| Flaky fix | #261 | Every bUnit test waits after a click; `TestStyleTests` fails on a `Find` straight after a `Click()` (12.1) | — |
| 7m2 | #262 | Maintenance plans and service orders carry works; plan kits converted to `PLAN-<id>` works, norm hours from the T001 values for the two known plan kinds, any other marked "norm hours need review"; `fleet.maintenance_plan_part` is now a view (breaking SQL change in the CHANGELOG) | part of #166 |
| 7m3a | #263 | Repairs made of service works: scope check, archived work refused (SS500) in the API and the database, the kit summed from the works | part of #166 |
| 7m3b | #264 | Service works screen with the review mark; works and norm hours on the order page; works picker on the repair form | closes #166 |

No PR is open, and nothing is half-done.

**The bUnit project is stable:** 20 runs in a row green after #261 (186 tests). `TestStyleTests` enforces the wait-after-click rule, so the pattern cannot come back unnoticed.

**Quality:**
- Unit coverage of business logic: **74.6 %** (6,792 of 9,095 lines), gate 71.
- Database rules: 259 SQL assertions + concurrency test.
- Golden access matrix: only gained rows (the four service work permissions).
- `EndpointSmokeTests` covers the new service works paths.

**Next: 7n (#167), split in two (product owner, 30 November 2026; 14.9).** Purchase orders and goods receipts do not exist yet; 7o and 7q build them with the same rule from the start.

- **7n1, the server side.** Every document write refuses an archived reference with SS500, in the API and in the database (one reason or check function shared where possible). Split into **7n1a** (platform sentence, transfers, stock adjustments) and **7n1b** (service-order lines, works, customer), each merged before the next (14.10):
  - **transfers:** an archived part on a line; an archived source or destination warehouse (the archived route is already refused, `trg_transfer_route_not_archived`);
  - **stock adjustments:** an archived part, warehouse or adjustment reason;
  - **service-order lines:** an inactive part, now refused for application writes in the database too (the API refuses it already; the drafting function from a maintenance plan stays as it is);
  - **service-order works:** an archived service work cannot be added to a new or edited order (repairs refuse it since 7m3a; 7n1 covers every write path of `fleet.service_order_work`);
  - **service orders:** an archived customer is refused, alongside the existing decommissioned-machine rule;
  - each new write path gets a T03 assertion and an integration test; the SQL assertion count is re-pinned.
- **7n2, the pickers.** The shared `CatalogAutocomplete` (active entries only) replaces the hand-made part searches and full warehouse lists in the transfer, stock adjustment, service order (repair form) and kit editor fields; bUnit tests. Pickers never offer what the server refuses (14.11); split into **7n2a** (Inventory) and **7n2b** (Fleet).
- **New writes only.** The rule applies when a document is created or changed. Documents already open keep working with what they reference: the archive guards (part, warehouse, machine model, service work and the other archive reasons) already refuse to archive an entry while open documents use it, so an open document never meets an archived entry it did not already have.

Then, unchanged: 7o → 7p → 7q → 7r → 7s → 7t → 7u/7v → 7w.

**Cut trigger (14.4):** 7q must be merged by the end of 3 December. Status on 30 November: on track. 7l and 7m are done, and 7n, 7o, 7p and 7q remain for 1–3 December. No cut has been applied. If 7q is not merged by then, the cut order of 14.4 applies one item at a time, each reported to the product owner when made: the history panel in the screens, CSV import for the low-volume catalogues, E2E scenario C at phone width, the supplier CSV export of a purchase order. Cut 4 (service works on repair orders) is no longer available: 7m3a built it.

**Coverage ratchet (12.3):**

| Point | Target | Gate |
|---|---|---|
| Now | 74.6 % | 71 |
| End of stage 7 (7w) | ≥ 75 % (about 40 lines more) | 74 |
| 15 December freeze | ≥ 78 % | 77 |

The levers are the pure decisions of 7n1 (archived-reference checks over loaded data), the purchase-order rules of 7o (four-eyes, release threshold, the price rule) and 7p's receipt guard.

**Open questions:** none.

### 12.8 Status and next steps (handoff after 7q, 30 November 2026; superseded by 12.9)

**Done since 12.7.** Each PR was merged on green CI and logged on #153. 7n to 7q are complete, so the cut trigger of 14.4 (7q merged by the end of 3 December) did not fire, and no cut was applied.

| Step | PR | What | Issue |
|---|---|---|---|
| 7n1a | #266 | Archived references refused on new writes (SS500, `util.raise_archived_reference`): transfers, stock adjustments | part of #167 |
| 7n1b | #267 | The same for service-order lines and works, and the customer rule | part of #167 |
| 7n2a | #268 | Pickers offer only what the server accepts: transfer routes, stock adjustments | part of #167 |
| Flaky fix | #269 | bUnit wait after click | — |
| 7n2b | #270 | Pickers for service orders, repairs and kits | closes #167 |
| 7o1a | #271 | Approval thresholds per currency, their permission, Procurement's warehouse copy | part of #168 |
| 7o1b | #272 | Purchase orders: draft, lines, submit with the release decision stored (14.12) | part of #168 |
| Security fix | #273 | Brand scope checked in the database too (#53, `util.require_brand_scope`) | closes #53 |
| 7o2 | #278 | Steps after submit: approve (four-eyes, brand scope), return to draft, export, cancel, refresh prices; If-Match; `allowedActions`; module-local overview (X14) | closes #168 |
| Test rule | #279 | Every SQL refusal assertion states its fixture (12.1) | — |
| 7p1 | #280 | Order revision; return to draft refused after a receipt; cancelling a partially received order; the three PO events in the outbox | part of #169 |
| 7p2 | #283 | `inventory.expected_receipt` gated by revision; a release for an archived hub parked and alerted (ADR 0029 amendment 4); X13 in-transit objects module-local | closes #169 |
| 7q1 | #284 | Goods receipt as a final document (ADR 0031); `GoodsReceiptPosted` with each order's full state; `ReadModelPlacementTests` | part of #170 |
| 7q2 | #286 | Inventory posts one `RECEIPT_PO` per receipt line (`inventory.goods_receipt_posting`); no Procurement object writes another schema (X12); topology round trip Procurement → Inventory | closes #170 and #13 |

No PR is open, and nothing is half-done.

**New issues:**
- #281 (future): show on the purchase order that Inventory refused its expected receipts.
- #282 (future): a reversal (storno) document for a posted goods receipt.
- #285 (tech-debt): nine query handlers still in Features.

**Quality:**
- Unit coverage of business logic: **74.3 %** (7,751 of 10,422 lines), gate 71. The stage-end gate is 74 and the target 75 (12.3).
- Database rules: **315 SQL assertions** + concurrency test. Every refusal assertion states its fixture (#279).
- Schema-diff allowlist: invalid and stale entries are refused (12.1).
- Alert rules: 9 in 3 groups, pinned by the Terraform test.

**Next, in this order (unchanged from section 12):** 7r → 7s → 7t → 7u → 7v → 7w. Then **#285** if time remains before 6 December, otherwise stage 11. Any coverage the #285 moves bring is reported separately as "moved out of the metric", never as coverage gained by tests (14.15 item 8).

**Proposed split of 7r (#171), Procurement screens (5.4)**, each merged before the next, with bUnit tests and the phone layout. The supplier pages already exist since 7k.

- **7r1: purchase-order list and detail.**
  - The list: status tabs, supplier and hub filters, urgent chip.
  - The detail: lines with price source, totals, the release note ("Released automatically: below the EUR threshold"), and the price changes with refresh prices.
  - Actions only from `allowedActions`, with the reason dialogs for return to draft and cancel and If-Match. A stale version reloads.
  - Four-eyes explained in plain words when the author looks at their own order.
- **7r2: new order and draft editing.**
  - Supplier and hub pickers offer active entries only, and the part picker offers parts the supplier sells.
  - MOQ and pack hints; the server's SS400 to SS402 and SS500 sentences shown as they come.
  - The approval-thresholds card for holders of `Procurement.ApprovalThreshold.Edit`.
- **7r3: goods receipts.**
  - The list and detail.
  - The new receipt starts from supplier and hub (the keeper's hubs first) and lists `receivable-lines`; the quantity defaults to the open quantity.
  - Over-receipt (SS403) and hub (SS302) refusals shown in the server's words.
  - Mobile-first for the keeper at the dock.

**Decisions of 30 November 2026 (recorded in 14.12 to 14.15, the ADRs and 12.1):**
- **Purchase orders (14.12):**
  - thresholds per currency, without FX;
  - approval required decided and stored at submit;
  - brand scope over every line, four-eyes for everyone;
  - return to draft clears the approval;
  - If-Match, with a release that is not an approval.
- **Coverage (14.13, 14.14 item 1):** the 7o2 extraction items, and 74.2 % accepted after 7o2.
- **PO events and receipts (14.14):**
  - return to draft has its own event;
  - received goods are never undone;
  - events are applied only for a newer order revision;
  - a release Inventory refuses is parked with its reason, visible through a view, a gauge and an alert, and cleared by a newer event (ADR 0029 amendment 4).
- **Goods receipts (14.15, ADR 0031):**
  - no over-receipt and no tolerance;
  - no receipt against an unreleased order;
  - one `RECEIPT_PO` per receipt line by a database key;
  - a posted receipt is final, corrected by a stock adjustment with `GOODS_RECEIPT_ERROR`;
  - storno out of scope (#282).
- **Test and architecture rules (12.1):**
  - SQL refusal assertions state their fixture;
  - query handlers live in Infrastructure (`ReadModelPlacementTests`), with moved coverage reported separately;
  - showing a refused receipt on the order is future work (#281);
  - #285 is scheduled after 7q.

**Cut trigger (14.4):** met. The remaining dates are unchanged: stage 7 ends on 6 December, and the code freeze is on 15 December.

### 12.9 Status and next steps (handoff after the demo refresh, 1 December 2026; superseded by 12.10)

**Done since 12.8.** Each PR was merged on green CI and logged on #153. 7r and 7s are complete; between them, the demo data was made date-proof and the demo refresh was added at the product owner's request (14.18).

| Step | PR | What | Issue |
|---|---|---|---|
| 7r1 | #288 | Purchase-order list and detail: actions only from `allowedActions`, `approveBlockedBy` with the four-eyes or brand-scope sentence, the release note, price changes with the audited "refresh prices", the history panel | part of #171 |
| 7r2 | #289 | New order and draft editing: active suppliers and hubs, the supplier's orderable parts, MOQ and pack hints, the approval-thresholds card | part of #171 |
| 7r3 | #290 | Goods receipts for the keeper at the dock: receivable lines, no over-receipt, phone layout | closes #171 |
| 7s1 | #291 | E2E procurement scenario with three real users at three widths; the layout check | part of #172 |
| Fix | #293 | Demo data overdue guard; the lost tap on Post receipt (MudBlazor ripple) | tracked in #294 |
| 7s2 | #295 | E2E rights scenario from the organisation to the session | part of #172 |
| 7s3 | #296 | E2E master-data scenario from CSV import to every copy | closes #172 |
| Fix | #297 | Date-proof demo data, checked in CI at both sizes (14.18 items 1-2) | — |
| Demo refresh | #299 | `refresh-demo-data` (ADR 0032): rebuild with today as "today", owner-only TRUNCATE in the privilege self-check, broker purge, stable ids, the `PsqlScript` executor kept equal to real psql by `DemoRefreshTests`; `fleet/0024` | #298 created |

No PR is open, and nothing is half-done.

**Quality (CI on #299):**
- Unit-test coverage of business logic: **74.7 %** (7,872 of 10,533 lines), gate 71. Unit coverage of all code 68.2 %; unit + integration 90.7 % (reported, not gated).
- Database rules: **315 SQL assertions** + concurrency test.
- Demo data: T001 loads and passes every check at 300 SKUs on 8 dates (today + 1, 7, 30, 60, 90 days; 2 and 3 January and 16 February 2027) and at 2,000 SKUs on today and the three key dates, in every PR (`tools/check.sh demo-dates`); the seed snapshot has a drift check.
- E2E: the scenarios use three widths, one per person with a realistic role; the layout check opens every screen they touch at 390, 820 and 1280 px.

**Open issues from this part:**
- #294 (tech-debt, stage 11): check whether MudBlazor's ripple drops clicks beyond the goods-receipt screen.
- #298 (tech-debt, future): run the bootstrap script through `PsqlScript` and remove `BootstrapScript`.
- #285 (tech-debt): moved to **stage 11** (milestone v0.11.0, 14.18 item 6).

**Stage 10 items recorded on #85:** the manually triggered demo refresh job and its `az containerapp job start` command; how it reaches CloudAMQP (the services' AMQP URL from Key Vault, the management API derived from it); the aged-data fallback check (load at 14 December 2026, check at 3 January and 16 February 2027, with the accepted bands stated), before the first Azure deployment.

**Next, in this order:** **7t** (#173, REQUIREMENTS.md and TRACEABILITY.md) → **7u** (#174, ERD, DDL, data dictionary, MODULE_MAPPING, diagrams) → **7v** (#175, Bicep settings, metrics, dashboard panels) → **7w** (#176, documentation consolidation, CHANGELOG, release v0.7.0). Stage 7 ends on 6 December.

**Coverage to reach (12.3):** at least **75 %** by 7w, and the gate raised to **74** at the stage end. 7t to 7w are documentation and infrastructure, so the 0.3 points come from tests of real behaviour (no mock-only tests); report the figure in every PR and log entry.

### 12.10 Status at the end of stage 7 (release v0.7.0, 1 December 2026)

**Done since 12.9.** Each PR was merged on green CI and logged on #153.

| Step | PR | What | Issue |
|---|---|---|---|
| 7u | #301 | DDL, data dictionary and ERDs regenerated at the end of stage 7; MODULE_MAPPING as built; MODULE_INTEGRATION.md with the module context and three event flows | closes #174 |
| ADR | #303 | ADR 0033 named customers with masking; plan 14.19 | — |
| 7t | #318 | REQUIREMENTS.md and TRACEABILITY.md with `TraceabilityTests`; aria-labels on the transfer actions; the US05 and licence tests; plan 14.20 | closes #173; #305–#317 created |
| Fix | #319 | Database twins of the brand and manufacturer archive guards | closes #315 |
| Fix | #322 | The daily audit purge `reporting.audit-purge`; the flaky purchase-order cleanup | closes #316 |
| Fix | #324 | OpenAPI examples for every procurement and identity operation; data-quality checks; supplier contacts in the demo data | closes #317 |
| Feature | #325 | The supplier's CSV of an exported purchase order | closes #304 |
| 7v | #323 | Stage 7 metrics, dashboard panels, the session check interval in Bicep | closes #175 |
| Coverage | #326 | Tests of untested refusals; the metric step as a Domain rule | part of #176 |
| 7w | this PR | Release documents, gate 74, exit-criteria evidence (13.4) | closes #176 |

#320 and #321 were replaced by #322 and #324 after rebases (force-push is not available; 14.21 item 2).

**Quality (CI on #326):**
- Unit coverage of business logic: **75.0 %** (7,950 of 10,597), gate raised to **74**. All code: 68.4 % unit, 90.8 % unit + integration.
- **319 SQL assertions** + concurrency test.
- Every stage 7 requirement is built and traced (TRACEABILITY.md: 20 of 20); the BA's partial and planned requirements name their stage and issue.

**Open after the release:**
- Stage 8: #305 (ML pipeline, NFR02), #306 (recommendation engine and explain view), #14, #104, #218.
- Stage 9: #307 (audit ledger screen).
- Stage 10: #85 (the first deployment, with the cron jobs including `reporting.audit-purge`).
- Stage 11: #308–#314 (k6, ZAP, availability and restore, plan editing US02, keeper notification, number format and time zone, contrast check), #285, #294.
- Future: #256 (permission display names, moved from v0.7.0 at the release), #281, #282, #298, #302.

**After the release (1 December 2026):** the README "For reviewers" section names the release `v0.7.0` as the review target for the expert reviews (2–10 December), with the compare link `v0.7.0...main` for later changes; the snapshot tag `review-2026-12-01` stays but is superseded (product owner). No stage 8 tracking issue existed yet, so this change is logged here.

**Next:** stage 8 (Forecasting), window 7–11 December; it starts early with its plan (`docs/stage-8/STAGE_8_PLAN.md`) and the #218 measurement, with no new stage 7 scope (14.4 item 6).

## 13. Exit criteria, risk, dates and the cut order

### 13.1 Exit criteria for v0.7.0

1. No user exists without an employee; hub scoping guards writes only, reads stay unscoped; roles, brand scope and hub access are derived only from positions and assignments, shown with their origin; no endpoint or screen edits rights directly (architecture, reflection and SQL tests).
2. A change of position, template or assignment, or a deactivation, takes effect within the 30-second session check; sign-in is refused at once for a deactivated employee (tests with a fake clock).
3. Endpoints and SQL functions check permissions, never role names, and permission/SQL parity holds; roles are data with the Administrator role locked, separation of duties and no self-granting enforced, and every role or template change audited and effective within 30 seconds; the golden access matrix keeps its probes identical (permission rows instead of policy rows, and the documented keeper case).
4. Every catalogue of section 3 offers search (trigram), filters, paging, If-Match, archive with guards, history, CSV template, dry-run import with the 5 % gate, and export; each lives in its owning module and reaches other modules only by events or Contracts queries.
5. Part analogues enforce type, direction, uniqueness and acyclicity in the database; the group and successor views exist.
6. Documents pick only active entries and refuse archived references; service works drive plan and order kits without changing the reservation flow.
7. Purchase orders released by a configurable threshold, with four-eyes approval above it and brand scope; goods receipt reaches Inventory as `RECEIPT_PO` through `GoodsReceiptPosted` in both topologies; MODULE_MAPPING X12–X14 done; #13 closed.
8. Employee anonymisation; grants and SQL tests for every new object; schema diff and SQL suite green; OpenAPI complete with examples and codes.
9. "Load demo data" fills every catalogue; the three E2E scenarios pass at three viewports; unit coverage of business logic ≥ 70 % with the three figures reported.
10. ADRs 0025–0028, requirements and traceability, regenerated database docs, diagrams, README, CHANGELOG done.

### 13.2 The riskiest PR and how it is protected

**7d** (with 7c): it changes who may do what, the claim shape (several hubs), the SQL hub check and the data, and it makes rights depend on an event. Protection:
- the **golden access matrix** is written first, from `main`, and must stay equal after 7c, 7d and 7e (intended differences listed in the test, not hidden);
- **no destructive step before proof:** 7c and 7d are additive; the legacy tables stay as a read-only shadow, and 7e drops them only when the drift view is empty in CI;
- a **migration test** from the stage 6 schema with T001 loaded;
- **revocation tests** with a fake clock, event redelivery and out-of-order tests, a topology round trip, and the publish job as the repair path for a lost event;
- every PR can be reverted on its own until 7e.

### 13.3 Does 6 December hold?

Honestly: **only at the pace of stage 6, with no slack for surprises.** The nominal effort is about 14.75 PR-days for 9 calendar days; stage 6 delivered 20 PRs in two days, so the plan fits at that pace with roughly two days of margin. The risks are breadth (about 16 catalogue screens), the authorization rework needing a second iteration, CI time for three E2E scenarios at three widths, and fixes from the expert reviews from 2 December, which take priority over new scope. The checkpoint is **30 November**: if 7c–7e are not merged by then, the cut order applies from that day and the owner is told the same day.

*Second checkpoint (27 November 2026):* the permissions work adds about **2.5 PR-days** (7x1 L, 7x2–7x4 M), so the total goes from 14.75 to about 17.25 PR-days. 7a–7f1 are done a day and a half early, so **6 December still holds at the current pace, but the margin falls from about two days to about half a day.** The expert-review fixes from 2 December are the main threat. The next checkpoint is **1 December**: if 7x1–7x4 and 7g are not merged by then, the cut order applies. In the cut order, the matrix screen's search and grouping come after the history panel (item 1b); permission enforcement, separation of duties, the locks and the stamp rotation are never cut.

**Cut order** (no catalogue is cut; each cut becomes an issue, `future`, because the later stages have their own scope):
1. The history **panel** in the screens (the endpoint and the audit stay).
   1b. Search and module grouping on the roles × permissions screen (a plain sorted grid stays).
2. CSV **import** for the low-volume catalogues (positions, adjustment reasons, manufacturers, machine models, routes); template and export stay; parts, part suppliers, suppliers, analogues and employees keep import.
3. E2E scenario C at phone width.
4. Service works on **repair** orders (plans and drafts with works stay).
5. The supplier CSV export of a PO (export as a status stays).

**Never cut:** the authorization rework with its tests and migration, the generic mechanism core, every catalogue of section 3, documents using active entries, purchase orders with four-eyes, goods receipt as an event, the stage 8 inputs, the ADRs and the requirements traceability.

*Third checkpoint (29 November 2026, after the review tag):* about 7.25 PR-days remain and the actual pace finishes them by 2–3 December, so **nothing is cut** (12.4). The never-cut list gains documentation, diagrams, infrastructure and the release; the trigger for the fallback is in 14.4.

---

### 13.4 Exit criteria with evidence (v0.7.0, 1 December 2026)

Every criterion of 13.1 is met. The requirement ids (S7-*) point to [TRACEABILITY.md](../requirements/TRACEABILITY.md), where each names its code and tests and `TraceabilityTests` keeps them existing.

| # | Criterion (13.1) | Evidence |
|---|---|---|
| 1 | Rights only from positions and assignments, shown with their origin; hub scope on writes only | S7-R1, S7-R2: `RightsSourceTests`, `HubAccessTests`, `UserPagesTests.Rights_are_not_edited_on_the_users_page`, T03 "rights projection not writable directly" |
| 2 | Changes reach sessions within 30 seconds; a leaver is refused at once | S7-R3: `BffTests`, `SignInTests`, `OrganisationRulesTests` (fake clock); E2E scenario A |
| 3 | Permissions, not role names; parity; roles as data; separation of duties; no self-granting; audit; golden matrix | S7-R4: `PolicySqlPermissionParityTests`, `AccessMatrixTests`, `RoleApiTests`, T03 "no business function checks a role code" |
| 4 | Every catalogue with the full mechanism, in its owning module, reaching others only by events | S7-M1, S7-M2, S7-M3: `CatalogApiTests`, `CatalogCsvTests`, `ModuleBoundaryTests`; every archive guard has a database twin (#319) |
| 5 | Analogue rules in the database; group and successor views | S7-M4: T01 ADR 0027 assertions, `PartAnalogueTests` incl. the concurrent cycle attempt |
| 6 | Documents pick active entries and refuse archived ones; service works drive kits | S7-M5, S7-M6: `ArchivedReferenceParityTests`, `CatalogComponentsTests`, `ServiceOrderApiTests` |
| 7 | Threshold release, four-eyes, brand scope; goods receipt as `RECEIPT_PO` through `GoodsReceiptPosted` in both topologies; X12–X14; #13 | S7-P1–S7-P4: `OrderDecisionsTests`, `PurchaseOrderApiTests`, `GoodsReceiptTopologyTests`; MODULE_MAPPING 3.1 marks X12–X14 done; the supplier's CSV on export (#325) |
| 8 | Anonymisation; grants and SQL tests for every new object; schema diff and SQL suite; OpenAPI complete | S7-R5, S7-Q1: 319 SQL assertions, the schema diff in CI, `ApiDocumentationTests` over every operation of procurement and identity (#324), `EndpointSmokeTests` |
| 9 | Demo data fills every catalogue; three E2E scenarios at three widths; coverage ≥ 70 % with three figures | S7-Q2, S7-Q3, S7-Q4: T001 guards every catalogue and the README's rights (#324), date-proof loads at 300 and 2,000 SKUs, the demo refresh; `LayoutCheckTest` and scenarios A–C; business logic **75.0 %** (7,950 of 10,597, gate raised to 74), all code 68.4 % unit and 90.8 % unit + integration |
| 10 | ADRs, requirements and traceability, database docs, diagrams, README, CHANGELOG | ADRs 0025–0033; REQUIREMENTS.md and TRACEABILITY.md (7t); DDL, data dictionary, ERDs and MODULE_INTEGRATION.md (7u); README and CHANGELOG (7w) |

**Coverage over the stage** (product owner, 1 December 2026: the two causes apart):
- **Added by tests:** from 70.6 % after #237 (the low point, 5,658 of 8,006) to 75.0 % (7,950 of 10,597), less the line below: about +3.7 points. Decision logic moved into pure Domain rules and tested (Identity policy, CSV row rules, `OrderDecisions`, `GoodsReceiptRules`, `SupplierOrderFile`, `OrderActions.MetricStep`) counts here, because those lines are now covered.
- **Moved out of the metric** (data access that left Features without new tests): about +0.7 points: the readers moved to Infrastructure in 7q1 (#284, 73.7 % → 74.3 %) and the brand and manufacturer guards in #319 (19 coverable lines). The remaining readers (#285) move in stage 11.

## 14. Review decisions

### 14.1 Plan approval (product owner, 27 November 2026)

| # | Question | Decision |
|---|---|---|
| Q1 | Four-eyes on every purchase order? | **No: release by threshold**, as in an ERP release strategy. Approval is required above a configurable threshold (a setting, default €5,000); whenever approval is required, the author can never approve their own order. Demo data has orders on both sides of the threshold (5.1). |
| Q2 | Customer names | **Yes**, masked for roles without access and removed by the new anonymisation function (many farmers are private persons). |
| Q3 | 30-second session check | **Accepted**, recorded in ADR 0026 as a deliberate trade-off; sign-in for a deactivated employee is blocked immediately (1.4). |
| Q4 | Keeper without a hub assignment | **No hub access** (least privilege). Demo keepers get their hub assignments. |
| Q5 | #152 part 1 as 7b | **Yes.** |
| Q6 | One-time cross-module copy through the Reporting migration | **Accepted** if idempotent, covered by the migration test and recorded in ADR 0026 as the only exception, with the reason it goes through Reporting (1.6). |

**Corrections:**
1. Stage 8 pooling never rewrites history: `inventory.stock_movement` stays append-only, and demand is pooled at forecast time through a mapping view (section 8).
2. Hub scoping applies to writes only; reads stay unscoped across hubs and brands (stage 3 decision), and the golden access matrix covers the reads (1.2, 1.7).

### 14.2 Second checkpoint (product owner, 27 November 2026)

- 7c–7e and 7f1 accepted, including the T03 finding, recorded as a security fix in 12.1.
- **Permissions model** (1.8, ADR 0028, PRs 7x1–7x4) added before the first procurement catalogue.

**Interpretations made in this plan, to be confirmed or corrected:**
1. "`Organisation.Role.Edit` + being able to grant yourself rights" is a no-self-granting rule (1.8), not a permission pair. Rights flow position → role, so the dangerous act is editing a role you hold or your own position.
2. `Procurement.Supplier.Edit` goes to the Administrator role only by default, instead of `ManageSuppliers` for brand managers, planners and administrators (section 6). Brand managers and planners create purchase orders, and the first conflict pair forbids holding both. Supplier editing does not exist yet (7k), so no current right changes.
3. The locked Administrator role holds today's administrator rights plus the organisation permissions, not every permission: "reproduce today's rights exactly" rules out giving it purchase order creation, and the first pair would forbid it anyway.
4. The golden matrix's policy rows become permission rows; the endpoint probes, roles, brands and hubs must stay identical.
5. The internal token carries the permissions (measured, budget 8 KB). The cookie does not.

**Owner's answers (27 November 2026, evening):**
1. Approved: editing a role you hold, or the template or assignments of your own position, is refused with 403.
2. Approved: supplier editing goes to Administrator only by default; ADR 0028 notes that a dealer can build a "procurement master data" role later.
3. **Changed.** Administrator stays system administration under normal rules. In addition there is a **Superadministrator**: a locked position whose locked role template holds every permission, with no scope limit and no SoD validation. Superadministrators are ordinary employees in that position. Only another superadministrator moves someone into or out of it, never themselves, and the last one cannot be removed (409). It does not bypass database invariants or the self-approval ban. Demo data has one, with the password from the new parameter `superadmin-password`. Built in 7x1/7x3 (no separate PR).
4. Approved, with the mapping table "old policy → new permission(s)" in the 7x1 PR and above.
5. Approved: permissions are computed server-side, the internal token carries them, there is an 8 KB budget test, and the figure is in ADR 0028.

### 14.3 Decisions in chat (product owner, 28 November 2026)

Recorded here, or in the ADR or section named, so that none lives only in a conversation:

1. **Default catalogue permissions:** brand, manufacturer and part Create, Edit and Archive go by default to Administrator and Inventory planner (and the Superadministrator), as seeded defaults; a dealer may change them (roles are data).
2. **Brand-manager assignments** stay administrator-level (`Inventory.Brand.ManageAssignments`), although planners edit the brand record; enforced in the API and the database (#210).
3. **Seeded roles:**
   - editable;
   - "Reset to default" restores the shipped permission set;
   - "Copy role" makes an editable copy;
   - the golden matrix tests the shipped roles;
   - upgrade grants to an edited role are audited and marked.

   See the ADR 0028 amendment (#212, #213).
4. **Part analogues** (ADR 0027):
   - interchangeability groups are connected components (over-pooling accepted);
   - cycle checks cover supersession chains only;
   - resolve-then-pool order, resolved conservatively;
   - a mandatory user-given reason for removing or retyping a link (`POST …/remove` with a body);
   - kit-shortage display of direct links and the successor only;
   - linked parts cannot be archived.
5. **Imports:** an empty `manufacturer_code` keeps the stored manufacturer; clearing it is done in the part editor.
6. **Process:**
   - local checks are only the affected steps, one at a time, and CI is the full gate;
   - every endpoint is documented in the same PR, and a drift guard keeps API_DOCUMENTATION.md and OpenAPI in step;
   - breaking API or SQL changes go into the CHANGELOG as they merge, until 10 December;
   - an API guard without database parity is a bug;
   - ADR first for model decisions;
   - every real finding goes into 12.1.
7. **Review snapshot:** the experts review the tag `review-2026-12-01` (12.2).
8. **Deferred:**
   - stage 8 demand-key performance (#218);
   - analogue substitution (#220, future).
9. **Warehouses (7j), answers at the start of 7j:**
   1. **Guard on Fleet data:** option (a) of 12.2. Inventory keeps a read-only, event-fed projection of Fleet's hub references (open service orders, machines whose home hub it is), and both the API guard and the database trigger read it. Fleet refuses, from its warehouse copy, a new service order at an archived hub and an archived hub as a machine's home hub, in the API and the database, with tests; this closes the race of a hub archived while an order is being created. The event-lag window is recorded in ADR 0029 as an accepted eventual-consistency limitation.
   2. **Permissions:** `Inventory.Warehouse.Create`, `.Edit` and `.Archive`; routes fall under Edit. Defaults: Administrator, Inventory planner and the Superadministrator.
   3. **The warehouse code is fully immutable, even for an administrator.** This is a deliberate exception to the shared code rule ("only an administrator changes a code"), because hub codes are used in CSV files, the demo data and reports.
   4. **A route is in use** while an open transfer runs between the same pair of warehouses in the route's direction.
   5. #163 and this plan are updated in the 7j PRs.
   6. **Split:** 7j1 (copies, events, publish jobs, the Fleet facts projection; matrix unchanged) and 7j2 (catalogues, guards, responsibles screen, docs).
   7. **Review tag:** `review-2026-12-01` is set on 1 December on a green `main`, after 7j if it is merged by then, and never in the middle of a PR. The README section links the existing sections instead of copying them.
10. **Follow-ups of 7j1 (product owner, 28 November 2026), built in 7j1b:**
    1. **Never lose an engine-hours reading.** At an archived home hub the reading is stored (only SS100–SS104 reject a reading), the draft is skipped, the API returns a warning that maintenance is due but the hub is archived, and the due list flags the machine "hub archived"; API and database aligned, with tests. Recorded in the ADR 0029 amendment.
    2. **`IWarehouseQueries` and its internal endpoint are removed**, because no production path uses them; their tests move to the current cross-service read. No stage 8 need was found.
    3. **#85** gets `inventory.warehouse-catalog-publish`, `fleet.hub-reference-publish` and `inventory.brand-catalog-publish` as one-time post-deployment steps.
11. **Synchronous reads between modules (product owner, 28 November 2026), built in 7j1c:** option (b). Inventory keeps an event-fed employee copy instead of calling Identity, because no check there needs a strongly consistent answer. **Rule:** a cross-module read defaults to a copy; a synchronous one needs an ADR change. The ADR 0029 amendment lists every remaining synchronous call between services, and which stores hold personal data in event payloads, for how long and why that is acceptable. Anonymisation redacts the name in Identity's outbox, because that is cheap and safe.
12. **Follow-ups of 7j2a (product owner, 28 November 2026):**
    1. Open expected receipts block warehouse archiving. This is recorded in 7p's requirements here and in #169, so it isn't lost before 7p builds the table.
    2. The view of archived hubs with open Fleet records is observed, not just available. A metric (its row count) feeds a Grafana alert above zero; it was a small change, so it was built at once. ADR 0029 amendment 3 records it as how the accepted event lag is monitored.
13. **Suppliers, part suppliers and prices (7k), product owner's requirements:**
    1. Money is numeric only, never floating point. A price carries an ISO 4217 currency. No exchange-rate conversion is in scope, a purchase order has one currency, and the demo data is in EUR.
    2. The price at a date is the row with the latest `valid_from` on or before that date, unique per part, supplier and `valid_from`. Past rows are immutable: a price change is a new row, so existing purchase orders never change retroactively. The database enforces this.
    3. At most one primary supplier per part (partial unique index), enforced by the database.
    4. Lead time for stage 8 is the primary supplier's lead time, else a configurable default, always above 0 (CHECK), exposed through a copy-based query.
    5. Archiving a supplier is refused while it has open purchase orders or is the primary supplier of an active part (SS501, in the API and the database, from a shared reason function).
    6. Supplier editing defaults to the Administrator only (decision 2, separation of duties from purchase-order creation). The golden matrix only gains rows.
    7. Supplier contact persons are personal data and are included in anonymisation.
    8. The standing rules apply: API docs and breaking changes in the same PR, and an ADR first where the model needs a decision. ADR 0030 records the price model, currency, contacts and lead-time copies.

    **Split:**
    - **7k0:** ADR 0030 and this record.
    - **7k1:** currency reference data, the price history (migration from the `daterange` model, immutability, `price_at`) and the purchase-order line trigger on it.
    - **7k2:** the supplier catalogue with contacts and their anonymisation, permissions, `procurement.part_snapshot`, the archive guard, and supplier responsibles.
    - **7k3:** part suppliers and prices (API, CSV), the primary supplier, the lead-time policy and the copies in Forecasting, and the screens.

    *Split of 7k3 (29 November 2026, after #232):*
    - **7k3a:** part suppliers and prices through the API, with the database rules.
    - **7k3b:** CSV of part suppliers and prices.
    - **7k3c1:** the coverage catch-up of 12.3: the CSV row rules of Inventory as pure checks with unit tests, the SQL suite line next to the gate, the gate at 71.
    - **7k3c2:** the lead-time policy, the events, Forecasting's copies, `ILeadTimes` and the publish job (#85).
    - **7k3d:** the screens: suppliers with contacts, part suppliers and prices.

    *Revised after 7k1 (28 November 2026):* the responsibles pattern lives in Inventory, so Procurement needs an employee copy of its own, both for record history names and for responsibles. **7k2** therefore also builds that copy (ADR 0029 amendment 2), and supplier responsibles move to **7k4**.
    9. **Prices of purchase-order lines (product owner, after 7k1), built in 7o:**
       - the price is fixed when the line is created;
       - at approval, a warning with both prices if a different price has since taken effect for that supplier, part and currency;
       - re-pricing only by an explicit, audited "refresh prices" action;
       - never silently.

       Recorded in the ADR 0030 amendment.

### 14.4 Decisions at the review tag (product owner, 29 November 2026)

1. **Review tag:** `review-2026-12-01` was set on `78d51cf` once its `main` CI was green, right after the README section (#243), instead of waiting for 1 December.
2. **No cut.** Every remaining item, 7l–7w, is built (12.4).
3. **Never cut:**
   - the user-mandated catalogues: customers, machines and machine models (7l), service works (7m), and the employees and positions screens (done);
   - documents use active entries (7n);
   - purchase orders with four-eyes (7o);
   - goods receipt as an event, closing #13 (7p, 7q);
   - documentation and diagrams (7t, 7u, #174);
   - infrastructure (7v);
   - the release (7w).
4. **Fallback cut order**, unchanged from 13.3 (each cut becomes a `future` issue):
   1. the history panel in the screens (the endpoint and the audit stay);
   2. CSV import for the low-volume catalogues (template and export stay);
   3. E2E scenario C at phone width;
   4. service works on repair orders;
   5. the supplier CSV export of a purchase order.
5. **Trigger:** if 7q is not merged by the end of 3 December, cut 1 applies, then the next cuts in order while the date is still at risk. The product owner is told of each cut when it is made.
6. **If stage 7 finishes early:** no new scope. Stage 8 starts early, with the 8a plan and the #218 measurement of `v_part_demand_key`. Stage 8's window (7–11 December) and the 15 December freeze stay unchanged.
7. **Standing rules confirmed for the rest of the project:**
   - a security gap found during the work goes before new features (as #232 went before 7k3);
   - a cross-module read defaults to an event-fed copy, and a synchronous call needs an ADR change (14.3 item 11);
   - every API guard has a database twin, sharing one reason function where possible;
   - the coverage figure is reported in every PR and log entry, and the gate only goes up (71 now, 74 at the end of stage 7, 77 at the freeze), through tests of real behaviour, never mock-only tests;
   - a stage-issue log entry is written only after the merge is confirmed;
   - generated deploy workflows are never edited by hand: they are regenerated, and CI fails on drift (#234).

### 14.5 Customer personal data (product owner, 29 November 2026, at the start of 7l)

1. **Two permissions** replace the "masked for roles without access" and "ADMINISTRATOR only" of 3.5 and section 6, because rights are permissions (ADR 0028):
   - one to see customers' personal data (default: Service engineer, Administrator);
   - one to anonymise a customer (default: Administrator).

   Both are granted through `iam.grant_default_permission` and checked in the API and in the database.
2. **Masking applies everywhere a name can leave:** API responses, the CSV export, database views and the record history.
3. **Customer names stay out of events and the audit trail**, as supplier contacts do, so anonymisation leaves nothing behind in any outbox or inbox.
4. **The Superadministrator** gets both permissions through "every permission", and a test proves it.
5. **The golden access matrix only gains rows.**

### 14.6 Fleet master data (product owner, 29 November 2026, during 7l)

1. **Customer personal data, as built in #247** (with 14.5):
   - Every customer's name is personal data, whatever its kind (company or individual), because farm companies are often named after their owner.
   - Without `Fleet.Customer.ViewPersonalData` the name is masked to initials (`J. P***`, the rule of `util.mask_name`). The code (`CUST-NNNNNN`) is a separate field and stays visible.
   - Masked everywhere a name leaves: API responses, the lookup and the CSV export. `fleet.v_customer` masks for a session without the permission, and `app_read` cannot read the column. The audit trail, the record history and every event never hold the name.
   - Search matches the code only for such a caller, and no customer can be written without the permission.
   - Anonymisation (`Fleet.Customer.Anonymise`) is for private farmers only; a company is refused (`Fleet.CustomerNotIndividual`, SS504). Supplier contact persons are anonymised separately (ADR 0030).
   - Default permissions:
     - `.View`: every role;
     - `.Create`, `.Edit`, `.Archive` and `.ViewPersonalData`: service engineers and administrators;
     - `.Anonymise`: administrators;
     - all six: the Superadministrator.
   - The open question on the masking form is in 12.5.
2. **Machine archive = decommissioned:** archiving sets `decommissioned` and restoring sets `active`, in the same write. `ck_machine_archived_decommissioned` keeps `is_archived = (status = 'decommissioned')`. Decommissioning is refused while open service orders exist.
3. **Inactive behaves like active with a flag:** an idle machine accepts readings, readings draft orders as usual, and manual orders are allowed. The due list flags it "inactive". Kit holds expire after 7 days, so idle machines cannot tie up stock for long. The user sets inactive, and restore always gives active.
4. **Fleet label:** optional and editable (e.g. "Combine #2", "JD-3"), unique per customer when set. It is shown instead of the name when set, and search covers the VIN, the name and the label.
5. **Name derived from model + year:** set by the database on every write and refreshed when a model is renamed; no client sends it.

Items 2–5 are recorded in the ADR 0025 amendment of 29 November 2026 (PR 7l2b).

### 14.7 One masking rule (product owner, 29 November 2026, after the 7l API)

1. **One rule for the whole system,** in API responses, CSV exports, database views and record history:
   - a person's name as initials ("J. P."), never the full first name;
   - e-mail and phone fully hidden.
2. **Customers:**
   - COMPANY: the name is not personal data and is never masked;
   - INDIVIDUAL: masked to the code and initials, e.g. "CUST-000142 · J. P.".

   This supersedes the masked form of 14.6 item 1; the rest of that item stands.
3. **Contact persons:** masked the same way (initials; phone and e-mail fully hidden).
   - New `Procurement.Supplier.ViewPersonalData`. Defaults: Administrator, Brand manager, Inventory planner; the Superadministrator through every permission.
   - Editing contacts needs `Procurement.Supplier.Edit` plus this permission, checked in the API and the database.
   - The golden matrix only gains rows.
4. **Customer CSV:** `region_warehouse_code` replaces `region_warehouse_id`, because warehouse codes never change precisely so that files can rely on them. This is a breaking change in the CHANGELOG.
5. **Then:** 7l3 → Identity policy part 2 → 7m.
6. **Colleagues are not masked (product owner, 29 November 2026, after #252):**
   - Masking protects external people: individual customers and supplier contacts.
   - Record history names colleagues as before ("Rasa K."), because the audit trail must identify which colleague did what (the employer's legitimate interest).
   - The reporting role keeps initials in its views (#246).
   - An anonymised employee is shown as "Anonymised Employee".
7. **Endpoint smoke test:** every GET operation of the generated OpenAPI documents is called as the Superadministrator against demo data, with valid sample parameters. None may answer 5xx. It runs in CI (12.1).

### 14.8 Start of 7l3 (product owner, 29 November 2026)

1. **Lookups:** `GET /api/v1/fleet/machine-types` and `GET /api/v1/fleet/operating-conditions` require `Fleet.MachineModel.View`, not just a signed-in user: every endpoint checks a permission (ADR 0028), so they stay inside the golden matrix. Every role holds it.
2. **Split:** 7l3a (lookups, machine models, customers) and 7l3b (machine list, editor and card, the due list's "inactive" badge), each merged before the next.
3. **Machine screens:** 7l3b extends the existing `MachinesPage` and `MachinePage` instead of replacing them with a generic catalogue page.
4. **Masking note** on the customer screen: "Name hidden: private customer's personal data. Viewing it requires the 'View customer personal data' permission." It names the permission in words, never by its code. Permissions have no display name of their own yet, so the wording lives in the client's resources.

### 14.9 After 7m (product owner, 30 November 2026)

1. **"Norm hours need review"** stays as built: anyone holding `Fleet.ServiceWork.Edit` clears it by saving the work (service engineers know norm hours best). No new permission.
2. **7n split** into 7n1 (server: SS500 on archived references in every document write, API and database) and 7n2 (the shared pickers), each merged before the next.
3. **Added to 7n1:** an archived service work cannot be added to a new or edited service order; a service order refuses an archived customer, alongside the decommissioned-machine rule.
4. **New writes only:** documents already open keep working; the archive guards already stop an entry from being archived while open documents use it.

### 14.10 Start of 7n1 (product owner, 30 November 2026)

1. **Archived customer:** no separate check on drafts. A customer with machines that are not decommissioned cannot be archived (the #249 guard, `fleet.customer_archive_reasons`), so an archived customer has only decommissioned machines, and readings and drafts are already refused through the machine. A test confirms this (7n1b). Manual creation and edits of an order refuse an archived customer in the API and the database.
2. **A trigger re-checks only the references a write inserts or changes** (`UPDATE OF <column>`, `IS DISTINCT FROM`); an unrelated edit never fails on an older reference.
3. **Fleet's part copy may lag the catalogue:** a service-order line whose part is missing from `fleet.part_snapshot` passes the database check, as the kit check of 7m2 does. This is acceptable because Inventory's kit reservation and issue read the real part (the source of truth), so an archived part can never be reserved or issued.
   - **Procurement's warehouse copy may lag too** (product owner, 30 November 2026, after 7o1b). A purchase order whose hub is missing from `procurement.warehouse_snapshot` passes the active-hub check. This is acceptable only because Inventory is the source of truth. In 7p, Inventory's expected receipt must check the real warehouse and refuse an archived one, with a test.
4. **One sentence for both sides:** `util.raise_archived_reference` (platform 0012) raises "The <what> <code> is archived and cannot be chosen." with SS500, the words of `CatalogErrors.ArchivedReference`. `ArchivedReferenceParityTests` sends each case through the API and straight to the database and requires the same code and sentence.
5. **Split:** 7n1a covers the platform function, transfers and stock adjustments; 7n1b covers service-order lines, works and the customer rule. Each is merged before the next.

### 14.11 7n2 pickers (product owner, 30 November 2026, after 7n1)

1. **7n1 accepted**, including both findings in 12.1.
2. **Pickers never offer what the server refuses.** A route whose source or destination warehouse is archived is not offered, even though the route itself is active. The same rule applies everywhere: inactive parts, archived service works, archived customers and decommissioned machines. Each picker reads a server list that applies the server's own rule, so the two cannot drift:
   - the transfer form takes its hubs from `GET /api/v1/inventory/warehouse-routes/lookup` (active routes between active warehouses);
   - parts come from the parts lookup, which leaves archived parts out;
   - a stock position whose hub or part is archived offers no adjustment and shows the server's sentence (`StockPositionDetails.adjustBlockedBy`, from `ActiveReferences`).
3. **Split:**
   - **7n2a:** Inventory (transfer form, part pickers, stock position).
   - **7n2b:** Fleet:
     - the machine picker leaves decommissioned machines out, and an archived customer has only those (14.10);
     - service works are limited to the active works that apply to the machine;
     - the part pickers of the repair form and the kit editor;
     - no "New order" on a decommissioned machine's card.

   Each is merged before the next. Then 7o → 7p → 7q.

### 14.12 Purchase orders (product owner, 30 November 2026, before 7o1)

1. **Threshold per currency.** `procurement.approval_threshold` is a table, one row per currency, holding the amount. There is no FX conversion. A currency without a threshold always requires approval, which is the safe default. This replaces the single-row `approval_policy` of 5.1.
2. **Decided at submit.** "Approval required" is decided and stored on the order at submit (`purchase_order.approval_required`). Later threshold changes never affect a submitted order. Changing a threshold needs its own permission and is audited.
3. **Brand scope.** The approver must hold scope for every brand on the order's lines, as for transfers. Holders of "any brand" approve every order.
4. **Four-eyes.** The author can never approve their own order, the Superadministrator included. This is enforced in the API and in the database.
5. **Return to draft** clears any approval. Resubmission re-evaluates the threshold.
6. **Concurrent approvals.** Approval needs If-Match. The second of two concurrent approvals gets 409, never a double approval.
8. **A release is not an approval** (owner, 30 November 2026). Four-eyes applies only to orders that require approval. An order released automatically at or below the threshold stores `approval_required = false` at submit. It has no approval, so `approved_by` stays NULL: recording the submitter there would read as a self-approval in audits and reports. The release itself is recorded separately in `released_by`, `released_at` and `release_kind` (`AUTO_BELOW_THRESHOLD` or `APPROVED`). Database rules:
   - `approved_by IS NULL OR approved_by <> created_by`;
   - `release_kind = APPROVED` requires `approved_by`.

   The screen and the audit trail show "Released automatically: below the EUR threshold" (with the order's currency). Built in 7o1b.
7. **Split** (approved): **7o1** covers the thresholds and their permission, creating a draft, its lines and submitting it. 7o1 is split once more, as 7k and 7l were: **7o1a** covers Procurement's warehouse copy, the thresholds and the two new permissions (`Procurement.PurchaseOrder.View`, `Procurement.ApprovalThreshold.Edit`). **7o1b** covers the purchase-order aggregate with create, lines and submit. The warehouse copy is needed because a purchase order must refuse an archived hub (4.1); it is event-fed like Fleet's (ADR 0029), not a synchronous call. **7o2** covers approve (four-eyes, brand scope, If-Match), return to draft, export, cancel, `allowedActions` and "refresh prices". Each is merged before the next; then 7p → 7q.

### 14.13 Coverage checkpoint after 7o1b (product owner, 30 November 2026)

1. **The figure after 7o1b was 74.0 %**, below the 74.6 % checkpoint. The line rules were already extracted into `OrderLineRules` and unit-tested.
2. **The remaining pure rules are extracted inside 7o2**, not in a separate PR:
   - the purchase-order list query (paging bounds, unknown status);
   - the summary mapping (status spelling, release note);
   - the threshold set and remove decisions (create or change, If-Match, not found);
   - the reference rules of creating an order (unknown supplier; a hub missing from the copy passes, an archived one is refused).
3. **7o2's own rules are pure functions with unit tests from the start:** four-eyes, brand scope, `allowedActions`, return to draft, and the If-Match conflict.
4. **The figure is reported after 7o2 and should be at least 74.6 %.**
5. **7p:** the expected receipt checks the real warehouse in Inventory and refuses an archived one, with a test (see 14.10 item 3).

### 14.14 Purchase-order events and receipts (product owner, 30 November 2026, after 7o2)

1. **Coverage 74.2 % after 7o2 accepted**, without reflection tests; recovered in the pure rules of 7p and 7q.
2. **Every SQL refusal assertion states its fixture** (12.1, PR #279): the row it is about exists and is in the expected state.
3. **Return to draft has its own event**, `PurchaseOrderReturnedToDraft`; Inventory removes the order's expected receipts as for a cancellation.
4. **Received goods are never undone.** An order with any goods received cannot be returned to draft (API and database). Cancelling an order that has receipts (`partially_received`) is allowed: it closes the remaining quantities, and what was received stays received and in stock. A fully received order cannot be cancelled.
5. **Order revision.** Every status change raises `procurement.purchase_order.revision` (a trigger, so SQL writers get it too). Every purchase-order event carries it, and Inventory applies an event only if its revision is newer than the last one it handled for that order. So Released → ReturnedToDraft → Released arriving out of order never deletes live expected receipts. Tested in 7p2.

Decisions taken for this (recorded here, PR 7p1):

- **`PurchaseOrderReleased` replaces the planned `PurchaseOrderApproved`** (5.3). An order is released either automatically below its threshold or by an approval, and a release is not an approval (14.12 item 8). Inventory needs the release in both cases.
- **Events are written only when Inventory holds or may hold expected receipts:**
  - `PurchaseOrderReleased` on an automatic release at submit and on an approval;
  - `PurchaseOrderReturnedToDraft` when a released order returns;
  - `PurchaseOrderCancelled` when a released, exported or partially received order is cancelled.

  Cancelling a draft or a pending order writes nothing, since Inventory never had its receipts.
- **A release Inventory refuses is parked, not lost** (product owner, 30 November 2026, during 7p2; ADR 0029 amendment 4). The release already happened in Procurement, so Inventory records the refusal of an archived hub with its reason instead of raising. The message is acknowledged once. `inventory.v_refused_expected_receipt`, the gauge `smartspare.inventory.refused_expected_receipts` and the alert `ss-refused-expected-receipt` make it visible, and a newer event of the order clears it. It is part of the accepted event-lag window. Showing the refusal on the purchase order (an event back to Procurement and a flag) is future work, tracked in #281.
- **Split** (approved pattern, as 7k and 7l): **7p1** is Procurement: the two rules, the revision and the three events in the outbox. **7p2** is Inventory: `inventory.expected_receipt` with revision-gated apply functions and consumers. 7p2 also covers the archived-warehouse refusal (14.10 item 3: SS500 on a release for an archived hub, which dead-letters for an operator), the open-receipt reason in `inventory.warehouse_archive_reasons`, and the X13 objects reading the copy. Each is merged before the next.

### 14.15 Goods receipts (product owner, 30 November 2026, after 7p2)

1. **Split approved:** **7q1** is the Procurement goods receipt and its event. **7q2** is Inventory's `RECEIPT_PO` from the event and the topology round trip. Each is merged before the next.
2. **A receipt never exceeds the open quantity of its line.** No tolerance was decided, so an over-receipt is refused (SS403) in the API and the database.
3. **No receipt against a cancelled order or one returned to draft**, nor against a draft, pending or received order (SS300).
4. **One receipt line gives exactly one `RECEIPT_PO` movement**, enforced by a database key (`inventory.goods_receipt_posting`, 7q2), not only by the inbox.
5. **Partial receipts** reduce the open quantity, and the order becomes partially received, then received.
6. **A posted goods receipt is final.** A wrong receipt is corrected with a stock adjustment with the reason `GOODS_RECEIPT_ERROR` (seeded in every database), and the order's open quantity is not restored. A reversal (storno) document is out of scope, an accepted limitation recorded in [ADR 0031](../adr/0031-goods-receipt-as-a-final-document.md) and tracked in #282.
7. **Decisions taken for this** (ADR 0031): one SECURITY DEFINER write path creates and posts the receipt in one step; `GoodsReceiptPosted` carries each received line and each touched order's full open state with its revision, so a receipt that overtakes its order's release keeps Inventory right; until 7q2 the function still wrote the movement itself, so `main` kept receiving stock. 7q2 moved the movement to Inventory (`inventory.post_goods_receipt`, keyed by `inventory.goods_receipt_posting`), and the topology test carries `GoodsReceiptPosted` over RabbitMQ from the Procurement service to the Inventory service.
8. **#285 (readers still in Features):** not now. It goes after 7q if time remains before 6 December, otherwise in stage 11. If the 75 % stage-end coverage target is reached partly through these moves, that part is reported separately ("moved out of the metric") from coverage gained by tests (product owner, 30 November 2026).

### 14.16 Start of 7r (product owner, 30 November 2026)

1. **Split approved:** **7r1** order list and detail; **7r2** new order, draft editing and the thresholds card; **7r3** goods receipts, mobile-first. Each is merged before the next.
2. **`approveBlockedBy`** on the order details: why approve is not offered on an order waiting for approval, built from the same `OrderDecisions` rules as the refusal, like `adjustBlockedBy` on a stock position. Additive, with its API_DOCUMENTATION row, OpenAPI example and smoke sample. *Confirmed by the product owner (1 December 2026):* the author gets the four-eyes sentence whatever their permissions, because no right lets an author approve, so the planner who submitted an order sees it too; an approver whose brands do not cover every line gets the brand-scope sentence; a user who is no approver at all gets nothing (there is nothing to explain). For an author who is also out of scope, the screen shows the four-eyes sentence while the refusal would name the brand scope first; both are true. Each of the three cases has a unit test (`OrderDecisionsTests`) and an end-to-end test (`PurchaseOrderApiTests.Approve_blocked_by_names_four_eyes_for_the_author_scope_for_an_approver_and_nothing_for_others`, PR 7r2).
3. **History of a purchase order: built, not cut.** The cut trigger never fired, so the history panel stays. The audit trail already records every step on the order row (`approved_by`, the release, the status, and the reasons of return to draft and cancel through `app.reason`), so 7r1 adds `GET /api/v1/procurement/purchase-orders/{id}/history` on the catalogues' mechanism (`audit.record_history`; `procurement.purchase_order` joins `audit.history_table` in `procurement/0021`) and the history panel on the order page. Refresh prices changes the lines; the line trigger rewrites the order's total under the same transaction, and the step now records the fixed reason "Prices refreshed to the supplier's current prices", so the history names who refreshed. Account ids and the revision are left out of the panel, because each entry names who acted. The timeline from the order's own timestamps stays beside it.
4. **Urgent:** a chip on the rows only, no server filter.
5. **#287** (handoff after 7q) was merged first.
6. **The part picker reads its own server list (7r2, under 14.11 item 2).** `GET /api/v1/procurement/suppliers/{id}/orderable-parts` lists what a new line accepts today: an active part, an active part supplier, a price in effect today in the supplier's currency. The supplier-parts list could not serve, because it includes parts withdrawn from the catalogue and offers priced in another currency, which a new line refuses (SS500, SS402). The rule `OrderableOffers` sits beside `OrderLineRules`, and a unit test holds them in step. Quantity terms are shown (minimum and pack size) and a new line starts at the minimum; the server's SS400 sentence, with the nearest valid quantity, is shown as it comes.
7. **Goods receipts on the phone (7r3).** The hub picker lists the user's own hubs first (`HomeWarehouseIds` of `/bff/me`) and chooses the only one of a keeper with one hub. The open lines come from `receivable-lines`; each quantity starts at the open quantity, which is also the field's maximum, so the screen cannot send an over-receipt, and the pure `ReceiptLines` rule names the line if one gets through. A refusal (SS403, SS302, SS300) shows the server's sentence and reads the open lines again. A posted receipt offers no action and says how a mistake is corrected (ADR 0031).

### 14.17 E2E scenarios (product owner, 1 December 2026, at the start of 7s)

1. **Real, separate users.** The procurement scenario uses three demo users: a buyer creates an order above the threshold and sees the four-eyes note instead of Approve, a second user (the brand manager of the line's brand) approves, and a keeper receives it at phone width. The Superadministrator never runs a whole flow: it would bypass what the scenario proves.
2. **Each scenario ends in the other module.** Its last step checks the effect where it lands (e.g. the RECEIPT_PO and the stock in Inventory after a receipt, the expected receipts gone), not just the screen.
3. **Three viewports, one per person.** Every scenario uses all three widths (1280 × 800, 820 × 1180, 390 × 844), each actor at the width of their real device; a scenario is not repeated per width.
4. **Light layout check.** Every screen the scenarios touch is opened at 390, 820 and 1280 px as the user who works there, asserting no horizontal scroll, the primary action visible and no console error; no business steps, one sign-in per user for all three widths (`LayoutCheckTest`, extended by each 7s PR).
5. **Split** (as 7k and 7l): **7s1** scenario B (procurement) with the layout check; **7s2** scenario A (rights); **7s3** scenario C (master data). Each is merged before the next.
6. **Scenario A as built (7s2).** The PNV keeper (`lukas.vaitkus`) is signed in on a phone; the administrator moves the employee to the brand-manager position and makes them a brand's manager on a desktop, then sees both rights with their origin on the users page on a tablet. Brand managers are assigned on `/admin/responsibilities`, not on the brand page as plan 7 says, since #210 made the assignment administrator-level. A position or assignment change rotates the security stamp (1.4), so the keeper's open session ends within the check interval and the next sign-in carries the role and the brand; the test checks Identity's projection (`iam.employee_responsibility`) of the assignment Inventory made, and the session through `/bff/me`. After the employee leaves, the phone is signed out within the interval and a new sign-in is refused at once. The E2E host uses a 5-second check interval (a setting; production keeps 30 seconds).
7. **Scenario C as built (7s3).** The mechanism is shown on the warehouses catalogue rather than parts: parts arrive through the import screen (covered by `ImportScreenTest`), while warehouses use the generic CSV panel and have copies in three other modules. The planner imports a new hub on a desktop (dry-run preview, nothing written, then Apply), and Fleet's, Identity's and Procurement's copies receive it; the administrator on a tablet is refused archiving Klaipėda with its reasons (stock, open transfers, kit holds, service orders, machines, expected purchase orders, a responsible employee), then archives the new hub, and the copies mark it archived; the planner on a phone restores it, and the copies mark it active again.

### 14.18 Date-proof demo data and the demo refresh (product owner, 1 December 2026, after 7s)

1. **The review tag holds.** "Load demo data" on `review-2026-12-01` passes with the database clock at 1, 2, 5 and 10 December 2026 (2,000 SKUs), so no new review tag was set and the experts need no notice (12.1).
2. **Date-proof demo data, option A.** The fix is merged through a PR whose CI proves it: the integration job loads T001 at 300 SKUs on today + 1, 7, 30, 60 and 90 days and on 2 and 3 January and 16 February 2027 (`tools/check.sh demo-dates`). A separate job loads the demonstrated size, 2,000 SKUs, on today and the three key dates. **A job in every PR, not a daily schedule**: it runs in parallel with the integration job and builds only the MigrationRunner, so it adds no wait, and a daily run would only report a break after it reached `main`, as on 1 December. The PR merges only when both are green.
3. **A demo refresh follows in its own PR** (rebuild, never shift dates in append-only data; refused outside an environment marked as a demo; an explicit confirmation; logged), with an AppHost command, a CLI form, a manually triggered Container Apps job recorded on #85, an aged-data fallback check from 14 December 2026 to 3 January and 16 February 2027, and an operations page with a demo-day checklist. Its design and effort are agreed before it starts.
4. **Then 7t.**
5. **The refresh design, approved** (product owner, 1 December 2026), with both consequences: the demo's audit trail is wiped with the demo data (the refresh log is kept and audited), and the services should be idle during a refresh. Three additions:
   1. **TRUNCATE only by the owner.** TRUNCATE bypasses the append-only triggers, so only the role the refresh runs as holds it; no application role ever does, and the privilege self-check reports any grant. ADR 0032 states that the ledger, the audit trail and the price history are immutable for the application, and only the demo refresh, under its own role and the demo mark, may truncate them.
   2. **Messages.** The refresh purges the application's queues (RabbitMQ locally, CloudAMQP in Azure) and truncates outbox and inbox. In Azure it reaches CloudAMQP with the services' AMQP URL from Key Vault; the queues are listed through the management API derived from that URL (HTTPS on the instance host) and purged over AMQP.
   3. **Stable identities.** The same records with the same ids and codes after every refresh (identities restarted, fixed seeds), checked by the integration test, FT724KLP2024DEMO and CUST-000142 among the named records.
6. **The aged-data fallback check moves to stage 10 (option A)**, before the first Azure deployment, recorded on #85: load at 14 December 2026, then the data-quality checks and the due-list, reservation and expected-receipt views at 3 January and 16 February 2027, with the accepted bands stated. Option B would have eaten into stage 8's ML window, and option C would have cut documentation, which is never cut. **#285 moves to stage 11.**
7. **Seed snapshot with a drift check** (approved): `db/demo/migration_seed.sql` is what the migrations seed, dumped from a freshly migrated database; `tools/demo_dates.sh` fails when it differs, and `UPDATE_SEED=1` regenerates it.
8. **T001 in the runner: the `PsqlScript` executor, not a demo-tools image** (the product owner asked for the one with less risk at similar effort). Both run real T001; they differ in where the risk sits.
   - The executor is a second interpreter of the psql subset T001 uses (`\set`, `\if :{?var}`, `\gset`, `:var`), and any other meta-command fails. Its drift risk is closed by `DemoRefreshTests` in every PR: the same T001 through real psql and through the refresh must give identical tables and named records. `BootstrapScript` is a precedent in the same image.
   - A demo-tools image (official PostgreSQL image, real psql, a script) would still need the runner for the password hashes (ASP.NET Core Identity), so a two-step job. It would be the pipeline's first Dockerfile image (new ACR repository, generated deploy workflow, Debian base scanning), all landing in stage 10, and the safety checks, the purge and the log would be bash.
   - **The estimate is unchanged: about 2.0 PR-days in stage 7.**

### 14.19 Requirements, the BA's changed statements and the supplier file (product owner, 1 December 2026, after 7u)

1. **The BA source** for 7t is the English main version of the business analysis (`BA_Gorgun_Sergei.docx`), read from the owner's files and never copied into the repository; REQUIREMENTS.md cites it as the source. The BA defines NFR01–NFR09, so plan section 9 and #173 read "NFR01–NFR09".
2. **Everything the BA defines is recorded:**
   - UC01–UC08: UC03–UC08 appear only on the use-case diagram (Figure B.8), with their title and actors;
   - US01–US18, and the Won't items W01–W02;
   - NFR01–NFR09;
   - the transition requirements TR-01–TR-03 (Appendix C.2);
   - the localisation rules (C.3) and the compliance rules (2.8).

   Each is recorded as the BA states it, never invented. BA requirements outside stage 7 are listed as "planned, stage N (#issue)" with no code or test.
3. **BA statements that later decisions changed** are kept verbatim, with a "Changed by" column naming the ADR or plan decision and then the trace to what was built:
   - NFR04 (JWT bearer tokens): ARCHITECTURE_DECISIONS section 14, ADR 0016;
   - CQRS through MediatR, replaced by own handlers: ADR 0005;
   - C.3 "EUR only": ADR 0030;
   - US14's €5,000: plan 14.12;
   - 2.8 "farm owners only as pseudonymised ids": **ADR 0033**. It relaxes a GDPR requirement, so it is a full ADR and not only plan 14.5–14.7.

   An inconsistency inside the BA is stated, not resolved silently. For example, US03 names the Brand Manager and UC03 the Central Planner; the build makes the right configurable per position (ADR 0026, ADR 0028).
4. **The supplier file of an exported purchase order is built before 7w** (12.1 finding of 7u). The cut trigger never fired, so the item was never cut, and an Export step that exports nothing reads as a bug. Scope:
   - `GET /api/v1/procurement/purchase-orders/{id}/export.csv`, with the supplier part numbers, quantities, prices, currency and expected date;
   - the button on the order page, shown only when the export action is allowed;
   - the export step and the file stay consistent: one of the two designs is chosen and recorded in its PR;
   - API_DOCUMENTATION, an OpenAPI example, a smoke sample, unit tests of the file builder and an integration test;
   - no personal data in the file: supplier contact details are not part of it.

   JSON and PDF (BA scope item 6; US17 is a Could) are #302 (`future`); US17 is traced as "CSV built; JSON/PDF: #302".

   *As built (#304):* the export step produces the file. On the order page one click exports the order and downloads `GET /api/v1/procurement/purchase-orders/{id}/export.csv`, and a "Supplier file (CSV)" link stays while the order is exported, partially received or received. Before the export the endpoint answers 409 `Procurement.NotExported`. The rule is the pure `SupplierOrderFile` in Domain; the reader only loads.
5. **Matrix drift test:** TRACEABILITY.md is checked like API_DOCUMENTATION.md. A test fails when a code path or a test name in the matrix no longer exists.
6. **Order:** 7u (done, #301) → ADR 0033 → 7t → the supplier file → 7v → 7w.

### 14.20 Gaps found by the traceability matrix (product owner, 1 December 2026, during 7t)

1. **Stage 7 commitments are finished in stage 7:**
   - the data-quality checks of section 7 and the OpenAPI example check for procurement and identity (#317);
   - the database twins of the brand and manufacturer archive guards (#315), a standing-rule bug, so before the next feature PR;
   - the audit purge job (#316), a compliance gap, so also before the next feature PR. Its Container Apps cron entry is recorded on #85 next to reservation expiry and outbox retention, never cut;
   - the aria-labels on the transfer action buttons (BA 2.8), done in 7t.
2. **No BA Must goes to `future`.** Every Must story has a stage before 3 January (8, 9, 10 or 11) or an explicit descoping by ADR. US02 (editing and importing maintenance plans, with TR-03) is a Must and goes to stage 11 (#311). US07, US09 and US10 stay in stage 8 (#305, #306).
3. **Placement of the other BA gaps:**

   | Stage | Gaps |
   |---|---|
   | 8 | ML pipeline and NFR02 timing (#305); recommendation engine and explain view (#306) |
   | 9 | the audit ledger screen (#307) |
   | 11 | the keeper notification of UC02 step 8 (#312); European number format and the Europe/Vilnius display zone (#313); the axe-core contrast check inside the layout check (#314) |

4. **Stage 10 (13–14 December) takes nothing new:** it already holds the first deployment, the cron jobs, the demo refresh job and the aged-data check. These go to stage 11, before the pre-defence:
   - the k6 load test (NFR01, with US03's update time; #308);
   - the OWASP ZAP scan (NFR04), starting with a baseline scan in CI (#309);
   - the availability check and the restore drill (NFR09; #310).

   Stage 11 therefore holds these BA gaps besides the review fixes.
5. **Two test gaps closed in 7t:** a reading within 50 h of the next service drafts it (US05), and no commercially licensed mediator, bus or mapper package (BA 2.8, licences).
6. **Order of the remaining stage 7 PRs:**
   1. 7t;
   2. the archive twins (#315);
   3. the audit purge job (#316);
   4. the data-quality and OpenAPI example checks (#317);
   5. the supplier CSV (#304);
   6. 7v;
   7. 7w.
7. **Margin to 6 December**, estimated after 7t:

   | Item | PR-days |
   |---|---:|
   | Archive twins | 0.5 (SQL with the full database steps) |
   | Audit purge job | 0.5 |
   | Data-quality and example checks | 0.75 |
   | Supplier CSV | 0.5 |
   | 7v | 0.5 |
   | 7w | 0.75 |
   | **Total** | **3.5** |

   This is against about four and a half working days (2–6 December). The margin is therefore about one day, and the expert reviews from 2 December take priority. If fixes from the reviews arrive, the cut order of 13.3 applies from the next day, and the owner is told the same day.

### 14.21 Working rules and the release (product owner, 1 December 2026, during 7u–7w)

1. **Heavy steps run in CI, not locally**, unless the owner asks: integration tests and the database steps (`database`, `schema-diff`, `upgrade`). A schema-diff failure is fixed from the CI diff in a follow-up commit. Never several background jobs at once (the machine ran out of memory on 1 December).
2. **One PR at a time when PRs share files**: the SQL manifest, the matrix summary of TRACEABILITY.md, pinned counts. The next is branched only after the previous one merged. Parallel PRs cost two replacement PRs (#320 → #322, #321 → #324), because force-push is not available.
3. **The coverage change is reported in two lines**, "added by tests" and "moved out of the metric" (13.4).
4. **#256** (permission display names) is an enhancement, not a review fix, so it moves from v0.7.0 to `future` at the release.
