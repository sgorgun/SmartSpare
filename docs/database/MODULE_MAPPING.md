# SmartSpare — Database Ownership per Module (Stage 2 Plan)

Status: **stage 2 complete** (PR 2e, 17 November 2026). The decisions of [ADR 0011](../adr/0011-database-ownership-per-module.md) are fully implemented: the database is built only by the EF Core migrations of each module, verified against the V016 database (section 6, section 7.2). What remains are the TRANSITIONAL cross-module objects (section 3.2), replaced in stages 3–8 (issues #11–#14).
Inputs: [ARCHITECTURE_DECISIONS.md](../architecture/ARCHITECTURE_DECISIONS.md) sections 2, 4, 5; ADR [0002](../adr/0002-modular-monolith.md), [0003](../adr/0003-module-boundaries-and-integration-events.md), [0004](../adr/0004-hybrid-ef-core-code-first.md), [0009](../adr/0009-azure-hosting-and-delivery.md); [DATABASE_DESIGN.md](DATABASE_DESIGN.md); `db/bootstrap`, `db/migrations/V001–V016` and `db/seed/R001` (removed in PR 2e; their schema is frozen in `db/baseline/v016_schema.sql`), `db/testdata/T001`, `db/tests`.

**Kept current to the end of stage 7** (PR 7u, 1 December 2026): the transitional objects replaced in stages 3–7 are marked done where they are listed, section 1.7a adds the objects created after stage 2, and section 3.5 lists the integration events, consumers and read-only copies as built. Only the Forecasting objects of stage 8 (X15–X17) and the Reporting exception (X19, X20) still cross a module boundary. The generated references beside it: [DATA_DICTIONARY.md](DATA_DICTIONARY.md), `db/ddl/smartspare_schema.sql` and the diagrams in `diagrams/`; the event flows are drawn in [MODULE_INTEGRATION.md](../architecture/MODULE_INTEGRATION.md).

This document maps every object of the current database (schema version 16) to the module that will own it, lists every dependency that crosses a module boundary and decides what replaces it, and splits the remaining stage 2 work into pull requests.

---

## 0. Summary of decisions

| # | Decision |
|---|---|
| D1 | Schema → module: `iam` → Identity; `catalog`, `inventory`, `raw`, `staging` → Inventory; `fleet` → Fleet; `procurement` → Procurement; `forecast` → Forecasting; `mart` → Reporting; `ref`, `util`, `audit` → Platform. `meta` is retired (replaced by EF migration history tables). |
| D2 | **Suppliers move to Procurement.** `catalog.supplier`, `catalog.supplier_part`, `catalog.supplier_price` become `procurement.supplier`, `procurement.supplier_part`, `procurement.supplier_price`. Section 2 of the architecture makes Procurement responsible for "suppliers and prices"; leaving them in `catalog` would make PO line validation (US12) and four-eyes approval (US14) read another module's schema. |
| D3 | **Platform is a shared kernel, not a module.** Foreign keys from module tables to `ref.*` stay (immutable, seeded reference data). Modules may call `util.*` and attach `audit.trg_row_audit`. The Platform never references a module (the FK `audit.audit_log.user_id → iam.app_user` is removed). On extraction, the Platform SQL is installed into each service database. |
| D4 | **All 33 cross-module foreign keys are removed** in stage 2 (section 2). The columns, their indexes and every intra-row CHECK stay; integrity moves to the owning module's handlers, read-only copies and events. |
| D5 | **Stage 2 is a structural port, not a behaviour change.** Cross-module *logic* (service-kit reservation, recommendation → transfer/PO, goods receipt, in-transit, stock position) is kept as clearly marked **transitional SQL** at the end of stage 2 so that the existing 97 assertions and the T001 demo data stay green. Each transitional object is replaced by an integration-event flow in the stage of its module (4–7) and removed there. |
| D6 | One DbContext per module plus a `PlatformDbContext`; each keeps its history in `<schema>.__ef_migrations_history`. Apply order: **Platform first, Reporting last**, the other five in between in a fixed order. Transitional cross-module views are created by the Reporting context, the only one allowed to read every schema. |
| D7 | SQL parts live in `db/sql/<context>/` and are embedded into the module assembly; migrations call them by resource name. Partitioned tables are created in SQL and mapped with `ExcludeFromMigrations()`. |
| D8 | Database roles: the current `app_*` capability roles are ported unchanged in stage 2. Per-module roles used with `SET ROLE` replace them in **stage 10** (together with Managed Identity), after the transitional cross-module functions are gone. |
| D9 | Database-side role and warehouse checks read transaction-local session GUCs set only by `SessionContextInterceptor`; the residual risk of self-set GUCs is closed by per-module roles in stage 10 (section 3.6). |
| D10 | Each module has a unit of work over its own DbContext; the transaction decorator resolves the module by the command's assembly, and integration events reach `outbox_message` in the same `SaveChanges` as the data (section 5.6, PR 2d). |

---

## 1. Ownership of every schema object

Legend for "Port as": **EF** = Fluent API in the module's DbContext; **SQL** = embedded script run by `migrationBuilder.Sql`; **SQL-P** = partitioned table, created in SQL and mapped with `ExcludeFromMigrations()`; **T** = transitional (section 3.2), removed in the stage shown.

Every table also has an implicit identity sequence (`GENERATED BY DEFAULT AS IDENTITY`), created by EF with `UseIdentityByDefaultColumn()`; sequences are therefore not listed separately. There are no free-standing sequences: document numbers use the `util.document_counter` table.

### 1.1 Platform (`ref`, `util`, `audit`; extensions; `PlatformDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `citext`, `pg_trgm`, `btree_gist`, `pgcrypto` | extensions | V001 | EF (`HasPostgresExtension`) |
| `REVOKE CREATE ON SCHEMA public` | privilege | V001 | SQL |
| `ref.unit_of_measure`, `ref.brand` (moved to Inventory as `catalog.brand` in PR 7h1, see below), `ref.machine_type`, `ref.part_category`, `ref.operating_condition`, `ref.movement_type`, `ref.demand_class`, `ref.season_phase`, `ref.agro_calendar_week` | tables (9) | V002 | EF |
| Reference rows of all `ref.*` tables | seed | R001 | SQL (idempotent upserts) |
| `util.document_counter` | table | V001 | EF |
| `util.trg_set_updated_at`, `util.trg_forbid_modification`, `util.trg_assign_document_number` | trigger functions | V001, V011 | SQL |
| `util.current_app_user`, `util.next_document_number`, `util.ensure_monthly_partitions`, `util.mask_email`, `util.mask_name`, `util.mask_phone`, `util.pseudonymise`, `util.try_numeric`, `util.try_date` | functions | V001, V010 | SQL |
| `util.require_app_user`, `util.require_role` | functions | V011 | SQL; `require_role` reads the session roles `app.user_roles` since PR 3c (section 3.1, X1, done) |
| `util.v_privilege_findings` | view | V015 | SQL |
| `audit.audit_log` + 48 monthly partitions + `audit.audit_log_default` | partitioned table | V009 | SQL-P |
| `trg_audit_log_immutable` on `audit.audit_log` | trigger | V009 | SQL |
| `audit.trg_row_audit` | trigger function | V009 | SQL (attached to module tables by the module migrations, see below) |
| `audit.purge_expired` | procedure | V009 | SQL |
| `REVOKE EXECUTE … FROM PUBLIC`, default privileges, grants on Platform objects | privileges | V015 | SQL |

### 1.2 Identity (`iam`; `IdentityDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `iam.app_user`, `iam.role`, `iam.user_role`, `iam.user_brand` | tables | V004 | EF |
| Application roles (6 rows of `iam.role`) | seed | R001 | SQL |
| `trg_app_user_updated_at` | trigger | V004 | SQL |
| `trg_audit` on `iam.app_user` (PII excluded), `iam.user_role`, `iam.user_brand` | triggers | V015 | SQL |
| `iam.user_has_role` | function | V004 | SQL |
| `iam.anonymise_user` | function | V015 | SQL |
| `iam.v_app_user_masked` | view | V014 | SQL; module-local since PR 3c: returns `home_warehouse_id`, created by the Identity migration `ModuleLocalMaskedUserView` (X18, done) |
| Column-level grants on `iam.app_user` | privileges | V015 | SQL |

### 1.3 Inventory (`catalog`, `inventory`, `raw`, `staging`; `InventoryDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `catalog.part`, `catalog.part_analogue` | tables | V003 | EF (trigram GIN indexes via `HasMethod("gin").HasOperators("gin_trgm_ops")`) |
| `trg_part_updated_at`, `trg_audit` on `catalog.part` | triggers | V003, V015 | SQL |
| `inventory.warehouse`, `inventory.warehouse_route` | tables | V003 | EF |
| Warehouses (7) and routes (42) | seed | R001 | SQL |
| `inventory.reservation_status`, `inventory.transfer_status` | enums | V005 | EF (`HasPostgresEnum`) |
| `inventory.warehouse_part`, `inventory.stock_balance` (generated column `available_qty`), `inventory.stock_reservation`, `inventory.transfer_order`, `inventory.transfer_order_line`, `inventory.demand_exception` | tables | V005 | EF |
| `inventory.stock_movement` + 60 monthly partitions + `inventory.stock_movement_default` | partitioned table | V005 | SQL-P |
| `trg_warehouse_part_updated_at`, `trg_transfer_order_updated_at`, `trg_transfer_order_number` | triggers | V005, V011 | SQL |
| `trg_stock_movement_apply`, `trg_stock_movement_immutable`, `trg_stock_reservation_guard`, `trg_stock_reservation_sync`, `trg_transfer_order_status_guard`, `trg_transfer_line_editable`, `trg_demand_exception_validate` | triggers | V011 | SQL |
| `trg_audit` on `warehouse_part`, `stock_reservation`, `demand_exception`, `transfer_order`, `transfer_order_line` | triggers | V015 | SQL |
| `inventory.trg_stock_movement_apply`, `trg_stock_reservation_guard`, `trg_stock_reservation_sync`, `trg_transfer_order_status_guard`, `trg_transfer_line_editable`, `trg_demand_exception_validate` | trigger functions | V011 | SQL |
| `inventory.approve_transfer`, `inventory.cancel_transfer`, `inventory.flag_exceptional_demand`, `inventory.find_exceptional_demand_candidates` | functions | V011 | SQL |
| `inventory.dispatch_transfer`, `inventory.receive_transfer` | functions | V011 | SQL; read the session's `app.home_warehouse_id` since PR 3c (X2, done) |
| `inventory.expire_soft_reservations` | function | V011 | SQL; module-local since stage 6 (X5, PR 6g3): returns the expired lines, the job publishes `ServiceKitReservationExpired` |
| `inventory.fn_in_transit_qty` | function | V011 | SQL; module-local since PR 7p2 (`inventory/0035`): reads the copy `inventory.expected_receipt` instead of `procurement` (X13, done) |
| `inventory.v_in_transit`, `inventory.v_stock_overview` | views | V014 | SQL; module-local since PR 7p2 (`inventory/0035`): expected receipts from the copy (X13, done) |
| `raw.import_source`, `raw.import_status` | enums | V010 | EF |
| `raw.import_batch`, `raw.part_catalog_row`, `raw.demand_history_row` | tables | V010 | EF |
| `staging.part_catalog`, `staging.demand_history`, `staging.import_error` | tables | V010 | EF |
| `staging.validate_part_catalog`, `staging.load_part_catalog`, `staging.validate_demand_history`, `staging.load_demand_history`, `staging.process_batch` | functions | V013 | SQL |
| Grants on the four schemas | privileges | V015 | SQL |

### 1.4 Fleet (`fleet`; `FleetDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `fleet.machine_status`, `fleet.reading_source`, `fleet.service_order_status` | enums | V006 | EF |
| `fleet.customer`, `fleet.machine_model`, `fleet.machine`, `fleet.engine_hours_reading`, `fleet.maintenance_plan`, `fleet.maintenance_plan_part`, `fleet.service_order`, `fleet.service_order_line` | tables | V006 | EF (`ix_machine_vin_trgm` GIN, partial unique `uq_service_order_machine_plan_due`) |
| `trg_machine_updated_at`, `trg_service_order_updated_at`, `trg_service_order_number` | triggers | V006, V011 | SQL |
| `trg_engine_hours_validate`, `trg_engine_hours_apply`, `trg_engine_hours_immutable`, `trg_service_order_status_guard` | triggers | V012 | SQL |
| `trg_audit` on `machine`, `maintenance_plan`, `maintenance_plan_part`, `service_order` | triggers | V015 | SQL |
| `fleet.trg_engine_hours_validate`, `fleet.trg_engine_hours_apply`, `fleet.trg_service_order_status_guard` | trigger functions | V012 | SQL |
| `fleet.fn_maintenance_due` | function | V012 | SQL |
| `fleet.log_engine_hours` | function | V012 | SQL; drafts through the module-local `create_service_order_draft` |
| `fleet.create_service_order_draft`, `fleet.complete_service_order`, `fleet.cancel_service_order` | functions | V012 | SQL; module-local since stage 6 (X6 in 6g2, X7 in 6h2, X8 in 6h3): the kit flow is integration events (#12, closed) |
| `fleet.v_machine_maintenance_status`, `fleet.v_service_kit_shortage` | views | V014 | SQL; module-local since stage 6 (X10 in 6e, X9 in 6g1) |

### 1.5 Procurement (`procurement`; `ProcurementDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `procurement.supplier`, `procurement.supplier_part`, `procurement.supplier_price` (moved from `catalog`, D2) | tables | V003 | EF; `ex_supplier_price_no_overlap` (EXCLUDE USING gist) in SQL |
| `trg_supplier_updated_at`, `trg_supplier_part_updated_at`, `trg_audit` on `supplier_part`, `supplier_price` | triggers | V003, V015 | SQL |
| `procurement.po_status` | enum | V007 | EF |
| `procurement.purchase_order`, `procurement.purchase_order_line` (generated `line_amount`) | tables | V007 | EF |
| `trg_purchase_order_updated_at`, `trg_purchase_order_number`, `trg_po_line_validate`, `trg_po_line_total`, `trg_po_status_guard`, `trg_audit` on both tables | triggers | V007, V011, V012, V015 | SQL |
| `procurement.trg_po_line_validate`, `trg_po_line_total`, `trg_po_status_guard` | trigger functions | V012 | SQL (module-local after D2) |
| `procurement.submit_purchase_order`, `approve_purchase_order`, `export_purchase_order`, `cancel_purchase_order` | functions | V012 | SQL (module-local after D2) |
| `procurement.receive_purchase_order_line` | function | V012 | Removed in PR 7q1 (`procurement/0019`): the goods receipt is a Procurement document (`procurement.post_goods_receipt`); since PR 7q2 (`procurement/0020`) Inventory posts the `RECEIPT_PO` movement from `GoodsReceiptPosted` (X12, done, ADR 0031) |
| `procurement.v_purchase_order_overview` | view | V014 | SQL; module-local since PR 7o2 (`procurement/0017`): returns ids, resolved in C# (X14, done) |

### 1.6 Forecasting (`forecast`; `ForecastingDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `forecast.forecast_method`, `model_status`, `run_status`, `recommendation_kind`, `recommendation_status` | enums | V008 | EF |
| `forecast.ml_model_version`, `forecast.benchmark_result`, `forecast.forecast_run`, `forecast.demand_forecast`, `forecast.recommendation` | tables | V008 | EF (NFR08 CHECK `ck_recommendation_net_position` and all other CHECKs in Fluent API) |
| `trg_model_status_guard`, `trg_audit` on `ml_model_version`, `recommendation` | triggers | V015 | SQL |
| `forecast.trg_model_status_guard` | trigger function | V015 | SQL |
| `forecast.promote_model`, `forecast.fn_classify_demand` | functions | V012, V014 | SQL |
| `forecast.expire_open_recommendations` | procedure | V012 | SQL |
| `forecast.fn_stock_position` | function | V012 | **T** (reads Inventory, Fleet, Procurement) → stage 8 |
| `forecast.decide_recommendation` | function | V012 | **T** (writes Inventory, Procurement) → stage 8 |
| `forecast.v_recommendation_explained` | view | V014 | **T** (reads `catalog`, `inventory`, `iam`, suppliers) → stage 8 |

### 1.7 Reporting (`mart`; `ReportingDbContext`)

| Object | Kind | Source | Port as |
|---|---|---|---|
| `mart.refresh_log` | table | V014 | EF |
| `mart.mv_weekly_demand`, `mart.mv_demand_profile` (unique indexes for `REFRESH … CONCURRENTLY`) | materialized views | V014 | SQL |
| `mart.v_ml_training_set`, `mart.v_kpi_recommendation_acceptance`, `mart.v_kpi_dead_stock`, `mart.v_forecast_accuracy`, `mart.v_import_monitor`, `mart.v_data_quality` | views | V014 | SQL |
| `mart.refresh_all` | procedure | V014 | SQL |
| `audit.v_audit_log_masked` | view | V014 | SQL, owned by Reporting (section 3.3); stays in the `audit` schema in stage 2 |
| Transitional cross-module views and SQL functions (section 3.2) | — | V011–V014 | **T**, created by the last Reporting migration until their module stage |

### 1.7a Objects added after stage 2 (stages 3–7)

The tables above map the V016 database. These objects were created later by the module's own migrations; each lives in its owner's schema and reads no other module's schema. Column-level detail is in the [data dictionary](DATA_DICTIONARY.md). "Copy" marks a read-only, event-fed copy written only through a `SECURITY DEFINER` apply function (section 3.5).

| Module | Object | Kind | Stage, decision |
|---|---|---|---|
| Platform | `ref.assignment_role`, `ref.currency` | reference tables | 7 (ADR 0026, ADR 0030) |
| Platform | `audit.history_table`, `audit.record_history` | allow-list table, function (per-record history of catalogues and purchase orders) | 7 (ADR 0025) |
| Platform | `util.demo_refresh_log` | table | 7 (ADR 0032) |
| Platform | `util.require_permission`, `require_any_permission`, `require_brand_scope`, `require_hub`, `current_app_permissions`, `current_app_roles`, `current_brand_ids`, `current_warehouse_ids`, `current_home_warehouse_id`, `trg_require_write_permission`, `raise_archived_reference` | functions | 7 (ADR 0026, ADR 0028): permission, brand and hub checks from the session context |
| Identity | `iam.employee`, `iam.position`, `iam.position_role`, `iam.permission`, `iam.role_permission`, `iam.v_employee_masked`, `iam.anonymise_employee`, `iam.grant_default_permission` | tables, view, functions | 7 (ADR 0026, ADR 0028): rights come from positions and assignments |
| Identity | `iam.employee_responsibility`, `iam.responsibility_source` | copy (projection) | 7: from `ResponsibilitiesChanged`, newest event per record |
| Identity | `iam.brand_snapshot`, `iam.warehouse_snapshot` | copies | 7: from `BrandCatalogChanged`, `WarehouseCatalogChanged` |
| Identity | `iam.data_protection_keys` | table | 3 (ADR 0016): shared key ring |
| Inventory | `catalog.brand` (from `ref.brand`, PR 7h1), `catalog.manufacturer`, `catalog.brand_responsible`, `catalog.manufacturer_responsible`, `catalog.part_responsible` | tables | 7 (ADR 0025, ADR 0026) |
| Inventory | `catalog.v_part_analogue_group`, `catalog.v_part_successor`, `catalog.v_part_demand_key`, `catalog.trg_part_analogue_rules` | views, trigger | 7 (ADR 0027); `v_part_demand_key` is the stage 8 input |
| Inventory | `inventory.adjustment_reason`, `inventory.warehouse_responsible`, `inventory.warehouse_archive_reasons` | table, function | 7 (ADR 0025): the archive reasons are shared by the API guard and the trigger |
| Inventory | `inventory.reserve_service_kit`, `issue_service_kit`, `release_service_kit` | functions | 6 (X6–X8) |
| Inventory | `inventory.expected_receipt`, `inventory.expected_receipt_order`, `inventory.v_refused_expected_receipt` | copies, view | 7 (X13, ADR 0031): from the purchase-order events, applied only for a newer revision; refusals parked and visible |
| Inventory | `inventory.goods_receipt_posting`, `inventory.post_goods_receipt` | key table, function | 7 (X12, ADR 0031): one `RECEIPT_PO` per goods-receipt line |
| Inventory | `inventory.demand_week_publication`, `inventory.service_line_plan`, `inventory.claim_demand_weeks`, `inventory.demand_week_lines`, `inventory.record_planned_kit` | tables, functions | 8 (PR 8c1, ADR 0034): the weekly demand Forecasting copies, split into sale, repair and planned kit |
| Inventory | `inventory.employee_snapshot`, `inventory.fleet_hub_reference`, `inventory.v_archived_hub_in_use` | copies, view | 7 (ADR 0029): Fleet's hub references guard the warehouse archive |
| Fleet | `fleet.service_work`, `fleet.service_work_part`, `fleet.maintenance_plan_work`, `fleet.service_order_work` | tables | 7 (ADR 0025): `fleet.maintenance_plan_part` became a view, the sum of the works' kits (PR 7m2) |
| Fleet | `fleet.v_customer`, `fleet.anonymise_customer`, `fleet.sees_customer_personal_data` | view, functions | 7 (STAGE_7_PLAN 14.5, 14.7): masked customers |
| Fleet | `fleet.part_snapshot`, `fleet.brand_snapshot`, `fleet.warehouse_snapshot`, `fleet.employee_snapshot` | copies | 6–7 |
| Procurement | `procurement.supplier_contact`, `procurement.supplier_responsible`, `procurement.v_supplier_contact_masked`, `procurement.anonymise_supplier_contact` | tables, view, function | 7 (ADR 0025): contacts masked like customers |
| Procurement | `procurement.approval_threshold`, `procurement.lead_time_policy`, `procurement.approval_required`, `procurement.price_at`, `procurement.expected_arrival`, `procurement.return_purchase_order_to_draft` | tables, functions | 7 (ADR 0030, STAGE_7_PLAN 14.12) |
| Procurement | `procurement.goods_receipt`, `procurement.goods_receipt_line`, `procurement.post_goods_receipt` | tables, function | 7 (ADR 0031): a final document |
| Procurement | `procurement.part_snapshot`, `procurement.brand_snapshot`, `procurement.warehouse_snapshot`, `procurement.employee_snapshot` | copies | 7 |
| Forecasting | `forecast.primary_supplier_copy`, `forecast.lead_time_default_copy` | copies | 7 (ADR 0030): the stage 8 inputs, from `PrimarySupplierChanged` and `LeadTimeDefaultChanged` |
| Forecasting | `forecast.demand_week_copy`, `forecast.demand_week_revision`, `forecast.apply_demand_week` | copy, function | 8 (PR 8c1, ADR 0034, X21): from `DemandWeekChanged`, newer revision per hub x week wins |
| Forecasting | `forecast.demand_key_copy`, `forecast.demand_key_revision`, `forecast.apply_demand_keys`; `forecast.part_snapshot`, `forecast.apply_parts` | copies, functions | 8 (PR 8c2a, ADR 0034, X21 and X17): the non-trivial demand keys from `PartDemandKeysChanged` (whole set, newer revision wins); the parts with their brand id from `PartCatalogChanged` (newest event per part wins), and their category (PR 8f2a, a feature of the model) |
| Forecasting | `forecast.warehouse_copy`, `forecast.route_copy`, `forecast.apply_warehouses`, `forecast.apply_routes`; order terms on `forecast.primary_supplier_copy` | copies, functions | 8 (PR 8c2b, ADR 0034, X17): warehouses and their active routes from `WarehouseCatalogChanged` (routes only from an event that states them); MOQ, pack size and price in effect from `PrimarySupplierChanged` |
| Inventory | `inventory.route_publication`, `inventory.claim_route_warehouses`, trigger `trg_warehouse_route_publication` on `inventory.warehouse_route` | table, function, trigger | 8 (PR 8c2b, ADR 0034): a route write marks its origin warehouse; `inventory.demand-publish` sends it with its routes |
| Inventory | `inventory.demand_key_publication`, `inventory.claim_demand_keys`, `inventory.demand_keys`, trigger `trg_part_analogue_demand_keys` on `catalog.part_analogue` | table, functions, trigger | 8 (PR 8c2a, ADR 0034): the key set is marked dirty by every analogue write and published by `inventory.demand-publish` |
| Every module with events | `<schema>.outbox_message`, `<schema>.inbox_message`, `<schema>.purge_processed_messages` | tables, function | 2–6 (ADR 0003): the retention job of each module |

### 1.8 Retired

| Object | Why |
|---|---|
| `meta` schema, `meta.schema_migration` | Journal of `db/scripts/migrate.sh`; replaced by one `__ef_migrations_history` per context. |
| `db/scripts/migrate.sh`, `db/migrations/V001–V016` as the build path | Replaced by EF migrations at the end of stage 2 (PR 2e); the V-files stay in Git history as the reviewed baseline. |
| `tools/scaffold-efcore.ps1`, the global enum mapping in `PersistenceRegistration` | Database-first scaffolding is replaced by code-first configurations per module. |

### 1.9 Roles and grants

Cluster roles (`smartspare_owner`, `app_read`, `app_write`, `app_ml`, `app_audit`, `app_admin`, logins `smartspare_migrator`, `smartspare_api`, `smartspare_jobs`, `smartspare_reporting`) stay in `db/bootstrap/000_bootstrap_cluster.sql`: they are cluster-wide objects, and the migrator has no `CREATEROLE`. Grants of V015 are split by object owner: each module's SQL grants privileges **on its own objects** to the existing roles. See section 4 for the target per-module roles.

---

## 2. Cross-module foreign keys

33 FK constraints cross a module boundary (counted as declared in the migrations; partitioned tables clone FKs per partition, so `pg_constraint` shows more). All are removed in stage 2 (D4). The column, its index and its CHECKs stay; the index keeps "history of one user / document" queries fast.

FKs **to the Platform** (`ref.*`) are kept by decision D3 and are not listed as cross-module: `catalog.part → ref.brand / ref.part_category / ref.unit_of_measure`, `inventory.stock_movement → ref.movement_type`, `iam.user_brand → ref.brand`, `fleet.machine_model → ref.brand / ref.machine_type`, `fleet.machine → ref.operating_condition`, `forecast.ml_model_version / benchmark_result → ref.demand_class`. In each module DbContext the `ref` entity is mapped read-only with `ExcludeFromMigrations()`.

*Brand move (STAGE_7_PLAN 3.2, PR 7h1):* `ref.brand` became Inventory's catalogue `catalog.brand` with its ids, so `catalog.part → catalog.brand` and `catalog.brand_responsible → catalog.brand` are FKs inside Inventory. Fleet's `fleet.machine_model → ref.brand` FK was dropped. Fleet and Identity read brands from read-only copies with the same ids, `fleet.brand_snapshot` and `iam.brand_snapshot`. These are fed by `BrandCatalogChanged` and backfilled by the job `inventory.brand-catalog-publish`, and written only through `fleet.apply_brands` / `iam.apply_brands`. Reporting's views keep reading `catalog.brand`, its documented exception.

*Warehouse copies and Fleet hub references (ADR 0029, PR 7j1):* Fleet and Identity read warehouses from read-only copies with Inventory's ids, `fleet.warehouse_snapshot` and `iam.warehouse_snapshot`, fed by `WarehouseCatalogChanged`, backfilled by the job `inventory.warehouse-catalog-publish` and written only through `fleet.apply_warehouses` / `iam.apply_warehouses`; they no longer call Inventory, and `IWarehouseQueries` was removed in 7j1b. Fleet refuses an archived hub for a new service order or a machine's home hub (SS500, API and trigger). Inventory keeps `inventory.fleet_hub_reference`, one row per Fleet service order or machine with its hub and whether it is open, fed by `HubReferencesChanged`, backfilled by `fleet.hub-reference-publish` and written only through `inventory.apply_fleet_hub_references`, so the warehouse archive guard checks Fleet's conditions in Inventory's own schema.

*Employee copy (ADR 0029 amendment 2, PR 7j1c):* Inventory reads employees from `inventory.employee_snapshot` (id, code, display name, active, account id), fed by `EmployeeDirectoryChanged`, backfilled by `identity.employee-publish` and written only through `inventory.apply_employees`. Procurement (PR 7k2) and Fleet (PR 7l1a) keep the same copy for the names in their catalogues' history, `procurement.employee_snapshot` and `fleet.employee_snapshot`, written only through `procurement.apply_employees` and `fleet.apply_employees`. No module calls another module synchronously; only the gateway calls Identity (sign-in, session check, role permissions).

### 2.1 Actor columns → `iam.app_user` (15)

| FK | Replacement |
|---|---|
| `inventory.stock_movement.created_by`, `inventory.stock_reservation.created_by`, `inventory.demand_exception.flagged_by`, `inventory.transfer_order.requested_by / approved_by / dispatched_by / received_by` (4), `raw.import_batch.uploaded_by`, `fleet.engine_hours_reading.recorded_by`, `fleet.service_order.created_by`, `procurement.purchase_order.created_by / approved_by` (2), `forecast.forecast_run.requested_by`, `forecast.recommendation.decided_by`, `audit.audit_log.user_id` | **Plain `uuid` column, no validation needed.** The value always comes from the authenticated principal (`ICurrentUser` / `app.user_id`), never from user input. Users are never deleted, only anonymised (`iam.anonymise_user` keeps the row), so ids never dangle; the old `ON DELETE SET NULL` actions had no effect in practice. Display names are resolved in C# through `Identity.Contracts.IUserDirectory` (masked for callers without access to personal data). |

### 2.2 Warehouse references → `inventory.warehouse` / `inventory.warehouse_part` (8)

| FK | Replacement |
|---|---|
| `iam.app_user.home_warehouse_id` | Plain `smallint`; validated on user administration through `Inventory.Contracts.IWarehouseQueries`; exposed to the BFF as a claim (used by X2). **Superseded by [ADR 0026](../adr/0026-employee-derived-authorization.md):** hub access comes from warehouse assignments (`inventory.warehouse_responsible`, PR 7d) and the column is dropped in PR 7e. |
| `fleet.customer.region_warehouse_id`, `fleet.machine.home_warehouse_id`, `fleet.service_order.warehouse_id` | Plain `smallint`; checked against Fleet's warehouse copy `fleet.warehouse_snapshot` (ADR 0029): no new service order or home hub at an archived hub. Warehouses are archived, never deleted. |
| `procurement.purchase_order.warehouse_id` | Plain `smallint`; validated in the Procurement handler (stage 7, PR 7o; `IWarehouseQueries` was removed in 7j1b, ADR 0029). |
| `forecast.recommendation.donor_warehouse_id` | Plain `smallint`; produced by the recommendation engine from Inventory data, validated again by Inventory when it receives `TransferRequested`. |
| `forecast.demand_forecast (warehouse_id, part_id)`, `forecast.recommendation (warehouse_id, part_id)` → `inventory.warehouse_part` | Plain columns. Series are generated from the Inventory series read through Contracts; a series that disappears later is harmless (historical forecast). |

### 2.3 Part references → `catalog.part` (4)

| FK | Replacement |
|---|---|
| `fleet.maintenance_plan_part.part_id`, `fleet.service_order_line.part_id` | Plain `bigint` + **read-only copy `fleet.part_snapshot`** (`part_id`, brand, OEM number, description, unit of measure, `is_active`), updated by `PartCatalogChanged` from Inventory — the deliberate duplication named in architecture section 4. Kit lines are validated against the snapshot. |
| `procurement.supplier_part.part_id` (after D2), `procurement.purchase_order_line.part_id` | Plain `bigint` + read-only copy `procurement.part_snapshot`, same event. A PO line still needs a `supplier_part` row (intra-module FK and trigger `trg_po_line_validate`), so an unknown part cannot be ordered. |

### 2.4 Supplier reference (1)

| FK | Replacement |
|---|---|
| `forecast.recommendation.supplier_id` → supplier (Procurement after D2) | Plain `integer`; the engine picks the preferred supplier through `Procurement.Contracts.ISupplierQueries`; Procurement validates it when it receives `PurchaseRequested`. |

### 2.5 Document lineage between modules (5)

| FK | Replacement |
|---|---|
| `inventory.stock_reservation.service_order_line_id` → `fleet.service_order_line` (`ON DELETE CASCADE`) | Plain `bigint`, set only by Inventory's handler of `ServiceOrderDrafted` (valid by construction). The cascade is replaced by an event: when Fleet removes a draft line or cancels the order it publishes `ServiceOrderLinesChanged` / `ServiceOrderCancelled`, and Inventory releases the reservation (the `trg_stock_reservation_sync` trigger then lowers `reserved_qty` as today). |
| `inventory.stock_movement.service_order_line_id` → `fleet.service_order_line` | Plain `bigint`, set by Inventory's handler of `ServiceOrderCompleted`. The lineage CHECK `ck_stock_movement_source_document` stays. |
| `inventory.stock_movement.purchase_order_line_id` → `procurement.purchase_order_line` | Plain `bigint`, set by Inventory's handler of `PurchaseOrderLineReceived`. |
| `forecast.recommendation.transfer_order_id` → `inventory.transfer_order` (`ON DELETE SET NULL`) | Plain `bigint`, filled by Forecasting on `TransferApproved`. A transfer cancelled later publishes `TransferCancelled`; Forecasting keeps the id (history) — the decision was made and is audited. |
| `forecast.recommendation.purchase_order_id` → `procurement.purchase_order` (`ON DELETE SET NULL`) | Plain `bigint`, filled on `PurchaseRequestAccepted`. |

FKs that look cross-schema but stay **inside** a module: `inventory.stock_movement.import_batch_id → raw.import_batch`, `inventory.warehouse_part / stock_movement / transfer_order_line → catalog.part`, `staging.* → raw.*` (all Inventory); `procurement.purchase_order.supplier_id → procurement.supplier` (after D2).

---

## 3. Cross-module SQL logic

### 3.1 Every object that reads or writes another module's schema

Verdicts: **SQL-local** = stays in SQL inside one module after the stated change; **C#** = moves to a C# handler or query; **Events** = replaced by an integration-event flow (Outbox/Inbox). Stage = when the target design is implemented; until then the object is kept as transitional (section 3.2).

General pattern for SQL functions that must publish an event: the C# command handler calls the module-local SQL function inside its transaction and writes the outbox message through EF in **the same transaction** (the outbox table is in the module's own schema). SQL never writes JSON to the outbox directly.

| # | Object (current) | Crosses into | Verdict | Target design | Stage |
|---|---|---|---|---|---|
| X1 | `util.require_role` → `iam.user_has_role` (used by every `SECURITY DEFINER` business function) | Platform → Identity | SQL-local (Platform) | Checks the transaction-local GUC `app.user_roles`, set by `SessionContextInterceptor` from the principal's role claims next to `app.user_id`. `iam.user_has_role` stays Identity-internal. Trust model in section 3.6. Test helper `pg_temp.act_as` sets the GUCs. **Done in PR 3c** (Platform migration `RoleChecksFromSessionContext`). | 3 |
| X2 | `inventory.dispatch_transfer`, `inventory.receive_transfer` read `iam.app_user.home_warehouse_id` (US11, SS302) | Inventory → Identity | SQL-local (Inventory) | Read the GUC `app.home_warehouse_id` (claim of the signed-in keeper) instead of `iam.app_user`. **Done in PR 3c** (Inventory migration `WarehouseCheckFromSessionContext`). | 3 |
| X3 | `audit.trg_row_audit` on 19 tables of 5 modules | modules → Platform | SQL-local (Platform) | Unchanged. The function is Platform; each module migration attaches `trg_audit` to its own tables with its own list of excluded PII columns. | 2 |
| X4 | `util.trg_assign_document_number` / `util.document_counter` (prefixes TR, SO, PO) | modules → Platform | SQL-local (Platform) | Unchanged; prefixes are disjoint per module, so after extraction each database keeps its own counter rows. | 2 |
| X5 | `inventory.expire_soft_reservations` updates `fleet.service_order` (back to draft) | Inventory → Fleet | Events | Inventory job expires soft holds (SQL, own schema) and publishes **`ServiceKitReservationExpired`** (serviceOrderId, lineIds). Fleet sets the order back to `draft` and clears its `qty_reserved` copy. **Done in PR 6g3**: module-local `inventory.expire_soft_reservations(p_now)` and the job `inventory.reservation-expiry` publish `ServiceKitReservationExpired` with line ids (the holds know lines, not orders). | 6 |
| X6 | `fleet.create_service_order_draft` reads `inventory.stock_balance`, inserts `inventory.stock_reservation`; called by `fleet.log_engine_hours` (UC02 steps 3–7) | Fleet → Inventory | Events | `fleet.log_engine_hours` stays SQL in Fleet (reading, odometer triggers, `fn_maintenance_due`, idempotent draft creation) and returns the drafted orders; the handler publishes **`ServiceOrderDrafted`** (order, warehouse, lines with part and quantity). Inventory reserves up to the available quantity with 7-day soft holds (new SQL function `inventory.reserve_service_kit`, same locking order as today) and publishes **`ServiceKitReserved`** (per-line reserved quantity, `fully_reserved`). Fleet sets `parts_reserved` and stores the per-line `qty_reserved` copy. **Done in PRs 6g1–6g2**: `inventory.reserve_service_kit`, `ServiceOrderDrafted` → `ServiceKitReserved`, `fleet.service_order_line.qty_reserved`. | 6 |
| X7 | `fleet.complete_service_order` consumes `inventory.stock_reservation`, inserts `ISSUE_SERVICE` into `inventory.stock_movement` | Fleet → Inventory | Events | Fleet closes the order and publishes **`ServiceOrderCompleted`** (lines with open quantity). Inventory consumes the reservations and posts `ISSUE_SERVICE` movements (new `inventory.issue_service_kit`), then publishes **`ServiceKitIssued`** (issued quantity per line); Fleet updates `qty_issued`. Reserved quantities can always be issued; an unreserved shortfall is issued up to the available stock and reported (open question Q2). **Done in PR 6h2**: `inventory.issue_service_kit` (reserved quantities, the rest up to the stock; Q2 decided as proposed), `ServiceOrderCompleted` → `ServiceKitIssued`. | 6 |
| X8 | `fleet.cancel_service_order` releases `inventory.stock_reservation` | Fleet → Inventory | Events | Fleet publishes **`ServiceOrderCancelled`**; Inventory releases the holds. Removing a draft line publishes **`ServiceOrderLinesChanged`** (replaces the FK cascade). **Done in PR 6h3**: `ServiceOrderCancelled` → `inventory.release_service_kit`; a reservation that reaches a closed order is released through `ServiceKitReleaseRequested`. Editing the kit of an open order (`ServiceOrderLinesChanged`: removed lines released, new and changed lines reserved) is **done in PR 6i** (#140). | 6 |
| X9 | `fleet.v_service_kit_shortage` reads `catalog.part`, `inventory.warehouse`, `inventory.stock_reservation` | Fleet → Inventory | SQL-local (Fleet) | Reads `fleet.part_snapshot` and the line's `qty_reserved` copy; returns `warehouse_id` (code resolved in C# from Fleet's warehouse copy, ADR 0029). **Done in PR 6g1**. | 6 |
| X10 | `fleet.v_machine_maintenance_status` reads `inventory.warehouse` | Fleet → Inventory | SQL-local (Fleet) | Returns `home_warehouse_id` instead of the code. **Done in PR 6e**. | 6 |
| X11 | `procurement.trg_po_line_validate`, `procurement.approve_purchase_order` read `catalog.supplier_part`, `catalog.supplier_price` | Procurement → Inventory | SQL-local (Procurement) | Becomes module-local by D2 (suppliers move into `procurement`). | 2 |
| X12 | `procurement.receive_purchase_order_line` inserts `RECEIPT_PO` into `inventory.stock_movement` | Procurement → Inventory | Events | Procurement validates the open quantity against its own lines, updates `received_qty` and status, and publishes **`PurchaseOrderLineReceived`** (line, warehouse, part, quantity, unit price, receiver). Inventory posts the `RECEIPT_PO` movement (a receipt cannot fail on stock) and lowers its expected-receipt copy. | 7 (done, PRs 7q1 and 7q2: the goods receipt is a Procurement document, `procurement.post_goods_receipt`; `GoodsReceiptPosted` makes Inventory post one `RECEIPT_PO` per receipt line through `inventory.post_goods_receipt`, keyed by `inventory.goods_receipt_posting`; no Procurement object writes another schema, ADR 0031) |
| X13 | `inventory.fn_in_transit_qty`, `inventory.v_in_transit`, `inventory.v_stock_overview` read `procurement.purchase_order(_line)` | Inventory → Procurement | Events + SQL-local | Inventory keeps a read-only copy **`inventory.expected_receipt`** (purchase order line, warehouse, part, open quantity, expected date), maintained from **`PurchaseOrderApproved`**, **`PurchaseOrderLineReceived`**, **`PurchaseOrderCancelled`**. The function and both views stay SQL in Inventory and read the copy. | 7 (done, PR 7p2: `inventory.expected_receipt` and `expected_receipt_order` fed by `PurchaseOrderReleased`, `PurchaseOrderReturnedToDraft` and `PurchaseOrderCancelled`, applied only for a newer order revision; receipts lower it in 7q) |
| X14 | `procurement.v_purchase_order_overview` reads `inventory.warehouse`, `iam.app_user` | Procurement → Inventory, Identity | SQL-local (Procurement) | Returns `warehouse_id`, `created_by`, `approved_by`; codes and user names resolved in C#. Supplier columns are local after D2. | 7 (done, PR 7o2: also returns the stored approval decision and the release instead of the EUR 5,000 constant) |
| X15 | `forecast.fn_stock_position` reads `inventory.stock_balance`, `inventory.warehouse_part`, `inventory.stock_reservation`, `fleet.service_order(_line)`, `catalog.supplier_part`, `inventory.fn_in_transit_qty` (UC01 step 5, NFR08) | Forecasting → Inventory, Fleet, Procurement | C# + events | *Planned in stage 2 as Contracts queries; changed by ADR 0034 (no synchronous reads, ADR 0029 amendment 2).* The recommendation engine in Forecasting computes the position in C# from a **planning snapshot** each run requests (`PlanningSnapshotRequested` → Inventory `StockPositionsCaptured`: available, safety stock, in transit incl. expected receipts; Fleet `MaintenanceDemandCaptured`: projected and unreserved kit demand) and the lead-time copies of ADR 0030. The NFR08 CHECK on `forecast.recommendation` stays the database guarantee that the explanation adds up. | 8 (done, PR 8h: the C# recommendation engine reads the run's plans and the planning snapshot; the function is dropped by `forecasting/0024`) |
| X16 | `forecast.decide_recommendation` inserts and approves `inventory.transfer_order`, or adds a line to a draft `procurement.purchase_order` (UC01 steps 10–11, US13, KPI-04) | Forecasting → Inventory, Procurement | Events | See flow in section 3.4. Events: **`TransferRequested`** → **`TransferApproved`** / **`TransferRejected`** (and **`TransferCancelled`**); **`PurchaseRequested`** → **`PurchaseRequestAnswered`** (one event instead of two, ADR 0034). | 8 (done, PR 8i: `forecast.record_recommendation_decision`, `TransferRequested` → `inventory.fulfil_transfer_request`, `PurchaseRequested` → `procurement.fulfil_purchase_request` → `PurchaseRequestAnswered`; the function is dropped by `forecasting/0026`) |
| X17 | `forecast.v_recommendation_explained` reads `catalog.part`, `ref.brand`, `inventory.warehouse`, supplier, `iam.app_user` | Forecasting → Inventory, Procurement, Identity | SQL-local (Forecasting) | Reads `forecast.part_snapshot` (from `PartCatalogChanged`, with the brand id) and `forecast.warehouse_copy`; returns supplier and user ids, resolved in C# (ADR 0034). | 8 (done, PR 8h: `forecasting/0025` creates the local view; supplier and user stay ids) |
| X18 | `iam.v_app_user_masked` reads `inventory.warehouse` | Identity → Inventory | SQL-local (Identity) | Returns `home_warehouse_id` instead of `home_warehouse_code`. **Done in PR 3c**: removed from the transitional Reporting script and created by the Identity migration `ModuleLocalMaskedUserView`. | 3 |
| X19 | `audit.v_audit_log_masked` reads `iam.app_user` | Platform → Identity | Reporting | Owned by Reporting (section 3.3); may read the masked identity data. Renamed to `mart.v_audit_log_masked` in stage 9. | 9 |
| X20 | `mart.*` read `inventory`, `catalog`, `ref`, `forecast`, `procurement`, `fleet`, `raw`, `staging`; `mart.mv_demand_profile` calls `forecast.fn_classify_demand` | Reporting → all | Reporting exception | Allowed (section 3.3). | — |
| X21 | Forecasting reads `mart.v_ml_training_set` (ML.NET training, US07) | Forecasting → Inventory | Copy | *Planned in stage 2 as `Reporting.Contracts.ITrainingDataQueries` with `DemandMartRefreshed`; changed by ADR 0034.* Forecasting trains on its own `forecast.demand_week_copy` (from Inventory's `DemandWeekChanged`, full state per hub and week) pooled through `forecast.demand_key_copy` (from `PartDemandKeysChanged`); it reads no mart. | 8 |
| X22 | `staging.*` import pipeline reads `ref`, `catalog`, `inventory.warehouse`; writes `catalog.part`, `inventory.stock_movement` | inside Inventory (+ Platform) | SQL-local (Inventory) | Unchanged. Catalogue changes publish `PartCatalogChanged` from the import handler. | 5 |

Objects without any cross-module dependency (ported unchanged): all state-machine and guard triggers, `inventory.approve_transfer`, `cancel_transfer`, `flag_exceptional_demand`, `find_exceptional_demand_candidates`, `fleet.fn_maintenance_due`, the engine-hour triggers, `procurement.submit/approve/export/cancel_purchase_order` (after D2), `forecast.promote_model`, `trg_model_status_guard`, `expire_open_recommendations`, `iam.anonymise_user`, all `util.*` helpers.

### 3.2 Transitional objects at the end of stage 2

To keep stage 2 a verifiable port (D5), these objects are ported with **unchanged bodies** and marked transitional in their SQL file header (`-- TRANSITIONAL: replaced by <flow> in stage N`):

| Object | Kind | Created by | Removed in |
|---|---|---|---|
| `fleet.create_service_order_draft`, `fleet.complete_service_order`, `fleet.cancel_service_order` | plpgsql (late-bound) | Fleet migration | Stage 6 — **done** (6g2, 6h2, 6h3) |
| `inventory.expire_soft_reservations` | plpgsql | Inventory migration | Stage 6 — **done** (6g3) |
| `procurement.receive_purchase_order_line` | plpgsql | Procurement migration | Stage 7 — **done** (7q1, 7q2) |
| `forecast.decide_recommendation` | plpgsql | Forecasting migration | Stage 8 — **done** (8i: dropped; decisions are events) |
| `inventory.fn_in_transit_qty` | SQL-language (early-bound) | last Reporting migration | Stage 7 — **done** (7p2) |
| `forecast.fn_stock_position` | SQL-language (early-bound) | last Reporting migration | Stage 8 — **done** (8h: dropped) |
| `inventory.v_in_transit`, `inventory.v_stock_overview`, `fleet.v_machine_maintenance_status`, `fleet.v_service_kit_shortage`, `procurement.v_purchase_order_overview` | views (early-bound) | last Reporting migration | Stages 6–7 — **done** (6e, 6g1, 7p2, 7o2; `iam.v_app_user_masked` became module-local in stage 3, X18) |
| `forecast.v_recommendation_explained` | view (early-bound) | last Reporting migration | Stage 8 — **done** (8h: replaced by a local view, `forecasting/0025`) |

From stage 6 on, a replaced object is redefined by a new script of its owning module (for example `inventory/0035`, `procurement/0017`, `procurement/0020`), because applied migrations are never edited (`db/sql/applied.sha256`). The `TRANSITIONAL` header comments in the applied scripts therefore stay as history; this table and the catalogue (`pg_depend`) are the current state. At the end of stage 7 the only view that still reads another module's schema outside Reporting is `forecast.v_recommendation_explained` (stage 8).

Why the split: PL/pgSQL bodies are resolved at call time, so they can live in the migration of the module that will own the replacement. Views and `LANGUAGE sql` functions are resolved at creation time, and the cross-module ones form cycles (Inventory in-transit needs Procurement, the Procurement overview needs Inventory and Identity), so they are created by the Reporting context, which runs last and is the only context allowed to read every schema. The schema-qualified names do not change, so callers, grants and tests are unaffected.

Until the first production deployment (stage 10) no database must be upgraded in place. The stage 4 development environment on Azure doesn't break this rule: its database is dropped and rebuilt from the migrations on every deployment. So a module stage replaces a transitional object by editing its module's initial migration and deleting the object from the Reporting transitional script (local databases are recreated). From stage 10 on, migrations are forward-only.

### 3.3 Reporting reads all schemas — what the exception covers

The Reporting exception (ADR 0002) covers exactly the objects owned by Reporting:

- materialized views `mart.mv_weekly_demand` (reads `inventory.stock_movement`, `inventory.demand_exception`, `ref.movement_type`) and `mart.mv_demand_profile` (reads `mart.mv_weekly_demand`, calls `forecast.fn_classify_demand`);
- views `mart.v_ml_training_set` (`catalog.part`, `ref.agro_calendar_week`), `mart.v_kpi_recommendation_acceptance` (`forecast.recommendation`), `mart.v_kpi_dead_stock` (`inventory.stock_balance`, `inventory.stock_movement`, `catalog.part`, `inventory.warehouse`), `mart.v_forecast_accuracy` (`forecast.demand_forecast`, marts), `mart.v_import_monitor` (`raw.import_batch`), `mart.v_data_quality` (`inventory`, `procurement`, `fleet`, `catalog`, `staging`);
- `mart.refresh_all` and `mart.refresh_log`;
- `audit.v_audit_log_masked` (Platform audit + Identity users, masked);
- during stages 2–8 only: the transitional early-bound objects of section 3.2.

Reporting never writes another schema. With microservices, the marts are fed from events (architecture section 2); `mart.v_data_quality` checks that span modules then become per-module checks plus eventual-consistency lag checks.

### 3.4 UC01 as an event flow (replaces `forecast.decide_recommendation`)

1. The planner accepts or overrides a recommendation (`DecideRecommendation` in Forecasting). Forecasting records the decision in its own transaction (status `accepted` / `overridden`, `final_qty`, `decided_by`, reason) and writes **`TransferRequested`** (recommendationId, donor, recipient, part, quantity, proposed quantity, override reason, requestedBy) to its outbox. A reject stays module-local, as today.
2. Inventory's handler (Inbox for idempotency) creates the transfer order and approves it on behalf of `requestedBy` in one Inventory transaction — `inventory.approve_transfer` keeps the firm reservations, donor safety stock (US10, SS201) and lock ordering. The planner's accept *is* the approval (UC01 step 10–11), exactly as the current function does.
3. Success → **`TransferApproved`** (recommendationId, transferOrderId, number); Forecasting stores `transfer_order_id`. A recommendation that is accepted but has no document id yet is "awaiting fulfilment".
4. SS200/SS201 → **`TransferRejected`** (recommendationId, error code, message); Forecasting compensates: back to `open` with `decided_*` cleared (allowed by `ck_recommendation_decided`); the audit trail keeps the attempt.
5. Purchase recommendations follow the same shape: **`PurchaseRequested`** → Procurement consolidates into an open draft PO of the same supplier and hub (logic of today's `ELSE` branch, moved into Procurement) → **`PurchaseRequestAnswered`**: accepted (purchaseOrderId, number) or rejected (SS400/SS401/SS402); one event instead of the two first planned, to stay within the broker budget (ADR 0034).

### 3.5 Integration events and Contracts queries (catalogue)

**As built at the end of stage 7** (taken from the `*.Contracts` projects and the `IIntegrationEventConsumer<T>` implementations; the flows are drawn in [MODULE_INTEGRATION.md](../architecture/MODULE_INTEGRATION.md)):

| Publisher | Event | Consumers | What the consumer keeps |
|---|---|---|---|
| Identity | `EmployeeDirectoryChanged` | Inventory, Fleet, Procurement | `employee_snapshot` (colleague names for record history, masked per 14.7) |
| Identity | `DiagnosticsProbeSent` | Inventory | nothing (round-trip probe of the transport) |
| Inventory | `PartCatalogChanged` | Fleet, Procurement, Forecasting | `part_snapshot` (Forecasting's with the brand id, PR 8c2a, and the category, PR 8f2a) |
| Inventory | `PartDemandKeysChanged` | Forecasting | `forecast.demand_key_copy`: the non-trivial demand keys of the catalogue (ADR 0027 decision 5), whole set, newer revision wins (PR 8c2a, ADR 0034, X21) |
| Inventory | `BrandCatalogChanged` | Identity, Fleet, Procurement | `brand_snapshot` |
| Inventory | `WarehouseCatalogChanged` | Identity, Fleet, Procurement | `warehouse_snapshot` (ADR 0029) |
| Inventory | `ResponsibilitiesChanged` | Identity | `iam.employee_responsibility`: brand scope and hub access (ADR 0026) |
| Inventory | `ServiceKitReserved`, `ServiceKitIssued`, `ServiceKitReservationExpired` | Fleet | `service_order_line.qty_reserved`, `qty_issued`, order status |
| Inventory | `TransferApproved`, `TransferRejected`, `TransferCancelled` | — (Forecasting in stage 8, UC01) | — |
| Inventory | `DemandWeekChanged` | Forecasting | `forecast.demand_week_copy`: the full demand of a hub x week (sale, repair, planned kit), newer revision wins (PR 8c1, ADR 0034) |
| Fleet | `PlannedKitSharesStated` | Inventory | `inventory.service_line_plan`: the planned-kit share of completed service order lines (`fleet.service_order_line.qty_planned`), the backfill of orders completed before PR 8c1; the weeks of those issues are republished (PR 8c1b, ADR 0034 amendment 2) |
| Fleet | `ServiceOrderDrafted`, `ServiceOrderLinesChanged`, `ServiceOrderCompleted`, `ServiceOrderCancelled`, `ServiceKitReleaseRequested` | Inventory | kit holds and issues (`stock_reservation`, `ISSUE_SERVICE`); from PR 8c1 the planned-kit share of completed lines (`inventory.service_line_plan`, ADR 0034 amendment) |
| Fleet | `HubReferencesChanged` | Inventory | `inventory.fleet_hub_reference` (warehouse archive guard, ADR 0029) |
| Procurement | `PurchaseOrderReleased`, `PurchaseOrderReturnedToDraft`, `PurchaseOrderCancelled` | Inventory | `inventory.expected_receipt(_order)`: full open state, newest revision wins (ADR 0031) |
| Procurement | `GoodsReceiptPosted` | Inventory | one `RECEIPT_PO` per line, keyed by `inventory.goods_receipt_posting` |
| Procurement | `PrimarySupplierChanged`, `LeadTimeDefaultChanged` | Forecasting | `forecast.primary_supplier_copy`, `forecast.lead_time_default_copy` (ADR 0030) |

Every copy is written only by a `SECURITY DEFINER` apply function of the consumer (`<schema>.apply_*`) and keeps the newest event per record. The directory and catalogue copies are filled first, and repaired, by manual publish jobs (`identity.employee-publish`, `inventory.part-catalog-publish`, `inventory.brand-catalog-publish`, `inventory.warehouse-catalog-publish`, `inventory.responsibility-publish`, `fleet.hub-reference-publish`, `fleet.planned-kit-publish`, `procurement.lead-time-publish`). The demand copy is published by the scheduled `inventory.demand-publish` from the weeks its triggers mark; the migration marks every week that already has demand, so the first run fills the copy. The same job publishes the demand keys when an analogue write has marked them (PR 8c2a), and every warehouse whose routes a route write has marked, with its routes (PR 8c2b). `procurement.lead-time-publish` runs daily from PR 8c2b, so a future price reaches Forecasting when it takes effect.

**Contracts query interfaces.** Cross-module reads use the event-fed copies above (ADR 0029 amendment 2), so the stage 2 plans for `IStockQueries`, `IPartQueries`, `IFleetQueries`, `ISupplierQueries` and `IUserDirectory` were not built. The only synchronous Contracts calls are Identity's `ICredentialVerifier` (sign-in and the session check of the BFF) and `IRolePermissions` (the permissions of every role, which the BFF adds to a request from the session's role codes, ADR 0028).

**Planned (stage 8, ADR 0034):** `TransferRequested`, `PurchaseRequested`, `PurchaseRequestAnswered` (section 3.4); X21 is built (`DemandWeekChanged`, PR 8c1; `PartDemandKeysChanged`, PR 8c2a); `PlanningSnapshotRequested`, `StockPositionsCaptured` and `MaintenanceDemandCaptured` (X15); additive fields on `WarehouseCatalogChanged` (routes) and `PrimarySupplierChanged` (MOQ, pack size, price, currency), built in PR 8c2b; `forecast.part_snapshot` (built, PR 8c2a, with the brand id on `PartCatalogChanged`) and `forecast.warehouse_copy` (built, PR 8c2b) replace the reads of `forecast.v_recommendation_explained` (X17). `DemandMartRefreshed` and `ITrainingDataQueries` are not introduced.

### 3.6 Trust model of the session context (`app.user_id`, `app.user_roles`, `app.home_warehouse_id`)

> **Amended by [ADR 0026](../adr/0026-employee-derived-authorization.md):** from PR 7d, `app.warehouse_ids` (a list, from warehouse assignments) replaces `app.home_warehouse_id`; the trust model below is unchanged.

Implemented in PR 3c (#11): `ClaimsCurrentUser` reads the claims of the request (cookie or internal token, ADR 0016), and `SessionContextInterceptor` writes the three values next to `app.reason`.

After X1 and X2, the database-side role and warehouse checks (`util.require_role`, SS301; `dispatch/receive_transfer`, SS302) trust session GUCs instead of reading `iam`. This is the same trust model the audit trail already relies on for `app.user_id`:

- **Set only by the interceptor.** `SessionContextInterceptor` sets all three values at the start of every transaction from the authenticated principal (cookie claims issued by Identity). No code path builds them from request input, and no business function accepts a user, role or warehouse as a parameter.
- **Transaction-local.** The values are written with `set_config(name, value, true)`, so they disappear at commit or rollback and can never leak to the next user of a pooled connection. A transaction without them has no user: `util.require_app_user` raises SS301.
- **Only application logins can connect.** The bootstrap revokes `CONNECT` from `PUBLIC` and grants it only to `smartspare_api`, `smartspare_jobs`, `smartspare_reporting` and `smartspare_migrator`, and from stage 4 to the per-service logins of ADR 0015; none is superuser, and their credentials live in user-secrets / Key Vault. People and tools never connect with these logins.
- **The checks are defence in depth.** Authorisation is enforced first by the ASP.NET Core policies on every endpoint; the database checks catch bugs in the application, not a hostile client.

**Residual risk.** PostgreSQL lets any session set its own custom GUCs. Code that can run arbitrary SQL under an application login (for example after an SQL-injection bug or a stolen connection string) can claim any user or role and pass `util.require_role`. Until stage 10 the blast radius is the whole of `app_write`. **Stage 10 closes this with per-module roles (section 4.2):** a module role has no privilege outside its own schema whatever its GUCs say, the `SECURITY DEFINER` functions run under per-module owners, and the login is a Managed Identity without a password that could be stolen. The forged-GUC case is then limited to the operations one module's role may perform anyway, which is the boundary the API itself already has.

---

## 4. Database roles

### 4.1 Current roles (bootstrap + V015)

`app_read`, `app_write` (⊃ read), `app_ml` (⊃ read), `app_audit`, `app_admin` (⊃ write) are **capability** roles that span all schemas; logins `smartspare_api` (app_write), `smartspare_jobs` (app_write + app_ml), `smartspare_reporting` (app_read), `smartspare_migrator` (member of `smartspare_owner`). All objects are owned by `smartspare_owner`.

### 4.2 Target: one role per module, used with `SET ROLE` (ADR 0009)

| Target role (NOLOGIN) | Privileges | Replaces |
|---|---|---|
| `ss_identity` | `iam` read/write incl. personal-data columns; `iam.anonymise_user`; Platform helpers | `app_write` / `app_admin` on `iam` |
| `ss_inventory` | `catalog`, `inventory`, `raw`, `staging` exactly as `app_write` today (no direct writes to `stock_balance`, `stock_reservation`, ledger history); warehouses/routes as `app_admin` today; own outbox/inbox | `app_write`, `app_admin` (warehouses), `app_ml` (`expire_soft_reservations`) |
| `ss_fleet` | `fleet` as `app_write` today; own outbox/inbox | `app_write` on `fleet` |
| `ss_procurement` | `procurement` (incl. suppliers after D2) as `app_write` today; own outbox/inbox | `app_write` on `catalog.supplier*`, `procurement` |
| `ss_forecasting` | `forecast` as `app_ml` today (model activation only via `promote_model`), decisions as `app_write` today; own outbox/inbox | `app_ml`, `app_write` on `forecast` |
| `ss_reporting` | `SELECT` on all business schemas with personal data **only masked** (as `app_read` today), `mart.refresh_all`, masked audit view | `app_read`, `app_audit`, `app_ml` (mart refresh) |
| `ss_platform_admin` | `ref.*` writes, `audit.purge_expired` | `app_admin` on `ref`, `audit` |

The objects added in stages 3–7 (section 1.7a) are granted in their module's grants script, so they move with the module. Copies are written only through their `SECURITY DEFINER` apply functions, so a module role needs `EXECUTE` on those and no write privilege on a copy table.

Every module role gets `USAGE` on `util`/`ref`, `SELECT` on `ref.*` and `EXECUTE` on the Platform helpers. A module role has **no** privilege on another module's schema, so module boundaries are enforced by PostgreSQL itself (architecture section 7). Application roles of users (BRAND_MANAGER, …) stay application roles checked by ASP.NET policies and `util.require_role`; they are not database roles.

Schema ownership: per-module owner roles (`ss_inventory_owner`, …) would make `SECURITY DEFINER` functions run with module-only rights. They are introduced together with the module roles; until then `smartspare_owner` owns everything.

How `SET ROLE` is applied: each module's DbContext registers a `DbConnectionInterceptor` that runs `SET ROLE ss_<module>` when a connection is opened. Npgsql resets the session (`DISCARD ALL`) when a connection returns to the pool, so a pooled connection never leaks a module role. How logins map to roles depends on the topology ([ADR 0015](../adr/0015-deployment-topology-microservices-behind-yarp-gateway.md) §5):
- **Single host:** one application login (`smartspare_api`) is a member of all module roles and switches with `SET ROLE` per DbContext.
- **Services:** each service has its own login (`smartspare_identity` … `smartspare_reporting`; a Managed Identity via Entra in Azure), which is a member of exactly its module role.

### 4.3 Stage 2 or stage 10?

**Stage 10.** Reasons:

1. The transitional functions of section 3.2 deliberately write across schemas; per-module roles (and per-module owners) would break them. Roles can only be enforced once stages 6–8 have replaced them.
2. The login side (Managed Identity, Microsoft Entra authentication to PostgreSQL, `SET ROLE` membership) is Azure work that belongs with Bicep and the production environment (stage 10). Stage 4 adds the per-service logins to the cluster bootstrap as members of the current capability roles (ADR 0015 §5); the first Azure deployment, in stage 10 (#85), creates them there.
3. Tests T03 assert the current role model (22 assertions); changing it together with the structural port would mix two verifications.

Stage 2 therefore ports the current roles and grants 1:1 (split by object owner) and grants the new outbox/inbox tables to `app_write`/`app_ml`. Stages 5–9 keep a per-module grants file current, so stage 10 only has to create the module roles, move the grants and update `util.v_privilege_findings` and T03.

---

## 5. Migration design

### 5.1 Contexts and history tables

| Context | Project | Default schema | Other schemas | History table |
|---|---|---|---|---|
| `PlatformDbContext` | `SmartSpare.Infrastructure` | `util` | `ref`, `audit` | `util.__ef_migrations_history` |
| `IdentityDbContext` | `SmartSpare.Modules.Identity` | `iam` | — | `iam.__ef_migrations_history` |
| `InventoryDbContext` | `SmartSpare.Modules.Inventory` | `inventory` | `catalog`, `raw`, `staging` | `inventory.__ef_migrations_history` |
| `FleetDbContext` | `SmartSpare.Modules.Fleet` | `fleet` | — | `fleet.__ef_migrations_history` |
| `ProcurementDbContext` | `SmartSpare.Modules.Procurement` | `procurement` | — | `procurement.__ef_migrations_history` |
| `ForecastingDbContext` | `SmartSpare.Modules.Forecasting` | `forecast` | — | `forecast.__ef_migrations_history` |
| `ReportingDbContext` | `SmartSpare.Modules.Reporting` | `mart` | — | `mart.__ef_migrations_history` |

All contexts are `internal` to their module (only the `ModuleInstaller` is public), use `UseSnakeCaseNamingConvention()`, `xmin` as the concurrency token where needed, and register their own enums (`HasPostgresEnum` in the model, `MapEnum` on the data source) — the global enum list in `PersistenceRegistration` moves into the modules. A module maps the `ref` entities it references read-only with `ExcludeFromMigrations()`.

Each module also gets `outbox_message` and `inbox_message` tables in its default schema (Platform and Reporting get them only when they first publish or consume).

### 5.2 Order

`Platform → Identity → Inventory → Fleet → Procurement → Forecasting → Reporting`.

Required: **Platform first** (extensions, `util` helpers, `ref` tables, `audit.trg_row_audit` used by all module triggers) and **Reporting last** (marts and transitional views read every schema). Without cross-module FKs, the five business modules have no creation-time dependency on each other; their order is fixed only for determinism. A single list in the host (`ModuleCatalog`) defines the order for local runs, CI and the pipeline.

### 5.3 Where the SQL parts live and how they are embedded

```
db/
├─ bootstrap/000_bootstrap_cluster.sql   # cluster roles + database; run once per server (unchanged)
├─ sql/                                   # SQL parts of EF migrations, one folder per context
│  ├─ platform/      0001_util_helpers.sql, 0002_audit_log.sql, 0003_grants.sql, seed_ref.sql          (2b)
│  ├─ identity/      0001_identity.sql, 0002_grants.sql, seed_roles.sql                                 (2c)
│  ├─ inventory/     0001_stock_movement.sql, 0002_inventory_logic.sql, 0003_stock_movement_fks.sql,
│  │                 0004_grants.sql, seed_warehouses.sql                                               (2c)
│  ├─ fleet/         0001_fleet_logic.sql, 0002_grants.sql                                              (2c)
│  ├─ procurement/   0001_purchase_orders.sql, 0002_grants.sql, transitional_receipt.sql
│  ├─ forecasting/   0001_model_registry.sql, 0002_grants.sql, transitional_decide.sql
│  └─ reporting/     0001_marts.sql, 0002_audit_masked.sql, 0003_grants.sql, 9000_transitional_cross_module.sql
├─ testdata/T001__demo_dataset.sql        # local/CI only, never applied in Azure
├─ tests/                                 # SQL test suite (unchanged runner)
├─ ddl/smartspare_schema.sql              # baseline for the diff; regenerated at the end of stage 2
└─ migrations/, seed/, scripts/migrate.sh # baseline until PR 2e, then removed
```

- Each module `.csproj` sets `<SmartSpareSqlFolder>inventory</SmartSpareSqlFolder>`; `Directory.Build.targets` embeds `db/sql/inventory/*.sql` with the logical name `sql/inventory/<file>.sql`. When a module is extracted, its folder moves with it.
- A helper in `SmartSpare.Infrastructure` (`migrationBuilder.SqlResource(assembly, "inventory/0002_inventory_logic.sql")`) reads the resource and calls `migrationBuilder.Sql`. Scripts are idempotent where cheap (`CREATE OR REPLACE`, `ON CONFLICT`), but are never edited once a migration that uses them has been deployed — a change is a new file and a new migration (same rule as the V-scripts today).
- The SQL is a **split** of V001–V016, not a rewrite (ADR 0004): bodies are copied verbatim; only schema names change for the moved supplier tables and FK clauses disappear. Comments of V016 go with their tables (EF `HasComment` for tables and columns created by EF, SQL for the rest).
- Seed data (R001) becomes versioned seed migrations per owner. Repeatable R-scripts have no EF equivalent: a reference data change is a new migration.

### 5.4 Partitioned tables

`inventory.stock_movement` (60 months from 2024-01 + default) and `audit.audit_log` (48 months from 2025-01 + default):

- The parent table, its partitions, indexes, FKs (intra-module and to `ref`) and triggers are created in SQL at the **top** of the owning initial migration, by the same statements as today (`util.ensure_monthly_partitions`). Index names created on partitions are kept identical, because T04 asserts them (`part_id_warehouse_id_occurred_at_idx`, `table_name_record_id_occurred_at_idx`).
- EF maps the entity to the parent with `ToTable(..., t => t.ExcludeFromMigrations())`, composite key `(id, occurred_at)`; inserts and reads go through the parent.
- `inventory.demand_exception` is created by EF after that SQL; its composite FK to the ledger is created by EF (the referenced table exists by then).
- Future partitions: a Quartz job calls `util.ensure_monthly_partitions` monthly (12 months ahead); `audit.purge_expired` drops expired audit partitions. Partitions are never part of the EF model.

### 5.5 Who runs the migrations, and as whom

- **Owner.** Migrations must create objects owned by `smartspare_owner`, as today. The migration connection string sets the session role at start-up (`Options=-c role=smartspare_owner`); the login `smartspare_migrator` is a member of the owner role and is not a superuser. **Verified in PR 2b** on PostgreSQL 17: with this option `current_user` is `smartspare_owner` and every Platform object and the history table are owned by it (integration test `PlatformObjects_AreOwnedByTheOwnerRole_NotByTheMigratorLogin`). Fallback if a platform rejects the start-up option: set `Migrations:OwnerRole` to empty and add a `DbConnectionInterceptor` to the runner's contexts that runs `SET ROLE smartspare_owner` in `ConnectionOpened`; Npgsql resets the session (`DISCARD ALL`) when the connection returns to the pool, so the role never leaks.
- **Concurrency.** EF Core takes a migration lock per context; the order list (5.2) runs contexts sequentially. The provider's lock leaves no table behind (the schema diff of PR 2b shows only the history table); parallel runners are not exercised, because the runner is single-instance by design (one CI job, one AppHost resource, one pipeline step).
- **Local (Aspire AppHost).** The `SmartSpare.MigrationRunner` console project (`src/Bootstrapper/`; in Azure it runs as a Container Apps job, ADR 0020) runs the cluster bootstrap when the migrator login or the database is missing, then applies all contexts in the order of `SmartSpare.ModuleCatalog` (shared with the host). The AppHost starts it after PostgreSQL is up and starts the host only after it has finished (`WaitForCompletion`). Aspire does not create the database: the bootstrap does, owned by `smartspare_owner`. The runner interprets the psql bootstrap script itself (`\set`, `:'var'`, `\gexec`), so the same file also runs on Azure, in the job's first execution with the server admin connection; the login passwords are Aspire parameters generated once and persisted in the AppHost user secrets, and the host connects as `smartspare_api`. The host itself never migrates (ADR 0004). Demo data (T001) is loaded on demand by a separate AppHost command / script, not on every start.
- **CI.** The integration-test job starts PostgreSQL 17 (Testcontainers), runs bootstrap, applies all contexts in order through the same runner, loads T001 and runs the SQL suite and the .NET integration tests. The build job runs `SmartSpare.MigrationRunner check-model`, which calls `Database.HasPendingModelChanges()` (the API behind `dotnet ef migrations has-pending-model-changes`) for every context of the catalogue, so a model change without a migration fails the build and new contexts are covered without editing the workflow.
- **Azure (from the first deployment, [ADR 0020](../adr/0020-database-migrations-through-the-migration-runner-job.md)).** CI publishes one container image of the MigrationRunner per release. A manual Container Apps job runs it inside the environment, **before** the new revision is deployed: the first execution with the server admin connection runs the bootstrap and every context in the order of 5.2; afterwards each service's pipeline runs `migrate --module <name>` as `smartspare_migrator` (connection string from Key Vault, later Entra token), which applies pending Platform migrations and then that module's, and fails if an earlier module in the catalogue has pending migrations. A failure stops the deployment; each migration is transactional, so the database stays at the previous version. EF migration bundles were the earlier plan and were compared in [STAGE_4_PLAN.md](../stage-4/STAGE_4_PLAN.md) §8.4.

### 5.6 Unit of work and the transaction decorator

Implemented in PR 2d (`SmartSpare.Infrastructure.Persistence.UnitOfWork`, `Messaging.Decorators.TransactionDecorator`, `Messaging.Outbox`):

- **Per-module unit of work.** Each module registers `EfUnitOfWork<TContext>` over its own DbContext (scoped) through `<Module>Database.AddTo`; handlers inject `IUnitOfWork<XDbContext>`, so the context type, which is `internal` to the module, also selects the module.
- **Module resolved by assembly.** At start-up every `ModuleInstaller` registers its assembly together with its unit of work. The transaction decorator looks up the module of the command by `typeof(TCommand).Assembly`, opens that context's transaction (inside the execution strategy, because `EnableRetryOnFailure` forbids user-initiated transactions outside it), runs the handler, commits on success and rolls back on a failed `Result` or an exception. A command whose assembly has no registered module fails at start-up, not at run time.
- **Outbox in the same `SaveChanges`.** Handlers do not publish directly; they add integration events to the unit of work. `EfUnitOfWork.SaveChangesAsync` turns them into `outbox_message` rows of the module's schema just before it calls `SaveChanges`, so the data change and its outbox rows are written by the same `SaveChanges` and committed by the same transaction. SQL functions called by the handler (section 3.1) run on the same connection and transaction, so they are covered too.
- **Session context.** The decorator's transaction is the one `SessionContextInterceptor` hooks into, so `app.user_id`, `app.user_roles` and `app.home_warehouse_id` are set for every command (section 3.6).
- **Proof.** An integration test (Testcontainers) runs a test command that changes data and raises an integration event, then fails: afterwards neither the data row nor an `outbox_message` row exists. A second test runs the successful variant and finds both, committed together.

---

## 6. Verification plan

Stage 2 is done when the EF-built database is equivalent to the V016 database except for a **documented allow-list of intended differences**.

1. **Schema diff.** Build database A with the old runner (`reset_local.sh`, V001–V016) and database B with the EF migrations (since PR 2e, A is the frozen dump `db/baseline/v016_schema.sql`, because the V-scripts are removed); dump both with `pg_dump --schema-only` and diff after normalising ordering (a script `tools/schema_diff.sh`). Allowed differences, and nothing else:
   - the 33 cross-module FK constraints are absent (and their per-partition clones);
   - FK `audit.audit_log.user_id` absent;
   - `catalog.supplier`, `catalog.supplier_part`, `catalog.supplier_price` appear as `procurement.*` (with their indexes, triggers, grants);
   - `meta.schema_migration` absent; seven `__ef_migrations_history` tables present;
   - new `outbox_message` / `inbox_message` tables;
   - function bodies that mention the moved supplier tables.
   The script also compares counts: tables, CHECK constraints (146), EXCLUDE (1), ENUM types (13), functions and procedures (60), triggers (47), views (15), materialized views (2).
2. **SQL test suite.** `db/tests/run_tests.sh` on database B with T001 loaded: all **97 assertions** pass. The only edits allowed in the test files are the schema name of the moved supplier tables (T01 line 81, T02 line 110); the number and meaning of assertions do not change.
3. **Concurrency test.** `db/tests/concurrency_test.sh` passes on database B (lock wait, SS200, no negative stock).
4. **Demo data.** `T001__demo_dataset.sql` (default 2,000 SKUs) loads without errors on database B, with only the supplier schema rename; afterwards `mart.v_data_quality` returns all zeros and `util.v_privilege_findings` returns no rows.
5. **Testcontainers in CI.** A new integration-test project (`Category=Integration`) starts `postgres:17`, runs bootstrap + all contexts, and asserts: every context reports no pending migrations; the history tables exist in their schemas; a smoke query per context succeeds under `smartspare_api`. The SQL suite (steps 2–4) runs in the same job as a shell step against that container. The CI workflow gets a second job with Docker; the existing job keeps `Category!=Integration`.
6. **Stages 3–8.** When a transitional object is replaced, the SQL assertions that exercised it move to C# integration tests of the event flow (e.g. T02 "UC02 steps 4–7 … fully reserved kit", "Expiry job: service order back to draft"), and T001 replaces the transitional calls by the module-local functions plus the C# flow (or by a test-data-only SQL helper). The total of 97 assertions is tracked across both suites in DATABASE_DESIGN §10.

---

## 7. Remaining stage 2 work (pull requests 2b–2e)

This document and ADR 0011 are PR **2a**.

| PR | Scope | Done when |
|---|---|---|
| **2b — Platform context and migration plumbing** | `PlatformDbContext` (`ref`, `util.document_counter`, extensions); SQL folder layout and the `SqlResource` helper; split of V001, V002, V009, util parts of V010/V011, V015 Platform grants, `ref` seed; partitioned `audit.audit_log`; migration runner with the context order list; owner-role start-up option; design-time factories; move enum mapping out of `PersistenceRegistration`; Testcontainers integration-test project with the first test; CI job with Docker. | Platform migration builds `ref`, `util`, `audit` identical to V016 (partial diff); integration job green. |
| **2c — Identity, Inventory, Fleet contexts** | Fluent configurations, enums, CHECKs, partial/unique/GIN indexes; SQL parts of V004, V005 (partitioned ledger), V006, V010–V013 for these modules; triggers and audit triggers; grants; seed of roles and warehouses; FKs crossing modules dropped; transitional Fleet/Inventory functions marked. | The three contexts migrate after Platform; partial schema diff clean for `iam`, `catalog` (without suppliers), `inventory`, `raw`, `staging`, `fleet`. |
| **2d — Procurement, Forecasting, Reporting contexts + Outbox/Inbox** | Supplier tables moved into `procurement` (D2); V007, V008, V012, V014, V015 parts; marts and `refresh_all`; transitional cross-module views/functions in the last Reporting migration; `outbox_message` / `inbox_message` per module and the dispatcher skeleton (`FOR UPDATE SKIP LOCKED`, in-process transport) in BuildingBlocks with unit tests; the per-module unit of work and the real transaction decorator (section 5.6): module resolved by the command's assembly, that context's transaction opened, integration events written to `outbox_message` in the same `SaveChanges` as the data. | Full EF-built database; full schema diff matches the allow-list; integration test proves a rolled-back command leaves neither data nor an outbox row, and a committed one leaves both. |
| **2e — Verification and switch-over** (done, section 7.2) | `tools/schema_diff.sh` for all schemas (first versions in 2b/2c); SQL suite, concurrency test and T001 in CI against the EF-built database; T01/T02/T001 supplier rename; regenerate `db/ddl/smartspare_schema.sql` and `DATA_DICTIONARY.md`; remove `db/migrations`, `db/seed`, `db/scripts/migrate.sh`, `tools/scaffold-efcore.ps1`; update DATABASE_DESIGN §2, §6.1, §9 (EF history instead of `meta.schema_migration`) and the schema list of architecture section 2, which completes the implementation of ADR 0011. | 97 assertions + concurrency test green in CI on the EF-built database; stage 2 complete. |

### 7.1 Changes made while implementing 2b, 2c and 2d

The scope of 2b, 2c and 2d is as planned. Implementation details that differ from sections 1–5, and why:

- **No FK indexes by convention (2c).** Module contexts remove EF's `ForeignKeyIndexConvention` and declare every index with its V016 name. Otherwise EF would add indexes that V016 does not have.
- **`uq_customer_erp_ref_hash` in SQL (2c).** It is a UNIQUE constraint on a nullable column. EF can model it only as a unique *index* (a different object) or as an alternate key (which makes the column required), so `db/sql/fleet/0001_fleet_logic.sql` adds the constraint.
- **Two CHECKs use their V005/V010 source text (2c).** PostgreSQL's catalogue form of `col IN (...)` on a varchar column does not normalise to itself, so `ck_demand_exception_method` and `ck_import_error_code` keep the original expression.
- **The ledger's intra-module FKs are added after the EF tables (2c).** `inventory.stock_movement` is created before the EF tables (`demand_exception` references it); its FKs to `warehouse`, `part`, `transfer_order_line` and `import_batch` follow in `0003_stock_movement_fks.sql`. The dump is identical.
- **History tables are readable by `app_read` in catalog/inventory/fleet (2c).** V015's `GRANT SELECT ON ALL TABLES IN SCHEMA …` also covers them. This keeps `util.v_privilege_findings` empty; documented in `tools/schema_diff.allow`.
- **Migrations are `internal` and treated as generated code (2c).** A module may expose only its installer (architecture test), and analyzers skip the scaffolded `Migrations/` folders (`.editorconfig`).
- **Model check in CI (2b)** uses `MigrationRunner check-model` (`HasPendingModelChanges()` for every catalogue context) instead of calling `dotnet ef` per context.
- **Schema diff result after 2c:** 2,724 statements identical across `ref`, `util`, `audit`, `iam`, `catalog`, `inventory`, `raw`, `staging`, `fleet`. The differences, all documented:
  - 20 removed cross-module FKs;
  - 53 statements of the supplier tables (2d);
  - 25 statements of the transitional views and functions (2d);
  - 5 statements of `audit.v_audit_log_masked` (2d);
  - 14 statements of the EF history tables.
- **The supplier move is checked by renaming, not allow-listing (2d).** `tools/schema_diff.renames` rewrites `catalog.supplier` to `procurement.supplier` in the baseline before the comparison. The 64 statements of the moved tables are therefore compared one by one; the comparison would show a missing index, which is how a collision between two `HasIndex` calls on `part_id` was found and fixed with named indexes.
- **Two more CHECKs use their source text (2d):** `ck_forecast_run_trigger` (V008) and `ck_refresh_log_status` (V014), for the same reason as in 2c. `uq_ml_model_version_one_active` is an expression index and stays in SQL.
- **Outbox rows are written by the unit of work, not by a `SaveChanges` interceptor (2d).** Same SaveChanges, same transaction, but explicit and testable without EF internals (section 5.6).
- **Inbox key is `(message_id, consumer)` (2d).** Several modules may consume one event; each consumer needs its own idempotence record. The consumer interface is `IIntegrationEventConsumer<T>` (code analysis forbids the `…EventHandler` suffix).
- **Identity, Inventory and Fleet get a second migration `AddOutboxInbox` (2d)** instead of an edited initial migration. The 2c migrations were already merged, and a new migration costs nothing. Procurement and Forecasting create the outbox in their initial migration; Reporting publishes nothing yet and has none.
- **`ICurrentUser` defaults to "no user" (2d)** until the BFF provides the signed-in user in stage 3 (#11). Commands then run like background jobs (`app.user_id` empty).
- **TRANSITIONAL headers name their issue (2d).** Each transitional object carries the stage and issue that replaces it (#11–#14). The 2c scripts got the issue numbers as a comment-only change.
- **Full schema diff after 2d** over all twelve schemas: 3,209 statements identical, including the moved supplier tables and all transitional objects. Only permanent differences remain:
  - 33 removed cross-module FKs (ADR 0011 D3/D4);
  - 26 statements of the seven EF history tables;
  - 123 statements of the outbox and inbox tables.


### 7.2 Implementation of 2e

The scope of 2e is as planned. Results and details:

- **SQL suite on the EF-built database in CI.** `tools/verify_database.sh` starts `postgres:17`, builds the database with the MigrationRunner, loads T001 (2,000 SKUs), runs `db/tests/run_tests.sh` and `db/tests/concurrency_test.sh`, then requires `mart.v_data_quality` to be all zero and `util.v_privilege_findings` to be empty. psql runs inside the container, so the local run and the CI run (integration job) are identical. Result: **97 assertions**, concurrency test (B waits ≈ 2 s, then SS200, no negative stock), T001 loaded in ≈ 30 s, data quality 0, no privilege findings (issue #10).
- **Only the supplier rename in tests and data.** T01, T02 and T001 use `procurement.supplier*`; verified mechanically (reverting the rename reproduces the previous files byte for byte). The concurrency test measures its wait with bash arithmetic, because the `postgres:17` image has no `bc`; its SQL is unchanged.
- **Frozen baseline (section 6, step 1).** `db/baseline/v016_schema.sql` is V001–V016 + R001 built on PostgreSQL 17.12 and dumped like the EF database. The old `db/ddl/smartspare_schema.sql` could not serve: it was a PostgreSQL 16 dump. `tools/schema_diff.sh` now compares the EF database with this file (one container instead of two; the schema-subset argument is gone). Result, unchanged from 2d: **3,209 statements identical**; only in V016: the 33 removed cross-module FKs; only in EF: 26 statements of the seven history tables and 123 of the outbox/inbox tables — all documented in `tools/schema_diff.allow`.
- **Regenerated from the EF-built database** (T001 loaded and analysed): `db/ddl/smartspare_schema.sql` (PostgreSQL 17, header with the last migration of every context), `DATA_DICTIONARY.md` (85 relations), the logical schema, import layer, data flow and architecture diagrams (SVG/PNG/draw.io), `docs/SmartSpare_diagrams.drawio` and `smartspare_core.dbml` (43 tables, 48 relationships instead of 80). Suppliers appear under `procurement`; the remaining FKs between schemas point to `ref` (kept, D3) or stay inside Inventory (`catalog`, `inventory`, `raw`, `staging`). The generators connect like `db/scripts/env.sh` (PG* variables, otherwise `.env`), leave `meta` out and show the EF history and outbox/inbox tables in the dictionary only. The architecture diagram got only its database labels fixed; its full refresh is #35.
- **Old build path removed:** `db/migrations`, `db/seed`, `db/scripts/migrate.sh`, `tools/scaffold-efcore.ps1`. `db/scripts/reset_local.sh` now drops the docker compose database and runs the MigrationRunner (verified locally: reset, T001, 97 assertions).
- **Measured on the EF-built database:** 51 business tables (V016: 52 with `meta.schema_migration`), 115 FKs (148 − 33), 146 CHECKs on business tables (+ 10 on outbox/inbox), 1 EXCLUDE, 13 ENUMs, 60 routines, 47 triggers, 19 audited tables, 15 views, 2 materialised views (DATABASE_DESIGN §2).
- **Deferred:** loading T001 into the AppHost database without copying port and password (#33); the `ref` schema comment that still named the removed seed scripts (#34, fixed by the Platform migration `UpdateRefSchemaComment`); the full architecture diagram (#35, redrawn); running the schema diff in CI (#36).

---

## 8. Open questions

| # | Question | Proposed answer |
|---|---|---|
| Q1 | Keep FKs to `ref` (D3), or move module-specific reference tables (`movement_type`, `operating_condition`, `demand_class`, …) into their modules? | Keep in `ref` for the monolith (fewer changes, one seed); the per-table consumer list above makes a later copy into each service mechanical. |
| Q2 | Completing a service order when part of the kit was never reserved and stock is now short. | Issue what is available, report the shortfall in `ServiceKitIssued`, and keep the order completed (parts were physically used); a keeper resolves it with an adjustment. Alternative: Inventory-first "issue kit" command before completion. Decide in stage 6. |
| Q3 | Is "accepted, awaiting `TransferApproved`" visible enough without a new status? | Yes for now (`status = 'accepted' AND transfer_order_id IS NULL`); add a status only if the UI needs it (stage 8). |
| Q4 | `Options=-c role=…` on Azure Database for PostgreSQL Flexible Server. | Works on PostgreSQL 17 (verified in PR 2b). Still to verify on Azure with the first deployment (stage 4); the interceptor fallback (5.5) needs no server support. |
