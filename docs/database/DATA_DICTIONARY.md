# SmartSpare — Data Dictionary

_Generated from the PostgreSQL catalogue by `tools/generate_db_docs.py` on 2026-12-25. Do not edit by hand — change the EF Core migrations (or their SQL parts in `db/sql/`) and regenerate._

The database is built by the EF Core migrations of each module (ADR 0004, ADR 0011); references between modules are plain ids, not foreign keys. Row counts are those of the synthetic demo dataset (`db/testdata/T001`, 2,000 SKUs).

**Legend:** PK = primary key, FK = foreign key (→ referenced table), UQ = unique, NN = NOT NULL, GEN = generated column, ID = identity.

## 1. Overview

| Schema | Layer / module | Tables | Views | Mat. views |
|---|---|---:|---:|---:|
| `ref` | Platform — reference data | 10 | 0 | 0 |
| `iam` | Identity | 15 | 2 | 0 |
| `catalog` | Inventory — catalogue | 7 | 3 | 0 |
| `inventory` | Inventory — stock & transfers | 23 | 4 | 0 |
| `fleet` | Fleet | 18 | 4 | 0 |
| `procurement` | Procurement — suppliers & purchase orders | 19 | 2 | 0 |
| `forecast` | Forecasting (ML) | 35 | 1 | 0 |
| `audit` | Platform — audit | 2 | 1 | 0 |
| `raw` | Inventory — import layer 1 (raw) | 3 | 0 | 0 |
| `staging` | Inventory — import layer 2 (staging) | 3 | 0 | 0 |
| `mart` | Reporting — data mart | 2 | 8 | 2 |
| `util` | Platform — technical utilities | 3 | 1 | 0 |

## 2. Schema `ref` — Platform — reference data

### `ref.agro_calendar_week` (table)

ISO week -> season phase mapping for Lithuania; ML feature (EP03, finding F8).

Rows (demo): **53**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `iso_week` | `smallint` | PK, NN |  | Surrogate primary key. |
| `season_phase_code` | `character varying(20)` | FK → `ref.season_phase`, NN |  | Reference to ref.season_phase. |
| `seasonal_weight` | `numeric(4,2)` | NN |  | Expert seasonal intensity (1.00 = average week); peaks Feb-Mar and Jul-Sep. |

**Data quality expectations / integrity rules**

- Foreign key `fk_agro_calendar_week_phase`: `FOREIGN KEY (season_phase_code) REFERENCES ref.season_phase(code)`
- Primary key `pk_agro_calendar_week`: `PRIMARY KEY (iso_week)`
- Check `ck_agro_calendar_week_range`: `CHECK (((iso_week >= 1) AND (iso_week <= 53)))`
- Check `ck_agro_calendar_week_weight`: `CHECK (((seasonal_weight > (0)::numeric) AND (seasonal_weight <= (5)::numeric)))`

**Indexes**

- `ix_agro_calendar_week_phase` — `btree (season_phase_code)`
- `pk_agro_calendar_week` — `btree (iso_week)`

### `ref.assignment_role` (table)

Roles of responsible employees per record kind (ADR 0026); grants_scope marks the roles that give rights.

Rows (demo): **10**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `record_kind` | `character varying(20)` | PK, NN |  | Kind of record the role applies to. |
| `code` | `character varying(30)` | PK, NN |  | Business code, e.g. BRAND_MANAGER. |
| `name` | `character varying(80)` | NN |  | Display name. |
| `grants_scope` | `boolean` | NN |  | TRUE if the assignment gives a right: brand approval scope or hub access. |

**Data quality expectations / integrity rules**

- Primary key `pk_assignment_role`: `PRIMARY KEY (record_kind, code)`
- Check `ck_assignment_role_code`: `CHECK (((code)::text ~ '^[A-Z_]{3,30}$'::text))`
- Check `ck_assignment_role_kind`: `CHECK (((record_kind)::text = ANY ((ARRAY['brand'::character varying, 'warehouse'::character varying, 'manufacturer'::character varying, 'part'::character varying, 'supplier'::character varying])::text[])))`

**Indexes**

- `pk_assignment_role` — `btree (record_kind, code)`

### `ref.currency` (table)

ISO 4217 currencies that prices and purchase orders may use (ADR 0030); no exchange rates are kept.

Rows (demo): **10**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `code` | `character(3)` | PK, NN |  | ISO 4217 alphabetic code, e.g. EUR. |
| `name` | `character varying(60)` | NN |  | Display name. |
| `minor_units` | `smallint` | NN |  | ISO 4217 minor units (decimals), e.g. 2 for EUR. |

**Data quality expectations / integrity rules**

- Primary key `pk_currency`: `PRIMARY KEY (code)`
- Check `ck_currency_code`: `CHECK ((code ~ '^[A-Z]{3}$'::text))`
- Check `ck_currency_minor_units`: `CHECK (((minor_units >= 0) AND (minor_units <= 4)))`

**Indexes**

- `pk_currency` — `btree (code)`

### `ref.demand_class` (table)

Syntetos-Boylan demand classification by ADI (cut-off 1.32) and CV² (cut-off 0.49); ranges are [lower, upper).

Rows (demo): **4**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `code` | `character varying(15)` | PK, NN |  | Surrogate primary key. |
| `name` | `character varying(40)` | NN |  | Display name. |
| `adi_lower` | `numeric(6,3)` | NN |  |  |
| `adi_upper` | `numeric(6,3)` | NN |  |  |
| `cv2_lower` | `numeric(6,3)` | NN |  |  |
| `cv2_upper` | `numeric(6,3)` | NN |  |  |
| `description` | `text` |  |  | Description. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_class`: `PRIMARY KEY (code)`
- Check `ck_demand_class_adi`: `CHECK (((adi_lower >= (0)::numeric) AND (adi_upper > adi_lower)))`
- Check `ck_demand_class_cv2`: `CHECK (((cv2_lower >= (0)::numeric) AND (cv2_upper > cv2_lower)))`

**Indexes**

- `pk_demand_class` — `btree (code)`

### `ref.machine_type` (table)

Machine types: tractor, combine harvester, seeder, sprayer, forage harvester ...

Rows (demo): **6**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(20)` | UQ, NN |  | Business code (natural key). |
| `name` | `character varying(80)` | NN |  | Display name. |

**Data quality expectations / integrity rules**

- Primary key `pk_machine_type`: `PRIMARY KEY (id)`
- Unique `uq_machine_type_code`: `UNIQUE (code)`

**Indexes**

- `pk_machine_type` — `btree (id)`
- `uq_machine_type_code` — `btree (code)`

### `ref.movement_type` (table)

Types of stock ledger movements and their effect on the on-hand balance.

Rows (demo): **10**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `code` | `character varying(20)` | PK, NN |  | Surrogate primary key. |
| `name` | `character varying(80)` | NN |  | Display name. |
| `balance_sign` | `smallint` | NN |  | +1 increases on-hand stock, -1 decreases it, 0 = no physical effect (imported historical demand). |
| `is_demand` | `boolean` | NN |  | TRUE if the movement represents customer/service demand used for forecasting. |
| `description` | `text` |  |  | Description. |

**Data quality expectations / integrity rules**

- Primary key `pk_movement_type`: `PRIMARY KEY (code)`
- Check `ck_movement_type_code`: `CHECK (((code)::text ~ '^[A-Z_]{3,20}$'::text))`
- Check `ck_movement_type_demand_is_issue`: `CHECK (((NOT is_demand) OR (balance_sign = ANY (ARRAY['-1'::integer, 0]))))`
- Check `ck_movement_type_sign`: `CHECK ((balance_sign = ANY (ARRAY['-1'::integer, 0, 1])))`

**Indexes**

- `pk_movement_type` — `btree (code)`

### `ref.operating_condition` (table)

Operating conditions that shorten OEM service intervals (finding F5: e.g. non-prescribed oil halves the interval).

Rows (demo): **4**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(20)` | UQ, NN |  | Business code (natural key). |
| `name` | `character varying(120)` | NN |  | Display name. |
| `interval_factor` | `numeric(4,2)` | NN |  | Multiplier applied to the OEM interval: 1.00 = normal, 0.50 = halved. |

**Data quality expectations / integrity rules**

- Primary key `pk_operating_condition`: `PRIMARY KEY (id)`
- Unique `uq_operating_condition_code`: `UNIQUE (code)`
- Check `ck_operating_condition_factor`: `CHECK (((interval_factor > (0)::numeric) AND (interval_factor <= (1)::numeric)))`

**Indexes**

- `pk_operating_condition` — `btree (id)`
- `uq_operating_condition_code` — `btree (code)`

### `ref.part_category` (table)

Hierarchical (self-referencing) spare part category tree, e.g. FILTERS > OIL_FILTERS.

Rows (demo): **31**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `parent_id` | `integer` | FK → `ref.part_category` |  | Parent category; NULL for a root category (recursive 1:N relationship). |
| `code` | `character varying(30)` | UQ, NN |  | Business code (natural key). |
| `name` | `character varying(120)` | NN |  | Display name. |

**Data quality expectations / integrity rules**

- Foreign key `fk_part_category_parent`: `FOREIGN KEY (parent_id) REFERENCES ref.part_category(id) ON DELETE RESTRICT`
- Primary key `pk_part_category`: `PRIMARY KEY (id)`
- Unique `uq_part_category_code`: `UNIQUE (code)`
- Check `ck_part_category_not_self`: `CHECK ((parent_id IS DISTINCT FROM id))`

**Indexes**

- `ix_part_category_parent` — `btree (parent_id)`
- `pk_part_category` — `btree (id)`
- `uq_part_category_code` — `btree (code)`

### `ref.season_phase` (table)

Agrotechnical season phases (winter repair, sowing, crop care, harvest, autumn tillage).

Rows (demo): **6**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `code` | `character varying(20)` | PK, NN |  | Surrogate primary key. |
| `name` | `character varying(80)` | NN |  | Display name. |

**Data quality expectations / integrity rules**

- Primary key `pk_season_phase`: `PRIMARY KEY (code)`

**Indexes**

- `pk_season_phase` — `btree (code)`

### `ref.unit_of_measure` (table)

Units of measure of spare parts (PCS, L, KG, M, SET).

Rows (demo): **5**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(10)` | UQ, NN |  | Business code (natural key). |
| `name` | `character varying(50)` | NN |  | Display name. |
| `is_fractional` | `boolean` | NN | `false` | TRUE if quantities may be fractional (litres of oil); FALSE for pieces. |

**Data quality expectations / integrity rules**

- Primary key `pk_unit_of_measure`: `PRIMARY KEY (id)`
- Unique `uq_unit_of_measure_code`: `UNIQUE (code)`
- Check `ck_unit_of_measure_code`: `CHECK (((code)::text ~ '^[A-Z0-9]{1,10}$'::text))`

**Indexes**

- `pk_unit_of_measure` — `btree (id)`
- `uq_unit_of_measure_code` — `btree (code)`

## 3. Schema `iam` — Identity

### `iam.__ef_migrations_history` (table)

Rows (demo): **40**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `iam.app_user` (table)

Dealership employees using SmartSpare. Contains personal data (full_name, email, phone): masked for app_read / app_audit.

Rows (demo): **13**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN | `gen_random_uuid()` | Surrogate primary key. |
| `user_name` | `citext` | UQ, NN |  |  |
| `password_hash` | `text` |  |  | ASP.NET Core Identity V3 hash (PBKDF2-HMAC-SHA512, 220,000 iterations; older hashes are rehashed at sign-in). Plain text is impossible by CHECK. |
| `security_stamp` | `uuid` | NN | `gen_random_uuid()` | Changes on password/role change; invalidates issued sign-in cookies (security stamp validation). |
| `is_active` | `boolean` | NN | `true` | FALSE = deactivated, kept for history. |
| `failed_login_count` | `smallint` | NN | `0` |  |
| `lockout_end` | `timestamp with time zone` |  |  |  |
| `last_login_at` | `timestamp with time zone` |  |  | Time of the last login event. |
| `anonymised_at` | `timestamp with time zone` |  |  | Set by iam.anonymise_user() (GDPR Art. 17); the row is kept so audit references stay valid. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `employee_id` | `uuid` | FK → `iam.employee`, NN |  | The employee the account belongs to (iam.employee); never null. |

**Data quality expectations / integrity rules**

- Foreign key `fk_app_user_employee`: `FOREIGN KEY (employee_id) REFERENCES iam.employee(id) ON DELETE RESTRICT`
- Primary key `pk_app_user`: `PRIMARY KEY (id)`
- Unique `uq_app_user_user_name`: `UNIQUE (user_name)`
- Check `ck_app_user_active_has_password`: `CHECK (((password_hash IS NOT NULL) OR (NOT is_active)))`
- Check `ck_app_user_anonymised_inactive`: `CHECK (((anonymised_at IS NULL) OR (NOT is_active)))`
- Check `ck_app_user_failed_logins`: `CHECK (((failed_login_count >= 0) AND (failed_login_count <= 100)))`
- Check `ck_app_user_password_hash_format`: `CHECK (((password_hash IS NULL) OR (password_hash ~ '^AQAAAA[A-Za-z0-9+/]{76,}={0,2}$'::text)))`
- Check `ck_app_user_user_name`: `CHECK (((user_name ~ '^[a-z0-9._-]{3,50}$'::citext) AND ((user_name)::text = lower((user_name)::text))))`

**Indexes**

- `pk_app_user` — `btree (id)`
- `uq_app_user_employee` — `btree (employee_id)`
- `uq_app_user_user_name` — `btree (user_name)`

**Triggers:** `trg_app_user_updated_at: util.trg_set_updated_at`, `trg_app_user_write_rule: iam.trg_app_user_write_rule`, `trg_audit: audit.trg_row_audit`

### `iam.brand_snapshot` (table)

Read-only copy of the Inventory brands, fed by BrandCatalogChanged. Written only by iam.apply_brands.

Rows (demo): **8**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `brand_id` | `smallint` | PK, NN |  | Inventory brand id (catalog.brand.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Brand code, e.g. CLAAS. |
| `name` | `character varying(80)` | NN |  | Brand name. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in the catalogue; not offered for new assignments. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_brand_snapshot`: `PRIMARY KEY (brand_id)`

**Indexes**

- `pk_brand_snapshot` — `btree (brand_id)`

### `iam.data_protection_keys` (table)

ASP.NET Core Data Protection key ring of the single host (cookies, antiforgery tokens). Secret material: no app_read grant, no audit.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` |  |
| `friendly_name` | `text` |  |  | Key id as written by the key manager (key-&lt;guid&gt;). |
| `xml` | `text` |  |  | Key descriptor XML; encrypted at rest when the host configures key protection. |

**Data quality expectations / integrity rules**

- Primary key `pk_data_protection_keys`: `PRIMARY KEY (id)`

**Indexes**

- `pk_data_protection_keys` — `btree (id)`

### `iam.employee` (table)

Employees of the dealership: the single source of who is who (ADR 0026). Contains personal data (full_name, email, phone).

Rows (demo): **21**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN | `gen_random_uuid()` |  |
| `code` | `character varying(10)` | NN |  | Employee number, e.g. E0001. |
| `full_name` | `character varying(150)` | NN |  | PERSONAL DATA (GDPR). Masked by util.mask_name for read-only roles. |
| `email` | `citext` |  |  | PERSONAL DATA (GDPR). Corporate e-mail. |
| `phone` | `character varying(30)` |  |  | PERSONAL DATA (GDPR). |
| `position_id` | `smallint` | FK → `iam."position"`, NN |  | The position; its role template gives the account's roles. |
| `hired_on` | `date` |  |  |  |
| `left_on` | `date` |  |  | Set when the employee is archived (left the company). |
| `is_archived` | `boolean` | NN | `false` | TRUE = left the company; the account cannot sign in. |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  |  |
| `anonymised_at` | `timestamp with time zone` |  |  | Set by iam.anonymise_employee() (GDPR Art. 17). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_employee_position`: `FOREIGN KEY (position_id) REFERENCES iam."position"(id) ON DELETE RESTRICT`
- Primary key `pk_employee`: `PRIMARY KEY (id)`
- Check `ck_employee_anonymised_archived`: `CHECK (((anonymised_at IS NULL) OR is_archived))`
- Check `ck_employee_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL) AND (left_on IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_employee_code`: `CHECK (((code)::text ~ '^E[0-9]{4,6}$'::text))`
- Check `ck_employee_dates`: `CHECK (((left_on IS NULL) OR (hired_on IS NULL) OR (left_on >= hired_on)))`
- Check `ck_employee_email`: `CHECK (((email IS NULL) OR (email ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$'::citext)))`
- Check `ck_employee_phone`: `CHECK (((phone IS NULL) OR ((phone)::text ~ '^\+?[0-9 ()-]{7,20}$'::text)))`

**Indexes**

- `ix_employee_full_name_trgm` — `gin (full_name gin_trgm_ops)`
- `ix_employee_position` — `btree (position_id)`
- `pk_employee` — `btree (id)`
- `uq_employee_code` — `btree (code)`
- `uq_employee_email` — `btree (email)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_employee_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `iam.employee_responsibility` (table)

Projection of the rights-bearing responsible employees of brands and warehouses (ADR 0026); written only by the ResponsibilitiesChanged consumer.

Rows (demo): **16**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `record_kind` | `character varying(20)` | PK, NN |  |  |
| `record_id` | `smallint` | PK, NN |  | Brand or warehouse id of the Inventory module; no FK across modules. |
| `employee_id` | `uuid` | PK, FK → `iam.employee`, NN |  |  |
| `assignment_role` | `character varying(30)` | PK, NN |  |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_employee_responsibility_employee`: `FOREIGN KEY (employee_id) REFERENCES iam.employee(id) ON DELETE RESTRICT`
- Primary key `pk_employee_responsibility`: `PRIMARY KEY (record_kind, record_id, employee_id, assignment_role)`
- Check `ck_employee_responsibility_kind`: `CHECK (((record_kind)::text = ANY ((ARRAY['brand'::character varying, 'warehouse'::character varying])::text[])))`

**Indexes**

- `ix_employee_responsibility_employee` — `btree (employee_id)`
- `pk_employee_responsibility` — `btree (record_kind, record_id, employee_id, assignment_role)`

### `iam.inbox_message` (table)

Integration events already handled by a consumer of this module (idempotent receiver, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `message_id` | `uuid` | PK, NN |  | Id of the handled event. |
| `consumer` | `character varying(300)` | PK, NN |  | Handler that consumed the event. |
| `processed_at` | `timestamp with time zone` | NN | `now()` | Time the event was handled. |

**Data quality expectations / integrity rules**

- Primary key `pk_inbox_message`: `PRIMARY KEY (message_id, consumer)`

**Indexes**

- `pk_inbox_message` — `btree (message_id, consumer)`

### `iam.outbox_message` (table)

Integration events of this module waiting for delivery (transactional outbox, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN |  | Event id; receivers deduplicate by it. |
| `occurred_at` | `timestamp with time zone` | NN |  | Time the event occurred. |
| `type` | `character varying(300)` | NN |  | CLR type of the event (Namespace.Type, Assembly). |
| `payload` | `jsonb` | NN |  | Event serialized as a JSON object. |
| `processed_at` | `timestamp with time zone` |  |  | Time the event was delivered to every consumer; NULL = pending. |
| `attempts` | `integer` | NN | `0` | Failed delivery attempts so far. |
| `error` | `character varying(2000)` |  |  | Last delivery error, if any. |
| `exhausted_at` | `timestamp with time zone` |  |  | Time the event ran out of delivery attempts and was parked for an operator; NULL = still being delivered. |
| `next_attempt_at` | `timestamp with time zone` |  |  | Earliest time of the next delivery attempt after a failure (exponential back-off); NULL = now. |
| `trace_parent` | `character varying(64)` |  |  | W3C traceparent of the request that raised the event; the publish span links to it. NULL outside a trace. |

**Data quality expectations / integrity rules**

- Primary key `pk_outbox_message`: `PRIMARY KEY (id)`
- Check `ck_outbox_message_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_outbox_message_payload`: `CHECK ((jsonb_typeof(payload) = 'object'::text))`

**Indexes**

- `ix_outbox_message_exhausted` — `btree (exhausted_at) WHERE ((exhausted_at IS NOT NULL) AND (processed_at IS NULL))`
- `ix_outbox_message_pending` — `btree (occurred_at) WHERE ((processed_at IS NULL) AND (exhausted_at IS NULL))`
- `pk_outbox_message` — `btree (id)`

### `iam.permission` (table)

The fixed permission catalogue defined in code (<Module>.<Resource>.<Action>, ADR 0028); roles bundle these.

Rows (demo): **100**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `code` | `character varying(100)` | PK, NN |  | Permission name, e.g. Inventory.Transfer.Approve. |
| `module` | `character varying(30)` | NN |  | Module, for grouping in the UI. |
| `description` | `character varying(200)` | NN |  | What the permission allows. |

**Data quality expectations / integrity rules**

- Primary key `pk_permission`: `PRIMARY KEY (code)`
- Check `ck_permission_code`: `CHECK (((code)::text ~ '^[A-Z][A-Za-z]+\.[A-Z][A-Za-z]+\.[A-Z][A-Za-z]+$'::text))`

**Indexes**

- `pk_permission` — `btree (code)`

### `iam.position` (table)

Job positions of the dealership; the role template of a position gives its employees their application roles (ADR 0026).

Rows (demo): **10**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(30)` | NN |  | Business key, e.g. BRAND_MANAGER. |
| `name` | `character varying(120)` | NN |  | Display name. |
| `description` | `character varying(500)` |  |  |  |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted; cannot be chosen for employees. |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the position (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |
| `is_locked` | `boolean` | NN | `false` | A built-in position that cannot be changed or archived (the Superadministrator, ADR 0028). |

**Data quality expectations / integrity rules**

- Primary key `pk_position`: `PRIMARY KEY (id)`
- Check `ck_position_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_position_code`: `CHECK (((code)::text ~ '^[A-Z0-9_]{2,30}$'::text))`

**Indexes**

- `ix_position_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_position` — `btree (id)`
- `uq_position_code` — `btree (code)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_position_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `iam.position_role` (table)

Role template: the application roles every employee of the position has.

Rows (demo): **10**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `position_id` | `smallint` | PK, FK → `iam."position"`, NN |  |  |
| `role_id` | `smallint` | PK, FK → `iam.role`, NN |  | Reference to iam.role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_position_role_position`: `FOREIGN KEY (position_id) REFERENCES iam."position"(id) ON DELETE CASCADE`
- Foreign key `fk_position_role_role`: `FOREIGN KEY (role_id) REFERENCES iam.role(id) ON DELETE RESTRICT`
- Primary key `pk_position_role`: `PRIMARY KEY (position_id, role_id)`

**Indexes**

- `ix_position_role_role` — `btree (role_id)`
- `pk_position_role` — `btree (position_id, role_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `iam.responsibility_source` (table)

Newest applied ResponsibilitiesChanged per record (order-safe projection).

Rows (demo): **15**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `record_kind` | `character varying(20)` | PK, NN |  |  |
| `record_id` | `smallint` | PK, NN |  |  |
| `source_occurred_at` | `timestamp with time zone` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk_responsibility_source`: `PRIMARY KEY (record_kind, record_id)`

**Indexes**

- `pk_responsibility_source` — `btree (record_kind, record_id)`

### `iam.role` (table)

Application (RBAC) roles from the BA: BRAND_MANAGER, SERVICE_ENGINEER, WAREHOUSE_KEEPER, INVENTORY_PLANNER, SPONSOR, ADMINISTRATOR.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(30)` | UQ, NN |  | Business code (natural key). |
| `name` | `character varying(80)` | NN |  | Display name. |
| `description` | `text` |  |  | Description. |
| `is_archived` | `boolean` | NN | `false` | Archived roles cannot be put in a role template. |
| `is_locked` | `boolean` | NN | `false` | A built-in role that cannot be changed or archived (ADR 0028). |
| `is_customised` | `boolean` | NN | `false` | A seeded role whose permissions an administrator changed away from the shipped set (#211). |
| `upgrade_pending` | `character varying(20)` |  |  | Version whose migration granted a permission to this customised role, until an administrator confirms it (#211). |

**Data quality expectations / integrity rules**

- Primary key `pk_role`: `PRIMARY KEY (id)`
- Unique `uq_role_code`: `UNIQUE (code)`
- Check `ck_role_code`: `CHECK (((code)::text ~ '^[A-Z_]{3,30}$'::text))`

**Indexes**

- `pk_role` — `btree (id)`
- `uq_role_code` — `btree (code)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `iam.role_permission` (table)

Role bundles: a role grants exactly these permissions (additive, no deny rules; ADR 0028).

Rows (demo): **342**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `role_id` | `smallint` | PK, FK → `iam.role`, NN |  | Reference to iam.role. |
| `permission` | `character varying(100)` | PK, FK → `iam.permission`, NN |  | Reference to iam.permission. |

**Data quality expectations / integrity rules**

- Foreign key `fk_role_permission_permission`: `FOREIGN KEY (permission) REFERENCES iam.permission(code) ON DELETE RESTRICT`
- Foreign key `fk_role_permission_role`: `FOREIGN KEY (role_id) REFERENCES iam.role(id) ON DELETE CASCADE`
- Primary key `pk_role_permission`: `PRIMARY KEY (role_id, permission)`

**Indexes**

- `ix_role_permission_permission` — `btree (permission)`
- `pk_role_permission` — `btree (role_id, permission)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `iam.v_app_user_masked` (view)

User directory with masked personal data from the employee (name -> initials, e-mail and phone partially hidden); roles from the position.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` |  |  |  |
| `user_name` | `citext` |  |  |  |
| `full_name_masked` | `text` |  |  |  |
| `email_masked` | `text` |  |  |  |
| `phone_masked` | `text` |  |  |  |
| `is_active` | `boolean` |  |  |  |
| `roles` | `character varying[]` |  |  |  |
| `last_login_at` | `timestamp with time zone` |  |  |  |
| `created_at` | `timestamp with time zone` |  |  |  |
| `is_anonymised` | `boolean` |  |  |  |

### `iam.v_employee_masked` (view)

Employees with masked personal data, for read-only roles.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` |  |  |  |
| `code` | `character varying(10)` |  |  |  |
| `full_name_masked` | `text` |  |  |  |
| `email_masked` | `text` |  |  |  |
| `position_id` | `smallint` |  |  |  |
| `hired_on` | `date` |  |  |  |
| `left_on` | `date` |  |  |  |
| `is_archived` | `boolean` |  |  |  |
| `is_anonymised` | `boolean` |  |  |  |

### `iam.warehouse_snapshot` (table)

Read-only copy of the Inventory warehouses, fed by WarehouseCatalogChanged. Written only by iam.apply_warehouses.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id (inventory.warehouse.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Warehouse code, e.g. KLP. |
| `name` | `character varying(120)` | NN |  | Warehouse name. |
| `is_central_hub` | `boolean` | NN |  | TRUE = the central hub. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in Inventory; not offered in the user form. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_warehouse_snapshot`: `PRIMARY KEY (warehouse_id)`

**Indexes**

- `pk_warehouse_snapshot` — `btree (warehouse_id)`

## 4. Schema `catalog` — Inventory — catalogue

### `catalog.brand` (table)

Machinery / OEM brands (Claas, John Deere, Fendt, Massey Ferguson, Lemken, Väderstad ...).

Rows (demo): **8**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(10)` | NN |  | Business key, e.g. CLAAS; never changes after creation. |
| `name` | `character varying(80)` | NN |  | Display name. |
| `country_code` | `character(2)` | NN |  | ISO 3166-1 alpha-2 country of the manufacturer. |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_brand`: `PRIMARY KEY (id)`
- Check `ck_brand_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_brand_country`: `CHECK ((country_code ~ '^[A-Z]{2}$'::text))`

**Indexes**

- `ix_brand_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_brand_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_brand` — `btree (id)`
- `uq_brand_code` — `btree (code)`
- `uq_brand_name` — `btree (name)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_brand_catalogue_guard: catalog.trg_brand_catalogue_guard`, `trg_brand_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `catalog.brand_responsible` (table)

Responsible employees of a brand with their assignment role (ADR 0026); the employee is an id of the Identity module.

Rows (demo): **9**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `brand_id` | `smallint` | FK → `catalog.brand`, NN |  |  |
| `employee_id` | `uuid` | NN |  | Employee (iam.employee); no FK across modules. |
| `assignment_role` | `character varying(30)` | FK → `ref.assignment_role`, NN |  | ref.assignment_role.code for this record kind. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who assigned it. |
| `record_kind` | `character varying(20)` | FK → `ref.assignment_role` | `'brand'::character varying` | Always the record kind of this table; part of the FK to ref.assignment_role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_brand_responsible_brand`: `FOREIGN KEY (brand_id) REFERENCES catalog.brand(id) ON DELETE RESTRICT`
- Foreign key `fk_brand_responsible_role`: `FOREIGN KEY (record_kind, assignment_role) REFERENCES ref.assignment_role(record_kind, code) ON DELETE RESTRICT`
- Primary key `pk_brand_responsible`: `PRIMARY KEY (id)`
- Check `ck_brand_responsible_kind`: `CHECK (((record_kind)::text = 'brand'::text))`

**Indexes**

- `ix_brand_responsible_employee` — `btree (employee_id)`
- `pk_brand_responsible` — `btree (id)`
- `uq_brand_responsible` — `btree (brand_id, employee_id, assignment_role)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_no_self_grant: inventory.trg_no_self_grant`, `trg_require_permission: inventory.trg_require_assignment_permission`

### `catalog.manufacturer` (table)

Makers of parts, e.g. MANN+HUMMEL; a part may name one (ADR 0025).

Rows (demo): **3**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(20)` | NN |  | Business key, e.g. MANN; never changes after creation. |
| `name` | `character varying(200)` | NN |  | Display name. |
| `country_code` | `character(2)` |  |  | ISO 3166-1 alpha-2 country, if known. |
| `website` | `character varying(200)` |  |  | Website, if known. |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_manufacturer`: `PRIMARY KEY (id)`
- Check `ck_manufacturer_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_manufacturer_code`: `CHECK (((code)::text ~ '^[A-Z0-9_]{2,20}$'::text))`
- Check `ck_manufacturer_country`: `CHECK (((country_code IS NULL) OR (country_code ~ '^[A-Z]{2}$'::text)))`

**Indexes**

- `ix_manufacturer_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_manufacturer_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_manufacturer` — `btree (id)`
- `uq_manufacturer_code` — `btree (code)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_manufacturer_catalogue_guard: catalog.trg_manufacturer_catalogue_guard`, `trg_manufacturer_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `catalog.manufacturer_responsible` (table)

Responsible employees of a manufacturer with their assignment role (ADR 0026); the employee is an id of the Identity module.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `manufacturer_id` | `smallint` | FK → `catalog.manufacturer`, NN |  |  |
| `employee_id` | `uuid` | NN |  | Employee (iam.employee); no FK across modules. |
| `assignment_role` | `character varying(30)` | FK → `ref.assignment_role`, NN |  | ref.assignment_role.code for this record kind. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who assigned it. |
| `record_kind` | `character varying(20)` | FK → `ref.assignment_role` | `'manufacturer'::character varying` | Always the record kind of this table; part of the FK to ref.assignment_role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_manufacturer_responsible_manufacturer`: `FOREIGN KEY (manufacturer_id) REFERENCES catalog.manufacturer(id) ON DELETE RESTRICT`
- Foreign key `fk_manufacturer_responsible_role`: `FOREIGN KEY (record_kind, assignment_role) REFERENCES ref.assignment_role(record_kind, code) ON DELETE RESTRICT`
- Primary key `pk_manufacturer_responsible`: `PRIMARY KEY (id)`
- Check `ck_manufacturer_responsible_kind`: `CHECK (((record_kind)::text = 'manufacturer'::text))`

**Indexes**

- `ix_manufacturer_responsible_employee` — `btree (employee_id)`
- `pk_manufacturer_responsible` — `btree (id)`
- `uq_manufacturer_responsible` — `btree (manufacturer_id, employee_id, assignment_role)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_permission: inventory.trg_require_assignment_permission`

### `catalog.part` (table)

Spare part (SKU) catalogue; natural key = brand + OEM part number.

Rows (demo): **2,032**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `brand_id` | `smallint` | FK → `catalog.brand`, NN |  | Reference to catalog.brand. |
| `oem_part_number` | `character varying(40)` | NN |  | Manufacturer part number, upper-case, normalised during import. |
| `description` | `character varying(300)` | NN |  | Description. |
| `category_id` | `integer` | FK → `ref.part_category`, NN |  | Reference to ref.part_category. |
| `uom_id` | `smallint` | FK → `ref.unit_of_measure`, NN |  | Reference to ref.unit_of_measure. |
| `weight_kg` | `numeric(9,3)` |  |  |  |
| `unit_cost` | `numeric(12,2)` | NN |  | Standard (valuation) cost per unit, EUR. Money is numeric, never float. |
| `is_condition_based` | `boolean` | NN | `false` | TRUE for parts replaced "as required" (air/cab filters, finding F6): demand only from the forecast stream. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `manufacturer_id` | `smallint` | FK → `catalog.manufacturer` |  | Maker of the part (catalog.manufacturer), if known. |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |

**Data quality expectations / integrity rules**

- Foreign key `fk_part_brand`: `FOREIGN KEY (brand_id) REFERENCES catalog.brand(id)`
- Foreign key `fk_part_category`: `FOREIGN KEY (category_id) REFERENCES ref.part_category(id)`
- Foreign key `fk_part_manufacturer`: `FOREIGN KEY (manufacturer_id) REFERENCES catalog.manufacturer(id)`
- Foreign key `fk_part_uom`: `FOREIGN KEY (uom_id) REFERENCES ref.unit_of_measure(id)`
- Primary key `pk_part`: `PRIMARY KEY (id)`
- Unique `uq_part_brand_oem`: `UNIQUE (brand_id, oem_part_number)`
- Check `ck_part_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_part_description`: `CHECK ((length(btrim((description)::text)) >= 3))`
- Check `ck_part_oem_number`: `CHECK (((oem_part_number)::text ~ '^[A-Z0-9][A-Z0-9.\-/]{2,39}$'::text))`
- Check `ck_part_unit_cost`: `CHECK ((unit_cost >= (0)::numeric))`
- Check `ck_part_weight`: `CHECK (((weight_kg IS NULL) OR (weight_kg >= (0)::numeric)))`

**Indexes**

- `ix_part_category` — `btree (category_id)`
- `ix_part_description_trgm` — `gin (description gin_trgm_ops)`
- `ix_part_manufacturer` — `btree (manufacturer_id)`
- `ix_part_oem_number_trgm` — `gin (oem_part_number gin_trgm_ops)`
- `ix_part_uom` — `btree (uom_id)`
- `pk_part` — `btree (id)`
- `uq_part_brand_oem` — `btree (brand_id, oem_part_number)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_part_catalogue_guard: catalog.trg_part_catalogue_guard`, `trg_part_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `catalog.part_analogue` (table)

Typed link between two parts (ADR 0027): interchangeable (stored once, smaller id first) or supersedes (new part -> old part), with a demand scaling factor (US15).

Rows (demo): **3**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | FK → `catalog.part`, NN |  | The part; for a supersession the new part, for an interchangeable link the smaller id. |
| `analogue_part_id` | `bigint` | FK → `catalog.part`, NN |  | The analogue; for a supersession the old part it replaces. |
| `scaling_factor` | `numeric(5,3)` | NN | `1.000` | Units of the analogue per unit of the part, applied to the analogue's demand history (US15). |
| `valid_from` | `date` | NN | `CURRENT_DATE` |  |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `created_by` | `uuid` |  |  | User who linked the parts. |
| `link_type` | `catalog.analogue_link_type` | NN |  | interchangeable (symmetric, groups) or supersedes (new -&gt; old, at most one successor, no cycles). |
| `note` | `character varying(300)` |  |  |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Foreign key `fk_part_analogue_analogue`: `FOREIGN KEY (analogue_part_id) REFERENCES catalog.part(id) ON DELETE RESTRICT`
- Foreign key `fk_part_analogue_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id) ON DELETE CASCADE`
- Primary key `pk_part_analogue`: `PRIMARY KEY (id)`
- Check `ck_part_analogue_distinct`: `CHECK ((part_id <> analogue_part_id))`
- Check `ck_part_analogue_factor`: `CHECK (((scaling_factor > (0)::numeric) AND (scaling_factor <= (10)::numeric)))`
- Check `ck_part_analogue_interchangeable_order`: `CHECK (((link_type <> 'interchangeable'::catalog.analogue_link_type) OR (part_id < analogue_part_id)))`

**Indexes**

- `ix_part_analogue_analogue` — `btree (analogue_part_id)`
- `ix_part_analogue_part` — `btree (part_id)`
- `pk_part_analogue` — `btree (id)`
- `uq_part_analogue_one_successor` — `btree (analogue_part_id) WHERE (link_type = 'supersedes'::catalog.analogue_link_type)`
- `uq_part_analogue_pair` — `btree (LEAST(part_id, analogue_part_id), GREATEST(part_id, analogue_part_id))`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_part_analogue_demand_keys: inventory.trg_part_analogue_demand_keys`, `trg_part_analogue_rules: catalog.trg_part_analogue_rules`, `trg_part_analogue_updated_at: util.trg_set_updated_at`

### `catalog.part_responsible` (table)

Responsible employees of a part with their assignment role (ADR 0026); the employee is an id of the Identity module.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `part_id` | `bigint` | FK → `catalog.part`, NN |  |  |
| `employee_id` | `uuid` | NN |  | Employee (iam.employee); no FK across modules. |
| `assignment_role` | `character varying(30)` | FK → `ref.assignment_role`, NN |  | ref.assignment_role.code for this record kind. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who assigned it. |
| `record_kind` | `character varying(20)` | FK → `ref.assignment_role` | `'part'::character varying` | Always the record kind of this table; part of the FK to ref.assignment_role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_part_responsible_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id) ON DELETE RESTRICT`
- Foreign key `fk_part_responsible_role`: `FOREIGN KEY (record_kind, assignment_role) REFERENCES ref.assignment_role(record_kind, code) ON DELETE RESTRICT`
- Primary key `pk_part_responsible`: `PRIMARY KEY (id)`
- Check `ck_part_responsible_kind`: `CHECK (((record_kind)::text = 'part'::text))`

**Indexes**

- `ix_part_responsible_employee` — `btree (employee_id)`
- `pk_part_responsible` — `btree (id)`
- `uq_part_responsible` — `btree (part_id, employee_id, assignment_role)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_permission: inventory.trg_require_assignment_permission`

### `catalog.v_part_analogue_group` (view)

ADR 0027: each part with its interchangeability group (connected component of interchangeable links; group_id = smallest part id).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` |  |  |  |
| `group_id` | `bigint` |  |  |  |

### `catalog.v_part_demand_key` (view)

ADR 0027 decision 5 for stage 8: resolve to the end of the supersession chain, then pool by that part's interchangeability group; each part maps to exactly one key.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` |  |  |  |
| `current_part_id` | `bigint` |  |  |  |
| `group_id` | `bigint` |  |  |  |
| `factor` | `numeric` |  |  |  |

### `catalog.v_part_successor` (view)

ADR 0027: each part resolved to the end of its supersession chain (current_part_id), with the chain length and the product of its scaling factors.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` |  |  |  |
| `current_part_id` | `bigint` |  |  |  |
| `chain_length` | `integer` |  |  |  |
| `factor` | `numeric` |  |  |  |

## 5. Schema `inventory` — Inventory — stock & transfers

### `inventory.__ef_migrations_history` (table)

Rows (demo): **48**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `inventory.adjustment_reason` (table)

Why stock is corrected; every stock adjustment names an active reason (ADR 0025).

Rows (demo): **6**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(30)` | NN |  | Business key, e.g. DAMAGED; never changes after creation. |
| `name` | `character varying(200)` | NN |  | Display name. |
| `direction` | `character varying(4)` | NN |  | IN: surpluses only; OUT: shortages only; BOTH. |
| `requires_note` | `boolean` | NN | `false` | An adjustment with this reason must have a note. |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_adjustment_reason`: `PRIMARY KEY (id)`
- Check `ck_adjustment_reason_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_adjustment_reason_code`: `CHECK (((code)::text ~ '^[A-Z0-9_]{2,30}$'::text))`
- Check `ck_adjustment_reason_direction`: `CHECK (((direction)::text = ANY (ARRAY['IN'::text, 'OUT'::text, 'BOTH'::text])))`

**Indexes**

- `ix_adjustment_reason_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_adjustment_reason_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_adjustment_reason` — `btree (id)`
- `uq_adjustment_reason_code` — `btree (code)`

**Triggers:** `trg_adjustment_reason_updated_at: util.trg_set_updated_at`, `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `inventory.demand_exception` (table)

1:1 annotation of a demand movement as exceptional (US08). Kept separate because the ledger is immutable; excluded from ML training.

Rows (demo): **12**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `movement_id` | `bigint` | PK, FK → `inventory.stock_movement`, NN |  | Reference to inventory.stock_movement. |
| `movement_occurred_at` | `timestamp with time zone` | PK, FK → `inventory.stock_movement`, NN |  | Reference to inventory.stock_movement. |
| `reason` | `character varying(300)` | NN |  |  |
| `detection_method` | `character varying(20)` | NN | `'manual'::character varying` |  |
| `flagged_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `flagged_at` | `timestamp with time zone` | NN | `now()` | Time of the flagged event. |

**Data quality expectations / integrity rules**

- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202401(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey1`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202402(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey10`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202411(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey11`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202412(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey12`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202501(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey13`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202502(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey14`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202503(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey15`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202504(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey16`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202505(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey17`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202506(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey18`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202507(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey19`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202508(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey2`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202403(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey20`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202509(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey21`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202510(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey22`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202511(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey23`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202512(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey24`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202601(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey25`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202602(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey26`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202603(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey27`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202604(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey28`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202605(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey29`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202606(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey3`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202404(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey30`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202607(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey31`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202608(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey32`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202609(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey33`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202610(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey34`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202611(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey35`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202612(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey36`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202701(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey37`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202702(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey38`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202703(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey39`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202704(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey4`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202405(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey40`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202705(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey41`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202706(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey42`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202707(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey43`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202708(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey44`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202709(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey45`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202710(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey46`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202711(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey47`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202712(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey48`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202801(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey49`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202802(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey5`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202406(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey50`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202803(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey51`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202804(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey52`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202805(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey53`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202806(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey54`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202807(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey55`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202808(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey56`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202809(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey57`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202810(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey58`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202811(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey59`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202812(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey6`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202407(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey60`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_default(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey7`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202408(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey8`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202409(id, occurred_at) ON DELETE CASCADE`
- Foreign key `demand_exception_movement_id_movement_occurred_at_fkey9`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement_202410(id, occurred_at) ON DELETE CASCADE`
- Foreign key `fk_demand_exception_movement`: `FOREIGN KEY (movement_id, movement_occurred_at) REFERENCES inventory.stock_movement(id, occurred_at) ON DELETE CASCADE`
- Primary key `pk_demand_exception`: `PRIMARY KEY (movement_id, movement_occurred_at)`
- Check `ck_demand_exception_method`: `CHECK (((detection_method)::text = ANY ((ARRAY['manual'::character varying, 'auto_3sigma'::character varying])::text[])))`
- Check `ck_demand_exception_reason`: `CHECK ((length(btrim((reason)::text)) >= 5))`

**Indexes**

- `ix_demand_exception_flagged_by` — `btree (flagged_by)`
- `pk_demand_exception` — `btree (movement_id, movement_occurred_at)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_demand_exception_demand_week: inventory.trg_demand_exception_demand_week`, `trg_demand_exception_validate: inventory.trg_demand_exception_validate`

### `inventory.demand_key_publication` (table)

Publication state of the catalogue's demand keys (ADR 0034): one row, dirty since an analogue link changed; published as PartDemandKeysChanged with the next revision by inventory.demand-publish.

Rows (demo): **1**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN |  | Always 1: the catalogue has one set of demand keys. |
| `revision` | `bigint` | NN | `0` | Revision of the last published set; the copy applies only a newer one. |
| `dirty_since` | `timestamp with time zone` |  |  | Since when the keys have changes not yet published; NULL = published. |
| `published_at` | `timestamp with time zone` |  |  | Time of the last publication. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_key_publication`: `PRIMARY KEY (id)`
- Check `ck_demand_key_publication_revision`: `CHECK ((revision >= 0))`
- Check `ck_demand_key_publication_single`: `CHECK ((id = 1))`

**Indexes**

- `pk_demand_key_publication` — `btree (id)`

### `inventory.demand_week_publication` (table)

Publication state of each hub x ISO week of demand (ADR 0034): dirty since a demand movement, an exception flag or a planned-kit share changed it; published as DemandWeekChanged with the next revision by inventory.demand-publish.

Rows (demo): **749**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Hub of the week's demand. |
| `week_start` | `date` | PK, NN |  | Monday of the ISO week (Europe/Vilnius). |
| `revision` | `bigint` | NN | `0` | Revision of the last published state; the copy applies only a newer one. |
| `dirty_since` | `timestamp with time zone` |  |  | Since when the week has changes not yet published; NULL = published. |
| `published_at` | `timestamp with time zone` |  |  | Time of the last publication. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_week_publication`: `PRIMARY KEY (warehouse_id, week_start)`
- Check `ck_demand_week_publication_monday`: `CHECK ((EXTRACT(isodow FROM week_start) = (1)::numeric))`
- Check `ck_demand_week_publication_revision`: `CHECK ((revision >= 0))`

**Indexes**

- `ix_demand_week_publication_dirty` — `btree (dirty_since) WHERE (dirty_since IS NOT NULL)`
- `pk_demand_week_publication` — `btree (warehouse_id, week_start)`

### `inventory.employee_snapshot` (table)

Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by inventory.apply_employees. Holds a display name (personal data, anonymised with the employee).

Rows (demo): **21**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `employee_id` | `uuid` | PK, NN |  | Identity employee id (iam.employee.id); no cross-module FK. |
| `code` | `character varying(20)` | NN |  | Employee number. |
| `display_name` | `character varying(200)` | NN |  | Display name; 'Anonymised Employee' after a GDPR erasure. |
| `is_active` | `boolean` | NN |  | FALSE = left or anonymised; no new assignments. |
| `account_id` | `uuid` |  |  | The employee's account (iam.app_user.id), if any: the actor id of the audit trail. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_employee_snapshot`: `PRIMARY KEY (employee_id)`

**Indexes**

- `ix_employee_snapshot_account` — `btree (account_id) WHERE (account_id IS NOT NULL)`
- `pk_employee_snapshot` — `btree (employee_id)`

### `inventory.expected_receipt` (table)

Open lines of released purchase orders by hub and part (X13). Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.

Rows (demo): **5**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `purchase_order_line_id` | `bigint` | PK, NN |  | procurement.purchase_order_line.id; no cross-module FK. |
| `purchase_order_id` | `bigint` | FK → `inventory.expected_receipt_order`, NN |  | The order, inventory.expected_receipt_order. |
| `warehouse_id` | `smallint` | FK → `inventory.warehouse`, NN |  | The receiving hub. |
| `part_id` | `bigint` | FK → `catalog.part`, NN |  | catalog.part.id. |
| `open_qty` | `numeric(12,3)` | NN |  | Ordered minus received, still to arrive. |
| `expected_arrival_date` | `date` |  |  | Expected arrival of the order. |

**Data quality expectations / integrity rules**

- Foreign key `fk_expected_receipt_order`: `FOREIGN KEY (purchase_order_id) REFERENCES inventory.expected_receipt_order(purchase_order_id) ON DELETE CASCADE`
- Foreign key `fk_expected_receipt_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id) ON DELETE RESTRICT`
- Foreign key `fk_expected_receipt_warehouse`: `FOREIGN KEY (warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE RESTRICT`
- Primary key `pk_expected_receipt`: `PRIMARY KEY (purchase_order_line_id)`
- Check `ck_expected_receipt_qty`: `CHECK ((open_qty > (0)::numeric))`

**Indexes**

- `ix_expected_receipt_hub_part` — `btree (warehouse_id, part_id)`
- `ix_expected_receipt_order` — `btree (purchase_order_id)`
- `pk_expected_receipt` — `btree (purchase_order_line_id)`

### `inventory.expected_receipt_order` (table)

Read-only record of the purchase orders Inventory follows, fed by Procurement's events; the newest revision wins. Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.

Rows (demo): **2**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `purchase_order_id` | `bigint` | PK, NN |  | procurement.purchase_order.id; no cross-module FK. |
| `number` | `character varying(20)` | NN |  | The order number, PO-YYYY-NNNNNN. |
| `supplier_id` | `integer` |  |  | procurement.supplier.id of a released order; no cross-module FK. |
| `warehouse_id` | `smallint` |  |  | The receiving hub of a released order. |
| `expected_arrival_date` | `date` |  |  | Expected arrival of a released order. |
| `is_open` | `boolean` | NN |  | TRUE = released and its receipts expected; FALSE = returned to draft or cancelled (a tombstone). |
| `revision` | `integer` | NN |  | procurement.purchase_order.revision of the newest event handled; older events are ignored (14.14 item 5). |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |
| `refused_reason` | `character varying(300)` |  |  | Why the release was refused (an archived hub), in the API's words; the order is parked, listed in inventory.v_refused_expected_receipt and monitored (ADR 0029 amendment 4). |

**Data quality expectations / integrity rules**

- Primary key `pk_expected_receipt_order`: `PRIMARY KEY (purchase_order_id)`
- Check `ck_expected_receipt_order_open`: `CHECK (((NOT is_open) OR ((warehouse_id IS NOT NULL) AND (supplier_id IS NOT NULL) AND (refused_reason IS NULL))))`

**Indexes**

- `pk_expected_receipt_order` — `btree (purchase_order_id)`

### `inventory.fleet_hub_reference` (table)

Read-only projection of the Fleet records that hold a hub, fed by HubReferencesChanged. Written only by inventory.apply_fleet_hub_references.

Rows (demo): **1,355**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `record_kind` | `character varying(20)` | PK, NN |  | service_order or machine. |
| `record_id` | `bigint` | PK, NN |  | Fleet record id (fleet.service_order.id or fleet.machine.id); no cross-module FK. |
| `warehouse_id` | `smallint` | NN |  | The hub the record holds: the order's hub or the machine's home hub. |
| `is_open` | `boolean` | NN |  | TRUE = an open service order (draft, parts reserved, in progress) or an active machine. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_fleet_hub_reference`: `PRIMARY KEY (record_kind, record_id)`
- Check `ck_fleet_hub_reference_kind`: `CHECK (((record_kind)::text = ANY ((ARRAY['service_order'::character varying, 'machine'::character varying])::text[])))`

**Indexes**

- `ix_fleet_hub_reference_open` — `btree (warehouse_id) WHERE is_open`
- `pk_fleet_hub_reference` — `btree (record_kind, record_id)`

### `inventory.goods_receipt_posting` (table)

One row per goods-receipt line posted into stock; its key makes a second RECEIPT_PO for the line impossible (ADR 0031). Written only by inventory.post_goods_receipt.

Rows (demo): **4**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `goods_receipt_line_id` | `bigint` | PK, NN |  | procurement.goods_receipt_line.id; no cross-module FK. |
| `goods_receipt_id` | `bigint` | NN |  | procurement.goods_receipt.id; no cross-module FK. |
| `receipt_number` | `character varying(20)` | NN |  | GR-YYYY-NNNNNN, the movement's document reference. |
| `purchase_order_line_id` | `bigint` | NN |  | procurement.purchase_order_line.id, the movement's lineage. |
| `warehouse_id` | `smallint` | FK → `inventory.warehouse`, NN |  | The receiving hub. |
| `part_id` | `bigint` | FK → `catalog.part`, NN |  | The part received. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity received and moved into stock. |
| `unit_cost` | `numeric(12,2)` | NN |  | The purchase price, the movement's cost. |
| `movement_occurred_at` | `timestamp with time zone` | NN |  | occurred_at of the RECEIPT_PO movement (the ledger's partition key). |
| `posted_at` | `timestamp with time zone` | NN | `now()` | When Inventory posted the line. |

**Data quality expectations / integrity rules**

- Foreign key `fk_goods_receipt_posting_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id) ON DELETE RESTRICT`
- Foreign key `fk_goods_receipt_posting_warehouse`: `FOREIGN KEY (warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE RESTRICT`
- Primary key `pk_goods_receipt_posting`: `PRIMARY KEY (goods_receipt_line_id)`
- Check `ck_goods_receipt_posting_qty`: `CHECK ((quantity > (0)::numeric))`

**Indexes**

- `ix_goods_receipt_posting_receipt` — `btree (goods_receipt_id)`
- `pk_goods_receipt_posting` — `btree (goods_receipt_line_id)`

### `inventory.inbox_message` (table)

Integration events already handled by a consumer of this module (idempotent receiver, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `message_id` | `uuid` | PK, NN |  | Id of the handled event. |
| `consumer` | `character varying(300)` | PK, NN |  | Handler that consumed the event. |
| `processed_at` | `timestamp with time zone` | NN | `now()` | Time the event was handled. |

**Data quality expectations / integrity rules**

- Primary key `pk_inbox_message`: `PRIMARY KEY (message_id, consumer)`

**Indexes**

- `pk_inbox_message` — `btree (message_id, consumer)`

### `inventory.outbox_message` (table)

Integration events of this module waiting for delivery (transactional outbox, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN |  | Event id; receivers deduplicate by it. |
| `occurred_at` | `timestamp with time zone` | NN |  | Time the event occurred. |
| `type` | `character varying(300)` | NN |  | CLR type of the event (Namespace.Type, Assembly). |
| `payload` | `jsonb` | NN |  | Event serialized as a JSON object. |
| `processed_at` | `timestamp with time zone` |  |  | Time the event was delivered to every consumer; NULL = pending. |
| `attempts` | `integer` | NN | `0` | Failed delivery attempts so far. |
| `error` | `character varying(2000)` |  |  | Last delivery error, if any. |
| `exhausted_at` | `timestamp with time zone` |  |  | Time the event ran out of delivery attempts and was parked for an operator; NULL = still being delivered. |
| `next_attempt_at` | `timestamp with time zone` |  |  | Earliest time of the next delivery attempt after a failure (exponential back-off); NULL = now. |
| `trace_parent` | `character varying(64)` |  |  | W3C traceparent of the request that raised the event; the publish span links to it. NULL outside a trace. |

**Data quality expectations / integrity rules**

- Primary key `pk_outbox_message`: `PRIMARY KEY (id)`
- Check `ck_outbox_message_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_outbox_message_payload`: `CHECK ((jsonb_typeof(payload) = 'object'::text))`

**Indexes**

- `ix_outbox_message_exhausted` — `btree (exhausted_at) WHERE ((exhausted_at IS NOT NULL) AND (processed_at IS NULL))`
- `ix_outbox_message_pending` — `btree (occurred_at) WHERE ((processed_at IS NULL) AND (exhausted_at IS NULL))`
- `pk_outbox_message` — `btree (id)`

### `inventory.route_publication` (table)

Warehouses whose routes changed (ADR 0034): dirty since a route of the warehouse was written; published with the warehouse as WarehouseCatalogChanged by inventory.demand-publish.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Origin warehouse of the changed routes. |
| `dirty_since` | `timestamp with time zone` |  |  | Since when the routes have changes not yet published; NULL = published. |
| `published_at` | `timestamp with time zone` |  |  | Time of the last publication. |

**Data quality expectations / integrity rules**

- Primary key `pk_route_publication`: `PRIMARY KEY (warehouse_id)`

**Indexes**

- `pk_route_publication` — `btree (warehouse_id)`

### `inventory.service_line_plan` (table)

Part of a service order line that the maintenance plan's kit prescribes (ADR 0034 amendment), from ServiceOrderCompleted; that part of the line's ISSUE_SERVICE is a planned kit, the rest repair demand.

Rows (demo): **1,528**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `service_order_line_id` | `bigint` | PK, NN |  | Fleet service order line; no cross-module FK. |
| `planned_qty` | `numeric(12,3)` | NN |  | Quantity of the line the plan's kit prescribes; 0 for a repair or a part added beyond the kit. |
| `recorded_at` | `timestamp with time zone` | NN | `now()` | Time the share was recorded. |

**Data quality expectations / integrity rules**

- Primary key `pk_service_line_plan`: `PRIMARY KEY (service_order_line_id)`
- Check `ck_service_line_plan_qty`: `CHECK ((planned_qty >= (0)::numeric))`

**Indexes**

- `pk_service_line_plan` — `btree (service_order_line_id)`

**Triggers:** `trg_service_line_plan_demand_week: inventory.trg_service_line_plan_demand_week`

### `inventory.stock_balance` (table)

Current stock per warehouse and part. Controlled redundancy: = SUM of the ledger, kept in sync by triggers for O(1) reads (NFR01).

Rows (demo): **7,054**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, FK → `inventory.warehouse_part`, NN |  | Reference to inventory.warehouse_part. |
| `part_id` | `bigint` | PK, FK → `inventory.warehouse_part`, NN |  | Reference to inventory.warehouse_part. |
| `on_hand_qty` | `numeric(12,3)` | NN | `0` | Physical quantity in the warehouse (SUM of ledger movements); never negative. |
| `reserved_qty` | `numeric(12,3)` | NN | `0` | Quantity held by active (soft/firm) reservations; never above on_hand_qty. |
| `available_qty` | `numeric(12,3)` | GEN | `(on_hand_qty - reserved_qty)` | Generated column: on_hand - reserved (never stored inconsistently). |
| `last_movement_at` | `timestamp with time zone` |  |  | Time of the latest physical movement (US04 "last updated"). |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Foreign key `fk_stock_balance_warehouse_part`: `FOREIGN KEY (warehouse_id, part_id) REFERENCES inventory.warehouse_part(warehouse_id, part_id) ON DELETE RESTRICT`
- Primary key `pk_stock_balance`: `PRIMARY KEY (warehouse_id, part_id)`
- Check `ck_stock_balance_on_hand_non_negative`: `CHECK ((on_hand_qty >= (0)::numeric))`
- Check `ck_stock_balance_reserved_le_on_hand`: `CHECK ((reserved_qty <= on_hand_qty))`
- Check `ck_stock_balance_reserved_non_negative`: `CHECK ((reserved_qty >= (0)::numeric))`

**Indexes**

- `ix_stock_balance_part` — `btree (part_id)`
- `pk_stock_balance` — `btree (warehouse_id, part_id)`

### `inventory.stock_movement` (partitioned table)

Append-only stock ledger (single source of truth for stock and demand history). Partitioned by month; corrections only via compensating movements.

Rows (demo): **217,471** · Partitioning: `RANGE (occurred_at)`, 61 partitions

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `occurred_at` | `timestamp with time zone` | PK, NN |  | Business time of the movement; partition key (monthly ranges). |
| `warehouse_id` | `smallint` | FK → `inventory.warehouse`, NN |  | Reference to inventory.warehouse. |
| `part_id` | `bigint` | FK → `catalog.part`, NN |  | Reference to catalog.part. |
| `movement_type_code` | `character varying(20)` | FK → `ref.movement_type`, NN |  | Type of movement; defines the sign (+/-/0) and whether it is demand. |
| `quantity` | `numeric(12,3)` | NN |  | Always positive; direction comes from ref.movement_type.balance_sign. |
| `unit_cost` | `numeric(12,2)` |  |  | Valuation cost per unit at the time of the movement (EUR). |
| `service_order_line_id` | `bigint` |  |  | Reference to fleet.service_order_line. |
| `transfer_order_line_id` | `bigint` | FK → `inventory.transfer_order_line` |  | Reference to inventory.transfer_order_line. |
| `purchase_order_line_id` | `bigint` |  |  | Reference to procurement.purchase_order_line. |
| `import_batch_id` | `bigint` | FK → `raw.import_batch` |  | Reference to raw.import_batch. |
| `external_doc_ref` | `character varying(40)` |  |  | Document number in an external system (POS receipt, ERP document). |
| `note` | `character varying(300)` |  |  |  |
| `created_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `adjustment_reason_id` | `smallint` | FK → `inventory.adjustment_reason` |  | Why the stock was corrected (inventory.adjustment_reason); required for new ADJUSTMENT_IN/OUT, empty on older ones. |

**Data quality expectations / integrity rules**

- Foreign key `fk_stock_movement_adjustment_reason`: `FOREIGN KEY (adjustment_reason_id) REFERENCES inventory.adjustment_reason(id)`
- Foreign key `fk_stock_movement_import_batch`: `FOREIGN KEY (import_batch_id) REFERENCES raw.import_batch(id)`
- Foreign key `fk_stock_movement_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id)`
- Foreign key `fk_stock_movement_transfer_line`: `FOREIGN KEY (transfer_order_line_id) REFERENCES inventory.transfer_order_line(id)`
- Foreign key `fk_stock_movement_type`: `FOREIGN KEY (movement_type_code) REFERENCES ref.movement_type(code)`
- Foreign key `fk_stock_movement_warehouse`: `FOREIGN KEY (warehouse_id) REFERENCES inventory.warehouse(id)`
- Primary key `pk_stock_movement`: `PRIMARY KEY (id, occurred_at)`
- Check `ck_stock_movement_quantity`: `CHECK ((quantity > (0)::numeric))`
- Check `ck_stock_movement_single_document`: `CHECK ((num_nonnulls(service_order_line_id, transfer_order_line_id, purchase_order_line_id, import_batch_id) <= 1))`
- Check `ck_stock_movement_source_document`: `CHECK ( CASE movement_type_code     WHEN 'RECEIPT_PO'::text THEN (purchase_order_line_id IS NOT NULL)     WHEN 'TRANSFER_OUT'::text THEN (transfer_order_line_id IS NOT NULL)     WHEN 'TRANSFER_IN'::text THEN (transfer_order_line_id IS NOT NULL)     WHEN 'ISSUE_SERVICE'::text THEN (service_order_line_id IS NOT NULL)     WHEN 'ISSUE_SALE'::text THEN (external_doc_ref IS NOT NULL)     WHEN 'HISTORICAL_DEMAND'::text THEN (import_batch_id IS NOT NULL)     WHEN 'ADJUSTMENT_IN'::text THEN ((note IS NOT NULL) OR (adjustment_reason_id IS NOT NULL))     WHEN 'ADJUSTMENT_OUT'::text THEN ((note IS NOT NULL) OR (adjustment_reason_id IS NOT NULL))     ELSE true END)`
- Check `ck_stock_movement_unit_cost`: `CHECK (((unit_cost IS NULL) OR (unit_cost >= (0)::numeric)))`

**Indexes**

- `ix_stock_movement_import_batch` — `btree (import_batch_id) WHERE (import_batch_id IS NOT NULL)`
- `ix_stock_movement_occurred_brin` — `brin (occurred_at)`
- `ix_stock_movement_part_wh_time` — `btree (part_id, warehouse_id, occurred_at)`
- `ix_stock_movement_po_line` — `btree (purchase_order_line_id) WHERE (purchase_order_line_id IS NOT NULL)`
- `ix_stock_movement_service_line` — `btree (service_order_line_id) WHERE (service_order_line_id IS NOT NULL)`
- `ix_stock_movement_transfer_line` — `btree (transfer_order_line_id) WHERE (transfer_order_line_id IS NOT NULL)`
- `pk_stock_movement` — `btree (id, occurred_at)`

**Triggers:** `trg_stock_adjustment_references_active: inventory.trg_stock_adjustment_references_active`, `trg_stock_movement_adjustment_reason: inventory.trg_stock_movement_adjustment_reason`, `trg_stock_movement_apply: inventory.trg_stock_movement_apply`, `trg_stock_movement_demand_week: inventory.trg_stock_movement_demand_week`, `trg_stock_movement_immutable: util.trg_forbid_modification`, `trg_stock_movement_write_permission: inventory.trg_stock_movement_write_permission`

### `inventory.stock_reservation` (table)

Stock holds. Active (soft/firm) quantities are summed into stock_balance.reserved_qty by trigger.

Rows (demo): **266**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `warehouse_id` | `smallint` | FK → `inventory.stock_balance`, NN |  | Reference to inventory.stock_balance. |
| `part_id` | `bigint` | FK → `inventory.stock_balance`, NN |  | Reference to inventory.stock_balance. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity in the unit of measure of the part. |
| `status` | `inventory.reservation_status` | NN | `'soft'::inventory.reservation_status` | Workflow status (state machine guarded by trigger). |
| `expires_at` | `timestamp with time zone` |  |  | End of a soft hold (now + 7 days for service kits, UC02). |
| `service_order_line_id` | `bigint` |  |  | Reference to fleet.service_order_line. |
| `transfer_order_line_id` | `bigint` | FK → `inventory.transfer_order_line` |  | Reference to inventory.transfer_order_line. |
| `created_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `closed_at` | `timestamp with time zone` |  |  | Time of the closed event. |

**Data quality expectations / integrity rules**

- Foreign key `fk_stock_reservation_balance`: `FOREIGN KEY (warehouse_id, part_id) REFERENCES inventory.stock_balance(warehouse_id, part_id) ON DELETE RESTRICT`
- Foreign key `fk_stock_reservation_transfer_line`: `FOREIGN KEY (transfer_order_line_id) REFERENCES inventory.transfer_order_line(id) ON DELETE CASCADE`
- Primary key `pk_stock_reservation`: `PRIMARY KEY (id)`
- Check `ck_stock_reservation_closed`: `CHECK (((status = ANY (ARRAY['soft'::inventory.reservation_status, 'firm'::inventory.reservation_status])) = (closed_at IS NULL)))`
- Check `ck_stock_reservation_one_source`: `CHECK ((num_nonnulls(service_order_line_id, transfer_order_line_id) = 1))`
- Check `ck_stock_reservation_quantity`: `CHECK ((quantity > (0)::numeric))`
- Check `ck_stock_reservation_soft_expires`: `CHECK (((status <> 'soft'::inventory.reservation_status) OR (expires_at IS NOT NULL)))`

**Indexes**

- `ix_stock_reservation_active` — `btree (warehouse_id, part_id) WHERE (status = ANY (ARRAY['soft'::inventory.reservation_status, 'firm'::inventory.reservation_status]))`
- `ix_stock_reservation_created_by` — `btree (created_by)`
- `ix_stock_reservation_service_line` — `btree (service_order_line_id) WHERE (service_order_line_id IS NOT NULL)`
- `ix_stock_reservation_soft_expiry` — `btree (expires_at) WHERE (status = 'soft'::inventory.reservation_status)`
- `ix_stock_reservation_transfer_line` — `btree (transfer_order_line_id) WHERE (transfer_order_line_id IS NOT NULL)`
- `pk_stock_reservation` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_stock_reservation_guard: inventory.trg_stock_reservation_guard`, `trg_stock_reservation_sync: inventory.trg_stock_reservation_sync`

### `inventory.transfer_order` (table)

Inter-warehouse transfer order (TR-YYYY-NNNNNN). Status changes only through inventory.approve/dispatch/receive/cancel_transfer().

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `number` | `character varying(20)` | UQ, NN |  | Business document number (assigned by trigger). |
| `from_warehouse_id` | `smallint` | FK → `inventory.warehouse_route`, NN |  | Reference to inventory.warehouse_route. |
| `to_warehouse_id` | `smallint` | FK → `inventory.warehouse_route`, NN |  | Reference to inventory.warehouse_route. |
| `status` | `inventory.transfer_status` | NN | `'proposed'::inventory.transfer_status` | Workflow status (state machine guarded by trigger). |
| `is_urgent` | `boolean` | NN | `false` | Flag: urgent. |
| `requested_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `approved_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `approved_at` | `timestamp with time zone` |  |  | Time of the approved event. |
| `dispatched_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `dispatched_at` | `timestamp with time zone` |  |  | Time of the dispatched event. |
| `received_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `received_at` | `timestamp with time zone` |  |  | Time of the received event. |
| `cancel_reason` | `character varying(300)` |  |  |  |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `recommendation_id` | `bigint` |  |  | The Forecasting recommendation this order fulfils (TransferRequested, #14); no cross-module FK; NULL for a transfer created by hand. |

**Data quality expectations / integrity rules**

- Foreign key `fk_transfer_order_route`: `FOREIGN KEY (from_warehouse_id, to_warehouse_id) REFERENCES inventory.warehouse_route(from_warehouse_id, to_warehouse_id)`
- Primary key `pk_transfer_order`: `PRIMARY KEY (id)`
- Unique `uq_transfer_order_number`: `UNIQUE (number)`
- Check `ck_transfer_order_approved`: `CHECK (((status = ANY (ARRAY['proposed'::inventory.transfer_status, 'cancelled'::inventory.transfer_status])) OR (approved_at IS NOT NULL)))`
- Check `ck_transfer_order_cancel`: `CHECK (((status = 'cancelled'::inventory.transfer_status) = (cancel_reason IS NOT NULL)))`
- Check `ck_transfer_order_dispatched`: `CHECK (((status <> ALL (ARRAY['dispatched'::inventory.transfer_status, 'received'::inventory.transfer_status])) OR (dispatched_at IS NOT NULL)))`
- Check `ck_transfer_order_distinct`: `CHECK ((from_warehouse_id <> to_warehouse_id))`
- Check `ck_transfer_order_number`: `CHECK (((number)::text ~ '^TR-\d{4}-\d{6}$'::text))`
- Check `ck_transfer_order_received`: `CHECK (((status = 'received'::inventory.transfer_status) = (received_at IS NOT NULL)))`
- Check `ck_transfer_order_timeline`: `CHECK (((dispatched_at IS NULL) OR (dispatched_at >= approved_at)))`
- Check `ck_transfer_order_timeline2`: `CHECK (((received_at IS NULL) OR (received_at >= dispatched_at)))`

**Indexes**

- `ix_transfer_order_approved_by` — `btree (approved_by)`
- `ix_transfer_order_dispatched_by` — `btree (dispatched_by)`
- `ix_transfer_order_open` — `btree (status, created_at) WHERE (status = ANY (ARRAY['proposed'::inventory.transfer_status, 'approved'::inventory.transfer_status, 'dispatched'::inventory.transfer_status]))`
- `ix_transfer_order_received_by` — `btree (received_by)`
- `ix_transfer_order_requested_by` — `btree (requested_by)`
- `ix_transfer_order_to_wh` — `btree (to_warehouse_id)`
- `pk_transfer_order` — `btree (id)`
- `uq_transfer_order_number` — `btree (number)`
- `ux_transfer_order_recommendation` — `btree (recommendation_id) WHERE (recommendation_id IS NOT NULL)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_transfer_order_number: util.trg_assign_document_number`, `trg_transfer_order_status_guard: inventory.trg_transfer_order_status_guard`, `trg_transfer_order_updated_at: util.trg_set_updated_at`, `trg_transfer_order_warehouses_active: inventory.trg_transfer_order_warehouses_active`, `trg_transfer_route_not_archived: inventory.trg_transfer_route_not_archived`, `trg_transfer_start_state: inventory.trg_transfer_order_insert_rule`

### `inventory.transfer_order_line` (table)

Parts and quantities of a transfer; proposed_qty keeps the system proposal for KPI-04 (acceptance rate).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `transfer_order_id` | `bigint` | FK → `inventory.transfer_order`, NN |  | Reference to inventory.transfer_order. |
| `part_id` | `bigint` | FK → `catalog.part`, NN |  | Reference to catalog.part. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity in the unit of measure of the part. |
| `proposed_qty` | `numeric(12,3)` |  |  | Quantity proposed by the system; differs from quantity only with override_reason (KPI-04). |
| `override_reason` | `character varying(300)` |  |  | Mandatory justification of a manual change (UC01 A2). |

**Data quality expectations / integrity rules**

- Foreign key `fk_transfer_order_line_order`: `FOREIGN KEY (transfer_order_id) REFERENCES inventory.transfer_order(id) ON DELETE CASCADE`
- Foreign key `fk_transfer_order_line_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id)`
- Primary key `pk_transfer_order_line`: `PRIMARY KEY (id)`
- Unique `uq_transfer_order_line_part`: `UNIQUE (transfer_order_id, part_id)`
- Check `ck_transfer_order_line_override`: `CHECK (((proposed_qty IS NULL) OR (quantity = proposed_qty) OR (override_reason IS NOT NULL)))`
- Check `ck_transfer_order_line_proposed`: `CHECK (((proposed_qty IS NULL) OR (proposed_qty > (0)::numeric)))`
- Check `ck_transfer_order_line_qty`: `CHECK ((quantity > (0)::numeric))`

**Indexes**

- `ix_transfer_order_line_part` — `btree (part_id)`
- `pk_transfer_order_line` — `btree (id)`
- `uq_transfer_order_line_part` — `btree (transfer_order_id, part_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_transfer_line_editable: inventory.trg_transfer_line_editable`, `trg_transfer_line_part_active: inventory.trg_transfer_line_part_active`

### `inventory.v_archived_hub_in_use` (view)

Archived warehouses that still have open Fleet service orders or active machines: the visible trace of the event-lag window (ADR 0029 decision 5); expected to be empty.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` |  |  |  |
| `code` | `character varying(10)` |  |  |  |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `open_service_orders` | `bigint` |  |  |  |
| `active_machines` | `bigint` |  |  |  |

### `inventory.v_in_transit` (view)

Inbound quantity per hub and part: dispatched transfers + expected receipts of released purchase orders (X13).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `in_transit_qty` | `numeric` |  |  |  |
| `transfer_qty` | `numeric` |  |  |  |
| `purchase_qty` | `numeric` |  |  |  |

### `inventory.v_refused_expected_receipt` (view)

Released purchase orders whose expected receipts Inventory refused (an archived hub), parked for an operator: restore the hub, or return the order to draft or cancel it (ADR 0029 amendment 4).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `purchase_order_id` | `bigint` |  |  |  |
| `number` | `character varying(20)` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `warehouse_code` | `character varying(10)` |  |  |  |
| `revision` | `integer` |  |  |  |
| `refused_reason` | `character varying(300)` |  |  |  |
| `refused_at` | `timestamp with time zone` |  |  |  |

### `inventory.v_stock_overview` (view)

US04: on-hand, reserved, available and in-transit stock per part and warehouse with last-updated timestamp.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` |  |  |  |
| `brand_code` | `character varying(10)` |  |  |  |
| `oem_part_number` | `character varying(40)` |  |  |  |
| `description` | `character varying(300)` |  |  |  |
| `category_code` | `character varying(30)` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `warehouse_code` | `character varying(10)` |  |  |  |
| `warehouse_name` | `character varying(120)` |  |  |  |
| `bin_location` | `character varying(20)` |  |  |  |
| `on_hand_qty` | `numeric` |  |  |  |
| `reserved_qty` | `numeric` |  |  |  |
| `available_qty` | `numeric` |  |  |  |
| `in_transit_qty` | `numeric` |  |  |  |
| `safety_stock_qty` | `numeric(12,3)` |  |  |  |
| `below_safety_stock` | `boolean` |  |  |  |
| `stock_value_eur` | `numeric` |  |  |  |
| `last_movement_at` | `timestamp with time zone` |  |  |  |
| `balance_updated_at` | `timestamp with time zone` |  |  |  |

### `inventory.warehouse` (table)

Regional branch warehouses (Vilnius central hub, Kaunas, Klaipėda, Šiauliai, Panevėžys, Marijampolė, Utena).

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(10)` | NN |  | Business key, e.g. KLP; fixed for everyone after creation (no UPDATE grant on the column). |
| `name` | `character varying(120)` | NN |  | Display name. |
| `city` | `character varying(80)` | NN |  |  |
| `address` | `character varying(200)` |  |  |  |
| `is_central_hub` | `boolean` | NN | `false` | Flag: central hub. |
| `latitude` | `numeric(8,5)` |  |  |  |
| `longitude` | `numeric(8,5)` |  |  |  |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_warehouse`: `PRIMARY KEY (id)`
- Check `ck_warehouse_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_warehouse_code`: `CHECK (((code)::text ~ '^[A-Z]{3,10}$'::text))`
- Check `ck_warehouse_lat`: `CHECK (((latitude >= ('-90'::integer)::numeric) AND (latitude <= (90)::numeric)))`
- Check `ck_warehouse_lon`: `CHECK (((longitude >= ('-180'::integer)::numeric) AND (longitude <= (180)::numeric)))`

**Indexes**

- `ix_warehouse_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_warehouse_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_warehouse` — `btree (id)`
- `uq_warehouse_code` — `btree (code)`
- `uq_warehouse_single_central_hub` — `btree (is_central_hub) WHERE is_central_hub`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_warehouse_catalogue_guard: inventory.trg_warehouse_catalogue_guard`, `trg_warehouse_updated_at: util.trg_set_updated_at`

### `inventory.warehouse_part` (table)

Stocking policy of a part in a warehouse: shelf location, safety stock, maximum.

Rows (demo): **7,602**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, FK → `inventory.warehouse`, NN |  | Reference to inventory.warehouse. |
| `part_id` | `bigint` | PK, FK → `catalog.part`, NN |  | Reference to catalog.part. |
| `bin_location` | `character varying(20)` |  |  |  |
| `safety_stock_qty` | `numeric(12,3)` | NN | `0` | Local safety buffer; a donor hub may only give away stock above it (US10). |
| `max_stock_qty` | `numeric(12,3)` |  |  |  |
| `is_stocked` | `boolean` | NN | `true` | Flag: stocked. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `levels_set_by` | `uuid` |  |  | Account (iam.app_user) that saved the levels: marked "set by planner", so the planner's safety stock wins over the computed one (STAGE_8_PLAN 14.2); NULL after "Revert to computed". Stamped by trg_warehouse_part_levels. |
| `levels_set_at` | `timestamp with time zone` |  |  | When the levels were set by the planner (stamped by trg_warehouse_part_levels). |

**Data quality expectations / integrity rules**

- Foreign key `fk_warehouse_part_part`: `FOREIGN KEY (part_id) REFERENCES catalog.part(id) ON DELETE RESTRICT`
- Foreign key `fk_warehouse_part_warehouse`: `FOREIGN KEY (warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE RESTRICT`
- Primary key `pk_warehouse_part`: `PRIMARY KEY (warehouse_id, part_id)`
- Check `ck_warehouse_part_bin`: `CHECK (((bin_location IS NULL) OR ((bin_location)::text ~ '^[A-Z0-9-]{2,20}$'::text)))`
- Check `ck_warehouse_part_levels_set`: `CHECK (((levels_set_by IS NULL) = (levels_set_at IS NULL)))`
- Check `ck_warehouse_part_max`: `CHECK (((max_stock_qty IS NULL) OR (max_stock_qty >= safety_stock_qty)))`
- Check `ck_warehouse_part_safety`: `CHECK ((safety_stock_qty >= (0)::numeric))`

**Indexes**

- `ix_warehouse_part_part` — `btree (part_id)`
- `pk_warehouse_part` — `btree (warehouse_id, part_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_warehouse_part_levels: inventory.trg_warehouse_part_levels`, `trg_warehouse_part_updated_at: util.trg_set_updated_at`

### `inventory.warehouse_responsible` (table)

Responsible employees of a warehouse with their assignment role (ADR 0026); the employee is an id of the Identity module.

Rows (demo): **9**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `warehouse_id` | `smallint` | FK → `inventory.warehouse`, NN |  |  |
| `employee_id` | `uuid` | NN |  | Employee (iam.employee); no FK across modules. |
| `assignment_role` | `character varying(30)` | FK → `ref.assignment_role`, NN |  | ref.assignment_role.code for this record kind. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who assigned it. |
| `record_kind` | `character varying(20)` | FK → `ref.assignment_role` | `'warehouse'::character varying` | Always the record kind of this table; part of the FK to ref.assignment_role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_warehouse_responsible_role`: `FOREIGN KEY (record_kind, assignment_role) REFERENCES ref.assignment_role(record_kind, code) ON DELETE RESTRICT`
- Foreign key `fk_warehouse_responsible_warehouse`: `FOREIGN KEY (warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE RESTRICT`
- Primary key `pk_warehouse_responsible`: `PRIMARY KEY (id)`
- Check `ck_warehouse_responsible_kind`: `CHECK (((record_kind)::text = 'warehouse'::text))`

**Indexes**

- `ix_warehouse_responsible_employee` — `btree (employee_id)`
- `pk_warehouse_responsible` — `btree (id)`
- `uq_warehouse_responsible` — `btree (warehouse_id, employee_id, assignment_role)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_no_self_grant: inventory.trg_no_self_grant`, `trg_require_permission: inventory.trg_require_assignment_permission`

### `inventory.warehouse_route` (table)

Fixed inter-depot transport matrix (M:N warehouse-warehouse): distance, transit time, cost. Used by the rebalancing engine (US10).

Rows (demo): **42**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `from_warehouse_id` | `smallint` | PK, FK → `inventory.warehouse`, NN |  | Reference to inventory.warehouse. |
| `to_warehouse_id` | `smallint` | PK, FK → `inventory.warehouse`, NN |  | Reference to inventory.warehouse. |
| `distance_km` | `numeric(6,1)` | NN |  |  |
| `transit_hours` | `numeric(5,1)` | NN |  | Planned inter-depot transport time incl. consolidation. |
| `transport_cost_eur` | `numeric(10,2)` | NN |  | Cost of one inter-depot shipment (EUR). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the route (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on transfers and history, no new transfers (SS500). |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_warehouse_route_from`: `FOREIGN KEY (from_warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE CASCADE`
- Foreign key `fk_warehouse_route_to`: `FOREIGN KEY (to_warehouse_id) REFERENCES inventory.warehouse(id) ON DELETE CASCADE`
- Primary key `pk_warehouse_route`: `PRIMARY KEY (from_warehouse_id, to_warehouse_id)`
- Check `ck_warehouse_route_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_warehouse_route_cost`: `CHECK ((transport_cost_eur >= (0)::numeric))`
- Check `ck_warehouse_route_distance`: `CHECK ((distance_km > (0)::numeric))`
- Check `ck_warehouse_route_distinct`: `CHECK ((from_warehouse_id <> to_warehouse_id))`
- Check `ck_warehouse_route_transit`: `CHECK (((transit_hours > (0)::numeric) AND (transit_hours <= (240)::numeric)))`

**Indexes**

- `ix_warehouse_route_to` — `btree (to_warehouse_id)`
- `pk_warehouse_route` — `btree (from_warehouse_id, to_warehouse_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_warehouse_route_guard: inventory.trg_warehouse_route_guard`, `trg_warehouse_route_publication: inventory.trg_warehouse_route_publication`, `trg_warehouse_route_updated_at: util.trg_set_updated_at`

## 6. Schema `fleet` — Fleet

### `fleet.__ef_migrations_history` (table)

Rows (demo): **27**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `fleet.brand_snapshot` (table)

Read-only copy of the Inventory brands, fed by BrandCatalogChanged. Written only by fleet.apply_brands.

Rows (demo): **8**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `brand_id` | `smallint` | PK, NN |  | Inventory brand id (catalog.brand.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Brand code, e.g. CLAAS. |
| `name` | `character varying(80)` | NN |  | Brand name. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in the catalogue. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_brand_snapshot`: `PRIMARY KEY (brand_id)`

**Indexes**

- `pk_brand_snapshot` — `btree (brand_id)`

### `fleet.customer` (table)

Machine owner: a farm company or a private farmer. The name is personal data (masked without Fleet.Customer.ViewPersonalData, never audited or published, erased by fleet.anonymise_customer); the ERP id is stored only as an HMAC.

Rows (demo): **250**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `customer_code` | `character varying(12)` | UQ, NN |  | Pseudonymous business key, e.g. CUST-000007; never changes after creation. |
| `erp_ref_hash` | `bytea` | UQ |  | HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id. Erased by anonymisation. |
| `region_warehouse_id` | `smallint` | NN |  | Reference to inventory.warehouse. |
| `farm_size_ha` | `numeric(8,1)` |  |  |  |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `anonymised_at` | `timestamp with time zone` |  |  | When fleet.anonymise_customer erased the personal data; an anonymised customer is never changed again (SS503). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |
| `kind` | `character varying(10)` | NN | `'company'::character varying` | company or individual (a private farmer). |
| `name` | `character varying(200)` | NN |  | Name of the farm or the farmer: personal data. Masked without Fleet.Customer.ViewPersonalData, left out of the audit trail; 'Anonymised Customer' after anonymisation. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Primary key `pk_customer`: `PRIMARY KEY (id)`
- Unique `uq_customer_code`: `UNIQUE (customer_code)`
- Unique `uq_customer_erp_ref_hash`: `UNIQUE (erp_ref_hash)`
- Check `ck_customer_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_customer_code`: `CHECK (((customer_code)::text ~ '^CUST-\d{6}$'::text))`
- Check `ck_customer_erp_ref_hash`: `CHECK (((erp_ref_hash IS NULL) OR (length(erp_ref_hash) = 32)))`
- Check `ck_customer_farm_size`: `CHECK (((farm_size_ha IS NULL) OR (farm_size_ha > (0)::numeric)))`
- Check `ck_customer_kind`: `CHECK (((kind)::text = ANY (ARRAY['company'::text, 'individual'::text])))`
- Check `ck_customer_name`: `CHECK ((length(btrim((name)::text)) >= 1))`

**Indexes**

- `ix_customer_code_trgm` — `gin (customer_code gin_trgm_ops)`
- `ix_customer_name_trgm` — `gin (name gin_trgm_ops)`
- `ix_customer_region_warehouse` — `btree (region_warehouse_id)`
- `pk_customer` — `btree (id)`
- `uq_customer_code` — `btree (customer_code)`
- `uq_customer_erp_ref_hash` — `btree (erp_ref_hash)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_customer_catalogue_guard: fleet.trg_customer_catalogue_guard`, `trg_customer_personal_data: fleet.trg_customer_personal_data`, `trg_customer_region_hub_not_archived: fleet.trg_customer_region_hub_not_archived`, `trg_customer_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `fleet.employee_snapshot` (table)

Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by fleet.apply_employees. Holds a display name (personal data, anonymised with the employee).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `employee_id` | `uuid` | PK, NN |  | Identity employee id (iam.employee.id); no cross-module FK. |
| `code` | `character varying(20)` | NN |  | Employee number. |
| `display_name` | `character varying(200)` | NN |  | Display name; 'Anonymised Employee' after a GDPR erasure. |
| `is_active` | `boolean` | NN |  | FALSE = left or anonymised. |
| `account_id` | `uuid` |  |  | The employee's account (iam.app_user.id), if any: the actor id of the audit trail. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_employee_snapshot`: `PRIMARY KEY (employee_id)`

**Indexes**

- `ix_employee_snapshot_account` — `btree (account_id) WHERE (account_id IS NOT NULL)`
- `pk_employee_snapshot` — `btree (employee_id)`

### `fleet.engine_hours_reading` (table)

Odometer history (US05). Monotonic and physically plausible readings are enforced by trigger.

Rows (demo): **2,114**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `machine_id` | `bigint` | FK → `fleet.machine`, NN |  | Reference to fleet.machine. |
| `reading_hours` | `numeric(8,1)` | NN |  | Odometer value; must not decrease and must be physically plausible. |
| `read_at` | `timestamp with time zone` | NN |  | Time the reading was taken in the field (may be earlier than created_at for offline entry). |
| `source` | `fleet.reading_source` | NN | `'manual'::fleet.reading_source` |  |
| `recorded_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |

**Data quality expectations / integrity rules**

- Foreign key `fk_engine_hours_reading_machine`: `FOREIGN KEY (machine_id) REFERENCES fleet.machine(id) ON DELETE CASCADE`
- Primary key `pk_engine_hours_reading`: `PRIMARY KEY (id)`
- Unique `uq_engine_hours_reading_machine_time`: `UNIQUE (machine_id, read_at)`
- Check `ck_engine_hours_reading_hours`: `CHECK (((reading_hours >= (0)::numeric) AND (reading_hours <= (100000)::numeric)))`
- Check `ck_engine_hours_reading_not_future`: `CHECK ((read_at <= (created_at + '00:05:00'::interval)))`

**Indexes**

- `ix_engine_hours_reading_user` — `btree (recorded_by)`
- `pk_engine_hours_reading` — `btree (id)`
- `uq_engine_hours_reading_machine_time` — `btree (machine_id, read_at)`

**Triggers:** `trg_engine_hours_apply: fleet.trg_engine_hours_apply`, `trg_engine_hours_immutable: util.trg_forbid_modification`, `trg_engine_hours_validate: fleet.trg_engine_hours_validate`

### `fleet.inbox_message` (table)

Integration events already handled by a consumer of this module (idempotent receiver, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `message_id` | `uuid` | PK, NN |  | Id of the handled event. |
| `consumer` | `character varying(300)` | PK, NN |  | Handler that consumed the event. |
| `processed_at` | `timestamp with time zone` | NN | `now()` | Time the event was handled. |

**Data quality expectations / integrity rules**

- Primary key `pk_inbox_message`: `PRIMARY KEY (message_id, consumer)`

**Indexes**

- `pk_inbox_message` — `btree (message_id, consumer)`

### `fleet.machine` (table)

Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger; archived = decommissioned.

Rows (demo): **517**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `vin` | `character varying(20)` | UQ, NN |  | Vehicle / product identification number (unique). |
| `model_id` | `integer` | FK → `fleet.machine_model`, NN |  | Reference to fleet.machine_model. |
| `customer_id` | `bigint` | FK → `fleet.customer`, NN |  | Reference to fleet.customer. |
| `operating_condition_id` | `smallint` | FK → `ref.operating_condition`, NN |  | Operating condition that shortens OEM intervals (F5). |
| `home_warehouse_id` | `smallint` | NN |  | Nearest depot where service kits are reserved. |
| `manufacture_year` | `smallint` | NN |  |  |
| `current_engine_hours` | `numeric(8,1)` | NN | `0` | Latest odometer value; maintained by the reading trigger. |
| `engine_hours_read_at` | `timestamp with time zone` |  |  | Time of the engine hours read event. |
| `status` | `fleet.machine_status` | NN | `'active'::fleet.machine_status` | active, inactive (idle, e.g. out of season) or decommissioned (= archived). |
| `commissioned_on` | `date` |  |  |  |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `fleet_label` | `character varying(40)` |  |  | The customer's own name for the machine, e.g. Combine #2; unique per customer when set; shown instead of the name. |
| `is_archived` | `boolean` | NN | `false` | Archived = decommissioned (ck_machine_archived_decommissioned). |
| `name` | `character varying(200)` | NN |  | Model name and year, e.g. Lexion 8700 (2022); set by the database, never by a client. |

**Data quality expectations / integrity rules**

- Foreign key `fk_machine_condition`: `FOREIGN KEY (operating_condition_id) REFERENCES ref.operating_condition(id)`
- Foreign key `fk_machine_customer`: `FOREIGN KEY (customer_id) REFERENCES fleet.customer(id)`
- Foreign key `fk_machine_model`: `FOREIGN KEY (model_id) REFERENCES fleet.machine_model(id)`
- Primary key `pk_machine`: `PRIMARY KEY (id)`
- Unique `uq_machine_vin`: `UNIQUE (vin)`
- Check `ck_machine_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_machine_archived_decommissioned`: `CHECK ((is_archived = (status = 'decommissioned'::fleet.machine_status)))`
- Check `ck_machine_commissioned`: `CHECK (((commissioned_on IS NULL) OR (EXTRACT(year FROM commissioned_on) >= (manufacture_year)::numeric)))`
- Check `ck_machine_engine_hours`: `CHECK (((current_engine_hours >= (0)::numeric) AND (current_engine_hours <= (100000)::numeric)))`
- Check `ck_machine_fleet_label`: `CHECK (((fleet_label IS NULL) OR (length(btrim((fleet_label)::text)) >= 1)))`
- Check `ck_machine_vin`: `CHECK (((vin)::text ~ '^[A-Z0-9]{8,20}$'::text))`
- Check `ck_machine_year`: `CHECK (((manufacture_year >= 1950) AND (manufacture_year <= 2100)))`

**Indexes**

- `ix_machine_condition` — `btree (operating_condition_id)`
- `ix_machine_customer` — `btree (customer_id)`
- `ix_machine_home_wh_active` — `btree (home_warehouse_id) WHERE (status = 'active'::fleet.machine_status)`
- `ix_machine_model` — `btree (model_id)`
- `ix_machine_name_trgm` — `gin (name gin_trgm_ops)`
- `ix_machine_vin_trgm` — `gin (vin gin_trgm_ops)`
- `pk_machine` — `btree (id)`
- `uq_machine_customer_fleet_label` — `btree (customer_id, fleet_label) WHERE (fleet_label IS NOT NULL)`
- `uq_machine_vin` — `btree (vin)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_machine_archive_status: fleet.trg_machine_archive_status`, `trg_machine_catalogue_guard: fleet.trg_machine_catalogue_guard`, `trg_machine_home_hub_not_archived: fleet.trg_machine_home_hub_not_archived`, `trg_machine_name: fleet.trg_machine_name`, `trg_machine_references_not_archived: fleet.trg_machine_references_not_archived`, `trg_machine_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `fleet.machine_model` (table)

Machine model, e.g. CLAAS Lexion 8900 (code CL-LEX-8900); a catalogue of the shared master-data mechanism.

Rows (demo): **15**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `brand_id` | `smallint` | NN |  | Inventory brand id (catalog.brand.id); no cross-module FK, the name comes from fleet.brand_snapshot. |
| `machine_type_id` | `smallint` | FK → `ref.machine_type`, NN |  | Reference to ref.machine_type. |
| `model_name` | `character varying(80)` | NN |  | Model name, e.g. Lexion 8900; unique per brand. |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `code` | `character varying(20)` | NN |  | Business key, e.g. CL-LEX-8900; fixed after creation except for an administrator. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on machines, cannot be chosen (SS500). |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Foreign key `fk_machine_model_type`: `FOREIGN KEY (machine_type_id) REFERENCES ref.machine_type(id)`
- Primary key `pk_machine_model`: `PRIMARY KEY (id)`
- Check `ck_machine_model_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_machine_model_code`: `CHECK (((code)::text ~ '^[A-Z0-9-]{2,20}$'::text))`

**Indexes**

- `ix_machine_model_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_machine_model_name_trgm` — `gin (model_name gin_trgm_ops)`
- `ix_machine_model_type` — `btree (machine_type_id)`
- `pk_machine_model` — `btree (id)`
- `uq_machine_model_brand_name` — `btree (brand_id, model_name)`
- `uq_machine_model_code` — `btree (code)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_machine_model_brand_not_archived: fleet.trg_machine_model_brand_not_archived`, `trg_machine_model_catalogue_guard: fleet.trg_machine_model_catalogue_guard`, `trg_machine_model_default_code: fleet.trg_machine_model_default_code`, `trg_machine_model_renamed: fleet.trg_machine_model_renamed`, `trg_machine_model_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `fleet.maintenance_plan` (table)

OEM service interval of a model (e.g. 500 h engine oil service). The effective interval = interval_hours x operating_condition.interval_factor.

Rows (demo): **26**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `model_id` | `integer` | FK → `fleet.machine_model`, NN |  | Reference to fleet.machine_model. |
| `interval_hours` | `integer` | NN |  | OEM interval in engine hours (e.g. 500). |
| `name` | `character varying(120)` | NN |  | Display name. |
| `is_active` | `boolean` | NN | `true` | FALSE = deactivated, kept for history. |
| `interval_months` | `smallint` |  |  | OEM calendar interval in months, if any; the service is due by engine hours or by calendar, whichever comes first. |

**Data quality expectations / integrity rules**

- Foreign key `fk_maintenance_plan_model`: `FOREIGN KEY (model_id) REFERENCES fleet.machine_model(id) ON DELETE CASCADE`
- Primary key `pk_maintenance_plan`: `PRIMARY KEY (id)`
- Unique `uq_maintenance_plan_model_interval`: `UNIQUE (model_id, interval_hours)`
- Check `ck_maintenance_plan_interval`: `CHECK (((interval_hours >= 10) AND (interval_hours <= 20000)))`
- Check `ck_maintenance_plan_interval_months`: `CHECK (((interval_months IS NULL) OR ((interval_months >= 1) AND (interval_months <= 60))))`

**Indexes**

- `pk_maintenance_plan` — `btree (id)`
- `uq_maintenance_plan_model_interval` — `btree (model_id, interval_hours)`

**Triggers:** `trg_audit: audit.trg_row_audit`

### `fleet.maintenance_plan_part` (view)

Service kit of a maintenance plan: the sum of the standard kits of its service works (a table until PR 7m2; same name and columns).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `maintenance_plan_id` | `integer` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `quantity` | `numeric(12,3)` |  |  |  |

**Triggers:** `trg_maintenance_plan_part_insert: fleet.trg_maintenance_plan_part_insert`

### `fleet.maintenance_plan_work` (table)

The service works of a maintenance plan; the plan's kit is the sum of their kits (fleet.maintenance_plan_part).

Rows (demo): **26**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `maintenance_plan_id` | `integer` | PK, FK → `fleet.maintenance_plan`, NN |  | Reference to fleet.maintenance_plan. |
| `service_work_id` | `integer` | PK, FK → `fleet.service_work`, NN |  | Reference to fleet.service_work. |

**Data quality expectations / integrity rules**

- Foreign key `fk_maintenance_plan_work_plan`: `FOREIGN KEY (maintenance_plan_id) REFERENCES fleet.maintenance_plan(id) ON DELETE CASCADE`
- Foreign key `fk_maintenance_plan_work_work`: `FOREIGN KEY (service_work_id) REFERENCES fleet.service_work(id)`
- Primary key `pk_maintenance_plan_work`: `PRIMARY KEY (maintenance_plan_id, service_work_id)`

**Indexes**

- `ix_maintenance_plan_work_work` — `btree (service_work_id)`
- `pk_maintenance_plan_work` — `btree (maintenance_plan_id, service_work_id)`

### `fleet.outbox_message` (table)

Integration events of this module waiting for delivery (transactional outbox, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN |  | Event id; receivers deduplicate by it. |
| `occurred_at` | `timestamp with time zone` | NN |  | Time the event occurred. |
| `type` | `character varying(300)` | NN |  | CLR type of the event (Namespace.Type, Assembly). |
| `payload` | `jsonb` | NN |  | Event serialized as a JSON object. |
| `processed_at` | `timestamp with time zone` |  |  | Time the event was delivered to every consumer; NULL = pending. |
| `attempts` | `integer` | NN | `0` | Failed delivery attempts so far. |
| `error` | `character varying(2000)` |  |  | Last delivery error, if any. |
| `exhausted_at` | `timestamp with time zone` |  |  | Time the event ran out of delivery attempts and was parked for an operator; NULL = still being delivered. |
| `next_attempt_at` | `timestamp with time zone` |  |  | Earliest time of the next delivery attempt after a failure (exponential back-off); NULL = now. |
| `trace_parent` | `character varying(64)` |  |  | W3C traceparent of the request that raised the event; the publish span links to it. NULL outside a trace. |

**Data quality expectations / integrity rules**

- Primary key `pk_outbox_message`: `PRIMARY KEY (id)`
- Check `ck_outbox_message_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_outbox_message_payload`: `CHECK ((jsonb_typeof(payload) = 'object'::text))`

**Indexes**

- `ix_outbox_message_exhausted` — `btree (exhausted_at) WHERE ((exhausted_at IS NOT NULL) AND (processed_at IS NULL))`
- `ix_outbox_message_pending` — `btree (occurred_at) WHERE ((processed_at IS NULL) AND (exhausted_at IS NULL))`
- `pk_outbox_message` — `btree (id)`

### `fleet.part_snapshot` (table)

Read-only copy of the Inventory part catalogue for service kits, fed by PartCatalogChanged (MODULE_MAPPING 2.3). Written only by the event consumer.

Rows (demo): **2,032**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | PK, NN |  | Inventory part id (catalog.part.id); no cross-module FK. |
| `brand_code` | `character varying(10)` | NN |  | Brand code (catalog.brand.code, copied as text). |
| `oem_part_number` | `character varying(40)` | NN |  | OEM part number. |
| `description` | `character varying(300)` | NN |  | Description. |
| `unit_of_measure` | `character varying(10)` | NN |  | Unit of measure code (ref.unit_of_measure.code). |
| `is_active` | `boolean` | NN |  | FALSE = deactivated in the catalogue. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_part_snapshot`: `PRIMARY KEY (part_id)`

**Indexes**

- `ix_part_snapshot_brand_oem` — `btree (brand_code, oem_part_number)`
- `pk_part_snapshot` — `btree (part_id)`

### `fleet.service_order` (table)

Service order (SO-YYYY-NNNNNN). Planned (plan + due hours) or unplanned repair (plan NULL). Completed orders form the maintenance history.

Rows (demo): **838**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `number` | `character varying(20)` | UQ, NN |  | Business document number (assigned by trigger). |
| `machine_id` | `bigint` | FK → `fleet.machine`, NN |  | Reference to fleet.machine. |
| `maintenance_plan_id` | `integer` | FK → `fleet.maintenance_plan` |  | Reference to fleet.maintenance_plan. |
| `warehouse_id` | `smallint` | NN |  | Reference to inventory.warehouse. |
| `status` | `fleet.service_order_status` | NN | `'draft'::fleet.service_order_status` | Workflow status (state machine guarded by trigger). |
| `due_engine_hours` | `numeric(8,1)` |  |  | Engine-hour threshold this planned service covers (e.g. 500, 1000, 1500 ...). |
| `trigger_engine_hours` | `numeric(8,1)` |  |  | Engine hours of the reading that triggered the draft. |
| `completed_engine_hours` | `numeric(8,1)` |  |  |  |
| `created_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `completed_at` | `timestamp with time zone` |  |  | Time of the completed event. |
| `cancel_reason` | `character varying(300)` |  |  |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `kit_reserved_at` | `timestamp with time zone` |  |  | When Inventory answered ServiceOrderDrafted (ServiceKitReserved); NULL while the kit reservation is pending. |

**Data quality expectations / integrity rules**

- Foreign key `fk_service_order_machine`: `FOREIGN KEY (machine_id) REFERENCES fleet.machine(id)`
- Foreign key `fk_service_order_plan`: `FOREIGN KEY (maintenance_plan_id) REFERENCES fleet.maintenance_plan(id)`
- Primary key `pk_service_order`: `PRIMARY KEY (id)`
- Unique `uq_service_order_number`: `UNIQUE (number)`
- Check `ck_service_order_cancel`: `CHECK (((status = 'cancelled'::fleet.service_order_status) = (cancel_reason IS NOT NULL)))`
- Check `ck_service_order_completed`: `CHECK (((status = 'completed'::fleet.service_order_status) = ((completed_at IS NOT NULL) AND (completed_engine_hours IS NOT NULL))))`
- Check `ck_service_order_number`: `CHECK (((number)::text ~ '^SO-\d{4}-\d{6}$'::text))`
- Check `ck_service_order_planned_due`: `CHECK (((maintenance_plan_id IS NULL) OR (due_engine_hours IS NOT NULL)))`

**Indexes**

- `ix_service_order_created_by` — `btree (created_by)`
- `ix_service_order_open` — `btree (warehouse_id, status) WHERE (status = ANY (ARRAY['draft'::fleet.service_order_status, 'parts_reserved'::fleet.service_order_status, 'in_progress'::fleet.service_order_status]))`
- `ix_service_order_plan` — `btree (maintenance_plan_id)`
- `pk_service_order` — `btree (id)`
- `uq_service_order_machine_plan_due` — `btree (machine_id, maintenance_plan_id, due_engine_hours) WHERE ((status <> 'cancelled'::fleet.service_order_status) AND (maintenance_plan_id IS NOT NULL))`
- `uq_service_order_number` — `btree (number)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_service_order_hub_not_archived: fleet.trg_service_order_hub_not_archived`, `trg_service_order_machine_active: fleet.trg_service_order_machine_active`, `trg_service_order_number: util.trg_assign_document_number`, `trg_service_order_planned_kit: fleet.trg_service_order_planned_kit`, `trg_service_order_status_guard: fleet.trg_service_order_status_guard`, `trg_service_order_updated_at: util.trg_set_updated_at`

### `fleet.service_order_line` (table)

Parts required by a service order (copied from the kit, editable for repairs).

Rows (demo): **1,767**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `service_order_id` | `bigint` | FK → `fleet.service_order`, NN |  | Reference to fleet.service_order. |
| `part_id` | `bigint` | NN |  | Reference to catalog.part. |
| `qty_required` | `numeric(12,3)` | NN |  | Quantity in the unit of measure of the part. |
| `qty_issued` | `numeric(12,3)` | NN | `0` | Quantity already issued from stock (ISSUE_SERVICE). |
| `qty_reserved` | `numeric(12,3)` | NN | `0` | Fleet's copy of the quantity Inventory holds for the line (ServiceKitReserved; MODULE_MAPPING 3.5). |
| `qty_planned` | `numeric(12,3)` | NN | `0` | Part of the line the maintenance plan's kit prescribes, set at completion (ADR 0034 amendment); 0 for a repair or an added part. |

**Data quality expectations / integrity rules**

- Foreign key `fk_service_order_line_order`: `FOREIGN KEY (service_order_id) REFERENCES fleet.service_order(id) ON DELETE CASCADE`
- Primary key `pk_service_order_line`: `PRIMARY KEY (id)`
- Unique `uq_service_order_line_part`: `UNIQUE (service_order_id, part_id)`
- Check `ck_service_order_line_issued`: `CHECK (((qty_issued >= (0)::numeric) AND (qty_issued <= qty_required)))`
- Check `ck_service_order_line_planned`: `CHECK ((qty_planned >= (0)::numeric))`
- Check `ck_service_order_line_required`: `CHECK ((qty_required > (0)::numeric))`
- Check `ck_service_order_line_reserved`: `CHECK (((qty_reserved >= (0)::numeric) AND (qty_reserved <= qty_required)))`

**Indexes**

- `ix_service_order_line_part` — `btree (part_id)`
- `pk_service_order_line` — `btree (id)`
- `uq_service_order_line_part` — `btree (service_order_id, part_id)`

**Triggers:** `trg_service_order_line_part_active: fleet.trg_service_order_line_part_active`

### `fleet.service_order_work` (table)

The service works of a service order with their norm hours when it was drafted; a later change of the work never changes the order.

Rows (demo): **835**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `service_order_id` | `bigint` | PK, FK → `fleet.service_order`, NN |  | Reference to fleet.service_order. |
| `service_work_id` | `integer` | PK, FK → `fleet.service_work`, NN |  | Reference to fleet.service_work. |
| `norm_hours` | `numeric(5,2)` | NN |  | Norm hours of the work when the order was drafted. |

**Data quality expectations / integrity rules**

- Foreign key `fk_service_order_work_order`: `FOREIGN KEY (service_order_id) REFERENCES fleet.service_order(id) ON DELETE CASCADE`
- Foreign key `fk_service_order_work_work`: `FOREIGN KEY (service_work_id) REFERENCES fleet.service_work(id)`
- Primary key `pk_service_order_work`: `PRIMARY KEY (service_order_id, service_work_id)`
- Check `ck_service_order_work_norm_hours`: `CHECK (((norm_hours > (0)::numeric) AND (norm_hours <= 999.99)))`

**Indexes**

- `ix_service_order_work_work` — `btree (service_work_id)`
- `pk_service_order_work` — `btree (service_order_id, service_work_id)`

**Triggers:** `trg_require_write_permission: util.trg_require_write_permission`, `trg_service_order_work_valid: fleet.trg_service_order_work_valid`

### `fleet.service_work` (table)

Service work: an operation of a maintenance plan or a repair with norm hours and a standard kit; a catalogue of the shared master-data mechanism.

Rows (demo): **28**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(20)` | NN |  | Operation code, e.g. ENG-OIL; fixed after creation except for an administrator. |
| `name` | `character varying(120)` | NN |  | Name, e.g. Engine oil and filter change. |
| `norm_hours` | `numeric(5,2)` | NN |  | Norm hours of a mechanic. |
| `model_id` | `integer` | FK → `fleet.machine_model` |  | Machine model it applies to (fleet.machine_model), or NULL. |
| `brand_id` | `smallint` |  |  | Brand it applies to (Inventory brand id, named by fleet.brand_snapshot), or NULL; both NULL = any machine. |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on plans and orders, cannot be chosen (SS500). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `norm_hours_review` | `boolean` | NN | `false` | TRUE: the norm hours are a placeholder from the 7m2 data migration and need review; any save clears it. |

**Data quality expectations / integrity rules**

- Foreign key `fk_service_work_model`: `FOREIGN KEY (model_id) REFERENCES fleet.machine_model(id)`
- Primary key `pk_service_work`: `PRIMARY KEY (id)`
- Check `ck_service_work_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_service_work_code`: `CHECK (((code)::text ~ '^[A-Z0-9-]{2,20}$'::text))`
- Check `ck_service_work_model_or_brand`: `CHECK (((model_id IS NULL) OR (brand_id IS NULL)))`
- Check `ck_service_work_norm_hours`: `CHECK (((norm_hours > (0)::numeric) AND (norm_hours <= 999.99)))`

**Indexes**

- `ix_service_work_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_service_work_model` — `btree (model_id)`
- `ix_service_work_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_service_work` — `btree (id)`
- `uq_service_work_code` — `btree (code)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_service_work_catalogue_guard: fleet.trg_service_work_catalogue_guard`, `trg_service_work_references_active: fleet.trg_service_work_references_active`, `trg_service_work_updated_at: util.trg_set_updated_at`

### `fleet.service_work_part` (table)

Standard kit of a service work: one row per part with its quantity.

Rows (demo): **71**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `service_work_id` | `integer` | PK, FK → `fleet.service_work`, NN |  | Reference to fleet.service_work. |
| `part_id` | `bigint` | PK, NN |  | Inventory part id, from fleet.part_snapshot. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity of the part in the standard kit. |

**Data quality expectations / integrity rules**

- Foreign key `fk_service_work_part_work`: `FOREIGN KEY (service_work_id) REFERENCES fleet.service_work(id) ON DELETE CASCADE`
- Primary key `pk_service_work_part`: `PRIMARY KEY (service_work_id, part_id)`
- Check `ck_service_work_part_qty`: `CHECK ((quantity > (0)::numeric))`

**Indexes**

- `ix_service_work_part_part` — `btree (part_id)`
- `pk_service_work_part` — `btree (service_work_id, part_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_service_work_part_active: fleet.trg_service_work_part_active`

### `fleet.v_customer` (view)

Customers: a private farmer's name masked as code and initials (CUST-000142 · J. P.) unless the session holds Fleet.Customer.ViewPersonalData; a company's name as it is (STAGE_7_PLAN 14.7).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `customer_code` | `character varying(12)` |  |  |  |
| `name` | `text` |  |  |  |
| `name_masked` | `boolean` |  |  |  |
| `kind` | `character varying(10)` |  |  |  |
| `region_warehouse_id` | `smallint` |  |  |  |
| `farm_size_ha` | `numeric(8,1)` |  |  |  |
| `anonymised_at` | `timestamp with time zone` |  |  |  |
| `is_archived` | `boolean` |  |  |  |

### `fleet.v_machine_maintenance_status` (view)

Machine card (WF03): current engine hours and the next not yet planned OEM service.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `machine_id` | `bigint` |  |  |  |
| `vin` | `character varying(20)` |  |  |  |
| `brand_name` | `character varying(80)` |  |  |  |
| `model_name` | `character varying(80)` |  |  |  |
| `machine_type_code` | `character varying(20)` |  |  |  |
| `customer_code` | `character varying(12)` |  |  |  |
| `home_warehouse_id` | `smallint` |  |  |  |
| `operating_condition_code` | `character varying(20)` |  |  |  |
| `current_engine_hours` | `numeric(8,1)` |  |  |  |
| `engine_hours_read_at` | `timestamp with time zone` |  |  |  |
| `next_service` | `character varying` |  |  |  |
| `next_service_due_hours` | `numeric` |  |  |  |
| `next_service_remaining_hours` | `numeric` |  |  |  |
| `is_overdue` | `boolean` |  |  |  |
| `open_service_orders` | `bigint` |  |  |  |
| `machine_status` | `fleet.machine_status` |  |  |  |

### `fleet.v_service_kit_shortage` (view)

Open service orders whose kit could not be fully reserved (input for transfers / purchasing).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `service_order_id` | `bigint` |  |  |  |
| `number` | `character varying(20)` |  |  |  |
| `status` | `fleet.service_order_status` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `oem_part_number` | `character varying(40)` |  |  |  |
| `description` | `character varying(300)` |  |  |  |
| `qty_required` | `numeric(12,3)` |  |  |  |
| `qty_issued` | `numeric(12,3)` |  |  |  |
| `qty_reserved` | `numeric(12,3)` |  |  |  |
| `qty_missing` | `numeric` |  |  |  |

### `fleet.warehouse_snapshot` (table)

Read-only copy of the Inventory warehouses, fed by WarehouseCatalogChanged. Written only by fleet.apply_warehouses.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id (inventory.warehouse.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Warehouse code, e.g. KLP. |
| `name` | `character varying(120)` | NN |  | Warehouse name. |
| `is_central_hub` | `boolean` | NN |  | TRUE = the central hub. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in Inventory; no new service order or home hub may use it (SS500). |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_warehouse_snapshot`: `PRIMARY KEY (warehouse_id)`

**Indexes**

- `pk_warehouse_snapshot` — `btree (warehouse_id)`

## 7. Schema `procurement` — Procurement — suppliers & purchase orders

### `procurement.__ef_migrations_history` (table)

Rows (demo): **23**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `procurement.approval_threshold` (table)

The approval threshold of a purchase order per currency (no FX): above it an order needs approval; a currency without a row always does.

Rows (demo): **1**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN, ID | `identity` | Surrogate primary key (the audit trail names the record by it). |
| `currency_code` | `character(3)` | FK → `ref.currency`, NN |  | ISO 4217 currency (ref.currency); one threshold per currency. |
| `amount` | `numeric(14,2)` | NN |  | Orders with a total above this amount need approval by someone other than their author. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Foreign key `fk_approval_threshold_currency`: `FOREIGN KEY (currency_code) REFERENCES ref.currency(code)`
- Primary key `pk_approval_threshold`: `PRIMARY KEY (id)`
- Check `ck_approval_threshold_amount`: `CHECK ((amount > (0)::numeric))`
- Check `ck_approval_threshold_currency`: `CHECK ((currency_code ~ '^[A-Z]{3}$'::text))`

**Indexes**

- `pk_approval_threshold` — `btree (id)`
- `uq_approval_threshold_currency` — `btree (currency_code)`

**Triggers:** `trg_approval_threshold_updated_at: util.trg_set_updated_at`, `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `procurement.brand_snapshot` (table)

Read-only copy of the Inventory brands, fed by BrandCatalogChanged. Written only by procurement.apply_brands.

Rows (demo): **8**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `brand_id` | `smallint` | PK, NN |  | Inventory brand id (catalog.brand.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Brand code, e.g. JD; the part copy names brands by it. |
| `name` | `character varying(120)` | NN |  | Brand name. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in Inventory. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_brand_snapshot`: `PRIMARY KEY (brand_id)`

**Indexes**

- `ix_brand_snapshot_code` — `btree (code)`
- `pk_brand_snapshot` — `btree (brand_id)`

### `procurement.employee_snapshot` (table)

Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by procurement.apply_employees. Holds a display name (personal data, anonymised with the employee).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `employee_id` | `uuid` | PK, NN |  | Identity employee id (iam.employee.id); no cross-module FK. |
| `code` | `character varying(20)` | NN |  | Employee number. |
| `display_name` | `character varying(200)` | NN |  | Display name; 'Anonymised Employee' after a GDPR erasure. |
| `is_active` | `boolean` | NN |  | FALSE = left or anonymised. |
| `account_id` | `uuid` |  |  | The employee's account (iam.app_user.id), if any: the actor id of the audit trail. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_employee_snapshot`: `PRIMARY KEY (employee_id)`

**Indexes**

- `ix_employee_snapshot_account` — `btree (account_id) WHERE (account_id IS NOT NULL)`
- `pk_employee_snapshot` — `btree (employee_id)`

### `procurement.goods_receipt` (table)

Goods receipt GR-YYYY-NNNNNN: what arrived from a supplier at a hub against released purchase orders. Final once posted (ADR 0031); written only by procurement.post_goods_receipt.

Rows (demo): **2**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `number` | `character varying(20)` | NN |  | GR-YYYY-NNNNNN, assigned by trigger. |
| `supplier_id` | `integer` | FK → `procurement.supplier`, NN |  | The supplier that delivered (procurement.supplier). |
| `warehouse_id` | `smallint` | NN |  | The receiving hub (inventory.warehouse.id); no cross-module FK. |
| `delivery_note` | `character varying(50)` |  |  | The supplier's delivery note number, if any. |
| `received_at` | `timestamp with time zone` | NN |  | When the goods were received and posted. |
| `posted_by` | `uuid` | NN |  | Who posted the receipt (iam.app_user); no cross-module FK. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time of creation; the number's year. |

**Data quality expectations / integrity rules**

- Foreign key `fk_goods_receipt_supplier`: `FOREIGN KEY (supplier_id) REFERENCES procurement.supplier(id) ON DELETE RESTRICT`
- Primary key `pk_goods_receipt`: `PRIMARY KEY (id)`
- Check `ck_goods_receipt_number`: `CHECK (((number)::text ~ '^GR-[0-9]{4}-[0-9]{6}$'::text))`

**Indexes**

- `ix_goods_receipt_hub` — `btree (warehouse_id, received_at)`
- `pk_goods_receipt` — `btree (id)`
- `uq_goods_receipt_number` — `btree (number)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_goods_receipt_final: procurement.trg_goods_receipt_final`, `trg_goods_receipt_number: util.trg_assign_document_number`

### `procurement.goods_receipt_line` (table)

A received quantity against one purchase-order line; final once posted (ADR 0031).

Rows (demo): **4**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key; the receipt line id Inventory keys its posting by (ADR 0031 decision 7). |
| `goods_receipt_id` | `bigint` | FK → `procurement.goods_receipt`, NN |  | The receipt. |
| `purchase_order_line_id` | `bigint` | FK → `procurement.purchase_order_line`, NN |  | The purchase-order line received. |
| `purchase_order_id` | `bigint` | FK → `procurement.purchase_order`, NN |  | The order of the line. |
| `part_id` | `bigint` | NN |  | catalog.part.id; no cross-module FK. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity received, at most the open quantity of the line (SS403). |
| `unit_cost` | `numeric(12,2)` | NN |  | The line's purchase price, the cost of the RECEIPT_PO movement. |

**Data quality expectations / integrity rules**

- Foreign key `fk_goods_receipt_line_order`: `FOREIGN KEY (purchase_order_id) REFERENCES procurement.purchase_order(id) ON DELETE RESTRICT`
- Foreign key `fk_goods_receipt_line_order_line`: `FOREIGN KEY (purchase_order_line_id) REFERENCES procurement.purchase_order_line(id) ON DELETE RESTRICT`
- Foreign key `fk_goods_receipt_line_receipt`: `FOREIGN KEY (goods_receipt_id) REFERENCES procurement.goods_receipt(id) ON DELETE RESTRICT`
- Primary key `pk_goods_receipt_line`: `PRIMARY KEY (id)`
- Check `ck_goods_receipt_line_qty`: `CHECK ((quantity > (0)::numeric))`

**Indexes**

- `ix_goods_receipt_line_order_line` — `btree (purchase_order_line_id)`
- `pk_goods_receipt_line` — `btree (id)`
- `uq_goods_receipt_line_order_line` — `btree (goods_receipt_id, purchase_order_line_id)`

**Triggers:** `trg_goods_receipt_line_final: procurement.trg_goods_receipt_final`

### `procurement.inbox_message` (table)

Integration events already handled by a consumer of this module (idempotent receiver, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `message_id` | `uuid` | PK, NN |  | Id of the handled event. |
| `consumer` | `character varying(300)` | PK, NN |  | Handler that consumed the event. |
| `processed_at` | `timestamp with time zone` | NN | `now()` | Time the event was handled. |

**Data quality expectations / integrity rules**

- Primary key `pk_inbox_message`: `PRIMARY KEY (message_id, consumer)`

**Indexes**

- `pk_inbox_message` — `btree (message_id, consumer)`

### `procurement.lead_time_policy` (table)

The default lead time of a part without a primary supplier (ADR 0030); exactly one row.

Rows (demo): **1**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN |  | Always 1: one policy. |
| `default_lead_time_days` | `smallint` | NN |  | Lead time in days of a part without a primary supplier (1 to 365). |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Primary key `pk_lead_time_policy`: `PRIMARY KEY (id)`
- Check `ck_lead_time_policy_days`: `CHECK (((default_lead_time_days >= 1) AND (default_lead_time_days <= 365)))`
- Check `ck_lead_time_policy_single`: `CHECK ((id = 1))`

**Indexes**

- `pk_lead_time_policy` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_lead_time_policy_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `procurement.outbox_message` (table)

Integration events of this module waiting for delivery (transactional outbox, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN |  | Event id; receivers deduplicate by it. |
| `occurred_at` | `timestamp with time zone` | NN |  | Time the event occurred. |
| `type` | `character varying(300)` | NN |  | CLR type of the event (Namespace.Type, Assembly). |
| `payload` | `jsonb` | NN |  | Event serialized as a JSON object. |
| `processed_at` | `timestamp with time zone` |  |  | Time the event was delivered to every consumer; NULL = pending. |
| `attempts` | `integer` | NN | `0` | Failed delivery attempts so far. |
| `error` | `character varying(2000)` |  |  | Last delivery error, if any. |
| `exhausted_at` | `timestamp with time zone` |  |  | Time the event ran out of delivery attempts and was parked for an operator; NULL = still being delivered. |
| `next_attempt_at` | `timestamp with time zone` |  |  | Earliest time of the next delivery attempt after a failure (exponential back-off); NULL = now. |
| `trace_parent` | `character varying(64)` |  |  | W3C traceparent of the request that raised the event; the publish span links to it. NULL outside a trace. |

**Data quality expectations / integrity rules**

- Primary key `pk_outbox_message`: `PRIMARY KEY (id)`
- Check `ck_outbox_message_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_outbox_message_payload`: `CHECK ((jsonb_typeof(payload) = 'object'::text))`

**Indexes**

- `ix_outbox_message_exhausted` — `btree (exhausted_at) WHERE ((exhausted_at IS NOT NULL) AND (processed_at IS NULL))`
- `ix_outbox_message_pending` — `btree (occurred_at) WHERE ((processed_at IS NULL) AND (exhausted_at IS NULL))`
- `pk_outbox_message` — `btree (id)`

### `procurement.part_snapshot` (table)

Read-only copy of the Inventory parts, fed by PartCatalogChanged. Written only by procurement.apply_parts.

Rows (demo): **2,032**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | PK, NN |  | Inventory part id (catalog.part.id); no cross-module FK. |
| `brand_code` | `character varying(10)` | NN |  | Brand code, copied as text. |
| `oem_part_number` | `character varying(40)` | NN |  | OEM part number. |
| `description` | `character varying(300)` | NN |  | Part description. |
| `is_active` | `boolean` | NN |  | FALSE = archived in the catalogue. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_part_snapshot`: `PRIMARY KEY (part_id)`

**Indexes**

- `pk_part_snapshot` — `btree (part_id)`

### `procurement.purchase_order` (table)

Supplier purchase order (PO-YYYY-NNNNNN). Drafts are generated from recommendations and approved by management (US14).

Rows (demo): **3**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `number` | `character varying(20)` | UQ, NN |  | Business document number (assigned by trigger). |
| `supplier_id` | `integer` | FK → `procurement.supplier`, NN |  | Reference to procurement.supplier. |
| `warehouse_id` | `smallint` | NN |  | Reference to inventory.warehouse. |
| `status` | `procurement.po_status` | NN | `'draft'::procurement.po_status` | Workflow status (state machine guarded by trigger). |
| `is_urgent` | `boolean` | NN | `false` | US16 emergency direct purchase ("Urgent Harvest Dispatch"), bypasses weekly batching. |
| `urgent_reason` | `character varying(300)` |  |  |  |
| `currency_code` | `character(3)` | FK → `ref.currency`, NN | `'EUR'::bpchar` |  |
| `total_amount` | `numeric(14,2)` | NN | `0` | Controlled redundancy: SUM(line_amount), maintained by trigger; needed by the four-eyes CHECK. |
| `expected_arrival_date` | `date` |  |  | Approval date + longest supplier lead time of the lines. |
| `created_by` | `uuid` | NN |  | User who created the record (iam.app_user). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `submitted_at` | `timestamp with time zone` |  |  | Time of the submitted event. |
| `approved_by` | `uuid` |  |  | The approver (iam.app_user), only for an order that required approval; never its author. NULL for an automatic release. |
| `approved_at` | `timestamp with time zone` |  |  | Time of the approved event. |
| `exported_at` | `timestamp with time zone` |  |  | Time of the exported event. |
| `cancel_reason` | `character varying(300)` |  |  |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `approval_required` | `boolean` |  |  | Decided and stored at submit (STAGE_7_PLAN 14.12): TRUE above the currency's threshold or without one; NULL before submit. |
| `release_kind` | `character varying(25)` |  |  | AUTO_BELOW_THRESHOLD (released at submit, no approval) or APPROVED (approved by someone other than the author). |
| `released_at` | `timestamp with time zone` |  |  | Time of the release. |
| `released_by` | `uuid` |  |  | Who released the order: the submitter of an automatic release, the approver otherwise (iam.app_user). |
| `revision` | `integer` | NN | `0` | Raised by every status change (trg_po_revision); carried by every purchase-order event so Inventory applies only newer ones (STAGE_7_PLAN 14.14). |

**Data quality expectations / integrity rules**

- Foreign key `fk_purchase_order_currency`: `FOREIGN KEY (currency_code) REFERENCES ref.currency(code)`
- Foreign key `fk_purchase_order_supplier`: `FOREIGN KEY (supplier_id) REFERENCES procurement.supplier(id)`
- Primary key `pk_purchase_order`: `PRIMARY KEY (id)`
- Unique `uq_purchase_order_number`: `UNIQUE (number)`
- Check `ck_purchase_order_approved`: `CHECK (((status = ANY (ARRAY['draft'::procurement.po_status, 'pending_approval'::procurement.po_status, 'cancelled'::procurement.po_status])) OR ((released_by IS NOT NULL) AND (released_at IS NOT NULL) AND (release_kind IS NOT NULL))))`
- Check `ck_purchase_order_cancel`: `CHECK (((status = 'cancelled'::procurement.po_status) = (cancel_reason IS NOT NULL)))`
- Check `ck_purchase_order_currency`: `CHECK ((currency_code ~ '^[A-Z]{3}$'::text))`
- Check `ck_purchase_order_four_eyes`: `CHECK (((approved_by IS NULL) OR (approved_by <> created_by)))`
- Check `ck_purchase_order_number`: `CHECK (((number)::text ~ '^PO-\d{4}-\d{6}$'::text))`
- Check `ck_purchase_order_release_approved`: `CHECK ((((release_kind)::text IS DISTINCT FROM 'APPROVED'::text) OR ((approved_by IS NOT NULL) AND (approved_at IS NOT NULL) AND approval_required)))`
- Check `ck_purchase_order_release_auto`: `CHECK ((((release_kind)::text IS DISTINCT FROM 'AUTO_BELOW_THRESHOLD'::text) OR ((approved_by IS NULL) AND (NOT approval_required))))`
- Check `ck_purchase_order_release_kind`: `CHECK (((release_kind IS NULL) OR ((release_kind)::text = ANY (ARRAY['AUTO_BELOW_THRESHOLD'::text, 'APPROVED'::text]))))`
- Check `ck_purchase_order_timeline`: `CHECK (((approved_at IS NULL) OR (approved_at >= created_at)))`
- Check `ck_purchase_order_total`: `CHECK ((total_amount >= (0)::numeric))`
- Check `ck_purchase_order_urgent`: `CHECK (((NOT is_urgent) OR (urgent_reason IS NOT NULL)))`

**Indexes**

- `ix_purchase_order_approved_by` — `btree (approved_by)`
- `ix_purchase_order_created_by` — `btree (created_by)`
- `ix_purchase_order_open` — `btree (status, expected_arrival_date) WHERE (status = ANY (ARRAY['draft'::procurement.po_status, 'pending_approval'::procurement.po_status, 'approved'::procurement.po_status, 'exported'::procurement.po_status, 'partially_received'::procurement.po_status]))`
- `ix_purchase_order_supplier_created` — `btree (supplier_id, created_at DESC)`
- `ix_purchase_order_warehouse` — `btree (warehouse_id)`
- `pk_purchase_order` — `btree (id)`
- `uq_purchase_order_number` — `btree (number)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_po_revision: procurement.trg_po_revision`, `trg_po_status_guard: procurement.trg_po_status_guard`, `trg_purchase_order_number: util.trg_assign_document_number`, `trg_purchase_order_references_active: procurement.trg_purchase_order_references_active`, `trg_purchase_order_start_state: procurement.trg_purchase_order_insert_rule`, `trg_purchase_order_updated_at: util.trg_set_updated_at`

### `procurement.purchase_order_line` (table)

PO line. MOQ / pack-size rules of procurement.supplier_part are enforced by trigger.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `purchase_order_id` | `bigint` | FK → `procurement.purchase_order`, NN |  | Reference to procurement.purchase_order. |
| `part_id` | `bigint` | NN |  | Reference to catalog.part. |
| `quantity` | `numeric(12,3)` | NN |  | Quantity in the unit of measure of the part. |
| `unit_price` | `numeric(12,2)` | NN |  |  |
| `line_amount` | `numeric(14,2)` | GEN | `round((quantity * unit_price), 2)` | Generated column: round(quantity x unit_price, 2). |
| `received_qty` | `numeric(12,3)` | NN | `0` | Quantity received so far (partial receipts). |
| `proposed_qty` | `numeric(12,3)` |  |  |  |
| `override_reason` | `character varying(300)` |  |  |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_purchase_order_line_order`: `FOREIGN KEY (purchase_order_id) REFERENCES procurement.purchase_order(id) ON DELETE CASCADE`
- Primary key `pk_purchase_order_line`: `PRIMARY KEY (id)`
- Unique `uq_purchase_order_line_part`: `UNIQUE (purchase_order_id, part_id)`
- Check `ck_purchase_order_line_override`: `CHECK (((proposed_qty IS NULL) OR (quantity = proposed_qty) OR (override_reason IS NOT NULL)))`
- Check `ck_purchase_order_line_price`: `CHECK ((unit_price > (0)::numeric))`
- Check `ck_purchase_order_line_qty`: `CHECK ((quantity > (0)::numeric))`
- Check `ck_purchase_order_line_received`: `CHECK (((received_qty >= (0)::numeric) AND (received_qty <= quantity)))`

**Indexes**

- `ix_purchase_order_line_part` — `btree (part_id)`
- `pk_purchase_order_line` — `btree (id)`
- `uq_purchase_order_line_part` — `btree (purchase_order_id, part_id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_po_line_total: procurement.trg_po_line_total`, `trg_po_line_validate: procurement.trg_po_line_validate`

### `procurement.purchase_request` (table)

One row per Forecasting recommendation whose purchase was requested (#14): the draft order its line went into. Written only by procurement.fulfil_purchase_request.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `recommendation_id` | `bigint` | PK, NN |  | The Forecasting recommendation; no cross-module FK. |
| `purchase_order_id` | `bigint` | FK → `procurement.purchase_order`, NN |  | The draft order the requested line went into. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time of the request. |

**Data quality expectations / integrity rules**

- Foreign key `fk_purchase_request_order`: `FOREIGN KEY (purchase_order_id) REFERENCES procurement.purchase_order(id) ON DELETE CASCADE`
- Primary key `pk_purchase_request`: `PRIMARY KEY (recommendation_id)`

**Indexes**

- `ix_purchase_request_order` — `btree (purchase_order_id)`
- `pk_purchase_request` — `btree (recommendation_id)`

### `procurement.supplier` (table)

OEM suppliers and distributors. Company data only; their contact persons are personal data in procurement.supplier_contact.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `code` | `character varying(20)` | NN |  | Business key, e.g. CLAAS-PL; never changes after creation. |
| `name` | `character varying(200)` | NN |  | Display name. |
| `country_code` | `character(2)` | NN |  |  |
| `order_email` | `citext` |  |  | Shared order mailbox of the company (e.g. orders@...), not a personal address. |
| `default_lead_time_days` | `smallint` | NN |  |  |
| `currency_code` | `character(3)` | FK → `ref.currency`, NN | `'EUR'::bpchar` | ISO 4217 default currency of the supplier's prices (ref.currency). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: kept on history, cannot be chosen (SS500). |

**Data quality expectations / integrity rules**

- Foreign key `fk_supplier_currency`: `FOREIGN KEY (currency_code) REFERENCES ref.currency(code)`
- Primary key `pk_supplier`: `PRIMARY KEY (id)`
- Check `ck_supplier_archived`: `CHECK (((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL))))`
- Check `ck_supplier_country`: `CHECK ((country_code ~ '^[A-Z]{2}$'::text))`
- Check `ck_supplier_currency`: `CHECK ((currency_code ~ '^[A-Z]{3}$'::text))`
- Check `ck_supplier_email`: `CHECK (((order_email IS NULL) OR (order_email ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$'::citext)))`
- Check `ck_supplier_lead_time`: `CHECK (((default_lead_time_days >= 1) AND (default_lead_time_days <= 365)))`

**Indexes**

- `ix_supplier_code_trgm` — `gin (code gin_trgm_ops)`
- `ix_supplier_name_trgm` — `gin (name gin_trgm_ops)`
- `pk_supplier` — `btree (id)`
- `uq_supplier_code` — `btree (code)`
- `uq_supplier_name` — `btree (name)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_supplier_catalogue_guard: procurement.trg_supplier_catalogue_guard`, `trg_supplier_updated_at: util.trg_set_updated_at`

### `procurement.supplier_contact` (table)

Contact persons of suppliers. PERSONAL DATA (GDPR): left out of the audit trail, erased by procurement.anonymise_supplier_contact.

Rows (demo): **3**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `supplier_id` | `integer` | FK → `procurement.supplier`, NN |  | Reference to procurement.supplier. |
| `full_name` | `character varying(150)` | NN |  | PERSONAL DATA (GDPR). Name of the contact person. |
| `job_title` | `character varying(100)` |  |  | PERSONAL DATA (GDPR). Job title. |
| `email` | `citext` |  |  | PERSONAL DATA (GDPR). Personal business e-mail. |
| `phone` | `character varying(30)` |  |  | PERSONAL DATA (GDPR). Phone number. |
| `note` | `character varying(500)` |  |  | PERSONAL DATA (GDPR). Free note about the contact. |
| `anonymised_at` | `timestamp with time zone` |  |  | Set by procurement.anonymise_supplier_contact (GDPR Art. 17). |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `updated_at` | `timestamp with time zone` | NN | `now()` |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_supplier_contact_supplier`: `FOREIGN KEY (supplier_id) REFERENCES procurement.supplier(id) ON DELETE RESTRICT`
- Primary key `pk_supplier_contact`: `PRIMARY KEY (id)`
- Check `ck_supplier_contact_email`: `CHECK (((email IS NULL) OR (email ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$'::citext)))`

**Indexes**

- `ix_supplier_contact_supplier` — `btree (supplier_id)`
- `pk_supplier_contact` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_contact_personal_data: procurement.trg_contact_personal_data`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_supplier_contact_anonymised: procurement.trg_supplier_contact_anonymised`, `trg_supplier_contact_updated_at: util.trg_set_updated_at`

### `procurement.supplier_part` (table)

Commercial conditions of a supplier for a part: MOQ, pack size, lead time (US12).

Rows (demo): **2,643**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `supplier_id` | `integer` | FK → `procurement.supplier`, NN |  | Reference to procurement.supplier. |
| `part_id` | `bigint` | NN |  | Reference to catalog.part. |
| `supplier_part_number` | `character varying(40)` |  |  |  |
| `moq` | `numeric(12,3)` | NN | `1` | Minimum order quantity; must be a multiple of pack_size. |
| `pack_size` | `numeric(12,3)` | NN | `1` | Packaging increment; ordered quantities must be multiples of it. |
| `lead_time_days` | `smallint` | NN |  | Supplier lead time for this part (calendar days). |
| `is_preferred` | `boolean` | NN | `false` | The part's primary supplier (at most one active per part); its lead time is the part's lead time for stage 8 (ADR 0030). |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |
| `archived_at` | `timestamp with time zone` |  |  |  |
| `archived_by` | `uuid` |  |  | User who archived the record (iam.app_user). |
| `is_archived` | `boolean` | NN | `false` | Archived instead of deleted: purchase-order lines refer to it; never primary, offered no more (SS500). |

**Data quality expectations / integrity rules**

- Foreign key `fk_supplier_part_supplier`: `FOREIGN KEY (supplier_id) REFERENCES procurement.supplier(id) ON DELETE RESTRICT`
- Primary key `pk_supplier_part`: `PRIMARY KEY (id)`
- Unique `uq_supplier_part`: `UNIQUE (supplier_id, part_id)`
- Check `ck_supplier_part_archived`: `CHECK (((NOT is_archived) OR (NOT is_preferred)))`
- Check `ck_supplier_part_lead_time`: `CHECK (((lead_time_days >= 1) AND (lead_time_days <= 365)))`
- Check `ck_supplier_part_moq`: `CHECK ((moq > (0)::numeric))`
- Check `ck_supplier_part_moq_pack`: `CHECK ((mod(moq, pack_size) = (0)::numeric))`
- Check `ck_supplier_part_pack`: `CHECK ((pack_size > (0)::numeric))`

**Indexes**

- `ix_supplier_part_part` — `btree (part_id)`
- `pk_supplier_part` — `btree (id)`
- `uq_supplier_part` — `btree (supplier_id, part_id)`
- `uq_supplier_part_preferred` — `btree (part_id) WHERE (is_preferred AND (NOT is_archived))`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_supplier_part_guard: procurement.trg_supplier_part_guard`, `trg_supplier_part_updated_at: util.trg_set_updated_at`

### `procurement.supplier_price` (table)

Supplier purchase price history, append-only: the price at a date is the row with the latest valid_from on or before it (ADR 0030).

Rows (demo): **5,286**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `supplier_part_id` | `bigint` | FK → `procurement.supplier_part`, NN |  | Reference to procurement.supplier_part. |
| `unit_price` | `numeric(12,2)` | NN |  |  |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who entered the price (iam.app_user). |
| `currency_code` | `character(3)` | FK → `ref.currency`, NN | `''::bpchar` | ISO 4217 currency of the price (ref.currency); no conversion. |
| `valid_from` | `date` | NN | `'-infinity'::date` | First day the price applies; it applies until a row with a later valid_from. |

**Data quality expectations / integrity rules**

- Foreign key `fk_supplier_price_currency`: `FOREIGN KEY (currency_code) REFERENCES ref.currency(code)`
- Foreign key `fk_supplier_price_supplier_part`: `FOREIGN KEY (supplier_part_id) REFERENCES procurement.supplier_part(id) ON DELETE CASCADE`
- Primary key `pk_supplier_price`: `PRIMARY KEY (id)`
- Check `ck_supplier_price_amount`: `CHECK ((unit_price > (0)::numeric))`

**Indexes**

- `pk_supplier_price` — `btree (id)`
- `uq_supplier_price_from` — `btree (supplier_part_id, valid_from)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`, `trg_supplier_price_immutable: procurement.trg_supplier_price_immutable`, `trg_supplier_price_new: procurement.trg_supplier_price_new`

### `procurement.supplier_responsible` (table)

Responsible employees of a supplier with their assignment role (ADR 0026); the employee is an id of the Identity module. No role grants rights.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `supplier_id` | `integer` | FK → `procurement.supplier`, NN |  |  |
| `employee_id` | `uuid` | NN |  | Employee (iam.employee); no FK across modules. |
| `assignment_role` | `character varying(30)` | FK → `ref.assignment_role`, NN |  | ref.assignment_role.code for suppliers. |
| `created_at` | `timestamp with time zone` | NN | `now()` |  |
| `created_by` | `uuid` |  |  | User who assigned it. |
| `record_kind` | `character varying(20)` | FK → `ref.assignment_role` | `'supplier'::character varying` | Always 'supplier'; part of the FK to ref.assignment_role. |

**Data quality expectations / integrity rules**

- Foreign key `fk_supplier_responsible_role`: `FOREIGN KEY (record_kind, assignment_role) REFERENCES ref.assignment_role(record_kind, code) ON DELETE RESTRICT`
- Foreign key `fk_supplier_responsible_supplier`: `FOREIGN KEY (supplier_id) REFERENCES procurement.supplier(id) ON DELETE RESTRICT`
- Primary key `pk_supplier_responsible`: `PRIMARY KEY (id)`
- Check `ck_supplier_responsible_kind`: `CHECK (((record_kind)::text = 'supplier'::text))`

**Indexes**

- `ix_supplier_responsible_employee` — `btree (employee_id)`
- `pk_supplier_responsible` — `btree (id)`
- `uq_supplier_responsible` — `btree (supplier_id, employee_id, assignment_role)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_require_write_permission: util.trg_require_write_permission`

### `procurement.v_purchase_order_overview` (view)

WF04: purchase orders with totals, the approval decision stored at submit and the release (module-local, X14; STAGE_7_PLAN 14.12).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `number` | `character varying(20)` |  |  |  |
| `supplier_id` | `integer` |  |  |  |
| `supplier_code` | `character varying(20)` |  |  |  |
| `supplier_name` | `character varying(200)` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `status` | `procurement.po_status` |  |  |  |
| `is_urgent` | `boolean` |  |  |  |
| `total_amount` | `numeric(14,2)` |  |  |  |
| `currency_code` | `character(3)` |  |  |  |
| `line_count` | `bigint` |  |  |  |
| `received_qty` | `numeric` |  |  |  |
| `ordered_qty` | `numeric` |  |  |  |
| `created_by` | `uuid` |  |  |  |
| `approval_required` | `boolean` |  |  |  |
| `approved_by` | `uuid` |  |  |  |
| `release_kind` | `character varying(25)` |  |  |  |
| `released_by` | `uuid` |  |  |  |
| `released_at` | `timestamp with time zone` |  |  |  |
| `created_at` | `timestamp with time zone` |  |  |  |
| `approved_at` | `timestamp with time zone` |  |  |  |
| `expected_arrival_date` | `date` |  |  |  |

### `procurement.v_supplier_contact_masked` (view)

Supplier contacts with masked personal data (name -> initials, e-mail and phone partially hidden) for app_read.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `supplier_id` | `integer` |  |  |  |
| `full_name_masked` | `text` |  |  |  |
| `email_masked` | `text` |  |  |  |
| `phone_masked` | `text` |  |  |  |
| `is_anonymised` | `boolean` |  |  |  |
| `created_at` | `timestamp with time zone` |  |  |  |
| `updated_at` | `timestamp with time zone` |  |  |  |

### `procurement.warehouse_snapshot` (table)

Read-only copy of the Inventory warehouses, fed by WarehouseCatalogChanged. Written only by procurement.apply_warehouses.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id (inventory.warehouse.id); no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Warehouse code, e.g. KLP. |
| `name` | `character varying(120)` | NN |  | Warehouse name. |
| `is_archived` | `boolean` | NN |  | TRUE = archived in Inventory; no new purchase order may use it (SS500). |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_warehouse_snapshot`: `PRIMARY KEY (warehouse_id)`

**Indexes**

- `pk_warehouse_snapshot` — `btree (warehouse_id)`

## 8. Schema `forecast` — Forecasting (ML)

### `forecast.__ef_migrations_history` (table)

Rows (demo): **27**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `forecast.backtest_series` (table)

Per series (hub x demand key) of a training: the method chosen on the validation origins and its scores on the held-out test origins (STAGE_8_PLAN 4.2).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | Model version of the series' demand class. |
| `warehouse_id` | `smallint` | PK, NN |  | Inventory hub id; no cross-module FK. |
| `group_id` | `bigint` | PK, NN |  | Demand key: the series' group (a part id). |
| `demand_class_code` | `character varying(15)` | NN |  | Demand class of the series. |
| `selected_method` | `forecast.forecast_method` | NN |  | Method with the lowest mean validation RMSSE, or the class's best. |
| `by_class_fallback` | `boolean` | NN |  | TRUE when the series had too little history and took its class's best method. |
| `validation_rmsse` | `numeric(10,4)` |  |  | Mean RMSSE of the selected method on the validation origins. |
| `test_rmsse` | `numeric(10,4)` |  |  | Mean RMSSE of the selected method on the test origins. |
| `test_mase` | `numeric(10,4)` |  |  | Mean MASE on the test origins. |
| `test_bias` | `numeric(10,4)` |  |  | Mean scaled bias on the test origins. |
| `fallback_method` | `forecast.forecast_method` |  |  | Best of the eight baselines on the validation origins: what the series serves when its class fails the gate on the served policy (ADR 0034 amendment 6). |
| `sigma_choice` | `numeric(12,4)` |  |  | σ of the selected method: one-step-ahead RMSE on the validation origins, floored at the class median (STAGE_8_PLAN 5.1). |
| `sigma_fallback` | `numeric(12,4)` |  |  | σ of the fallback baseline, likewise: used when the class fails the gate on the served policy. |

**Data quality expectations / integrity rules**

- Foreign key `fk_backtest_series_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_backtest_series`: `PRIMARY KEY (model_version_id, warehouse_id, group_id)`

**Indexes**

- `pk_backtest_series` — `btree (model_version_id, warehouse_id, group_id)`

### `forecast.benchmark_result` (table)

Holdout accuracy of a candidate model and of the 5 benchmarks per demand class (KPI-02: ML must have >= 10% lower RMSSE).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | Reference to forecast.ml_model_version. |
| `method` | `forecast.forecast_method` | PK, NN |  |  |
| `demand_class_code` | `character varying(15)` | PK, FK → `ref.demand_class`, NN |  | Reference to ref.demand_class. |
| `series_count` | `integer` | NN |  |  |
| `rmsse` | `numeric(8,4)` | NN |  |  |
| `mase` | `numeric(8,4)` | NN |  |  |
| `origin_set` | `character varying(10)` | PK, NN | `'validation'::character varying` | Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only; nested = origins 5-6, where the served policy chosen on 1-4 is judged (ADR 0034 amendment 6). |
| `bias` | `numeric(8,4)` |  |  | Series-weighted scaled bias (forecast - actual over the naive scale); positive over-forecasts. |

**Data quality expectations / integrity rules**

- Foreign key `fk_benchmark_result_class`: `FOREIGN KEY (demand_class_code) REFERENCES ref.demand_class(code)`
- Foreign key `fk_benchmark_result_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_benchmark_result`: `PRIMARY KEY (model_version_id, method, demand_class_code, origin_set)`
- Check `ck_benchmark_result_metrics`: `CHECK (((rmsse >= (0)::numeric) AND (mase >= (0)::numeric)))`
- Check `ck_benchmark_result_origin_set`: `CHECK (((origin_set)::text = ANY (ARRAY['validation'::text, 'test'::text, 'nested'::text])))`
- Check `ck_benchmark_result_series`: `CHECK ((series_count > 0))`

**Indexes**

- `ix_benchmark_result_class` — `btree (demand_class_code)`
- `pk_benchmark_result` — `btree (model_version_id, method, demand_class_code, origin_set)`

### `forecast.demand_forecast` (table)

Weekly forecast quantity per run, warehouse and part (ternary relationship run x warehouse x part, plus week).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `forecast_run_id` | `bigint` | PK, FK → `forecast.forecast_run`, NN |  | Reference to forecast.forecast_run. |
| `warehouse_id` | `smallint` | PK, NN |  | Reference to inventory.warehouse_part. |
| `part_id` | `bigint` | PK, NN |  | Reference to inventory.warehouse_part. |
| `week_start` | `date` | PK, NN |  | Monday of the forecast ISO week. |
| `forecast_qty` | `numeric(12,3)` | NN |  |  |
| `base_qty` | `numeric(12,3)` |  |  | Stochastic base: the served method's forecast, split to the part by its 52-week share (STAGE_8_PLAN 5.1); NULL for the demo's synthetic rows. |
| `lower_qty` | `numeric(12,3)` |  |  | Lower bound of the 80 % interval of forecast_qty (the 90 % error quantile of the served methods, floored at zero). |
| `maintenance_qty` | `numeric(12,3)` |  |  | Deterministic maintenance demand from the run's planning snapshot; forecast_qty = base_qty + maintenance_qty. |
| `upper_qty` | `numeric(12,3)` |  |  | Upper bound of the 80 % interval of forecast_qty (the 10 % error quantile); maintenance adds no width. |

**Data quality expectations / integrity rules**

- Foreign key `fk_demand_forecast_run`: `FOREIGN KEY (forecast_run_id) REFERENCES forecast.forecast_run(id) ON DELETE CASCADE`
- Primary key `pk_demand_forecast`: `PRIMARY KEY (forecast_run_id, warehouse_id, part_id, week_start)`
- Check `ck_demand_forecast_interval`: `CHECK (((lower_qty IS NULL) OR ((lower_qty >= (0)::numeric) AND (lower_qty <= upper_qty))))`
- Check `ck_demand_forecast_monday`: `CHECK ((EXTRACT(isodow FROM week_start) = (1)::numeric))`
- Check `ck_demand_forecast_parts`: `CHECK (((base_qty IS NULL) OR ((base_qty >= (0)::numeric) AND (maintenance_qty >= (0)::numeric) AND (forecast_qty = (base_qty + maintenance_qty)))))`
- Check `ck_demand_forecast_qty`: `CHECK ((forecast_qty >= (0)::numeric))`

**Indexes**

- `ix_demand_forecast_part_wh_week` — `btree (part_id, warehouse_id, week_start)`
- `pk_demand_forecast` — `btree (forecast_run_id, warehouse_id, part_id, week_start)`

### `forecast.demand_key_copy` (table)

Read-only copy of the non-trivial rows of Inventory's catalog.v_part_demand_key (ADR 0027 decision 5, ADR 0034), fed by PartDemandKeysChanged; a part without a row maps to itself. Written only by forecast.apply_demand_keys.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | PK, NN |  | Inventory part id; no cross-module FK. |
| `current_part_id` | `bigint` | NN |  | End of the part's supersession chain. |
| `group_id` | `bigint` | NN |  | Interchangeability group of the current part (its smallest part id): the series the demand belongs to. |
| `factor` | `numeric` | NN |  | Units of the current part per unit of the part's demand (product of the chain's scaling factors). |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_key_copy`: `PRIMARY KEY (part_id)`
- Check `ck_demand_key_copy_factor`: `CHECK ((factor > (0)::numeric))`

**Indexes**

- `ix_demand_key_copy_group` — `btree (group_id)`
- `pk_demand_key_copy` — `btree (part_id)`

### `forecast.demand_key_revision` (table)

Newest PartDemandKeysChanged revision applied (one row); an older or repeated event is ignored. Written only by forecast.apply_demand_keys.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN |  | Always 1. |
| `revision` | `bigint` | NN |  | Revision of the applied set. |
| `applied_at` | `timestamp with time zone` | NN | `now()` | Time the revision was applied. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_key_revision`: `PRIMARY KEY (id)`
- Check `ck_demand_key_revision_single`: `CHECK ((id = 1))`

**Indexes**

- `pk_demand_key_revision` — `btree (id)`

### `forecast.demand_week_copy` (table)

Read-only copy of Inventory's weekly demand per hub and part (ADR 0034), fed by DemandWeekChanged; the statistical series is sale + repair, planned kits come from the maintenance projection. Written only by forecast.apply_demand_week.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory hub id; no cross-module FK. |
| `week_start` | `date` | PK, NN |  | Monday of the ISO week (Europe/Vilnius). |
| `part_id` | `bigint` | PK, NN |  | Inventory part id; no cross-module FK. |
| `sale_qty` | `numeric(14,3)` | NN |  | Demand other than service issues: counter sales and imported ERP history. |
| `repair_qty` | `numeric(14,3)` | NN |  | Service issues of repair orders and of parts added beyond a plan's kit. |
| `planned_kit_qty` | `numeric(14,3)` | NN |  | Service issues a maintenance plan's kit prescribes; never part of the statistical series. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_week_copy`: `PRIMARY KEY (warehouse_id, week_start, part_id)`
- Check `ck_demand_week_copy_monday`: `CHECK ((EXTRACT(isodow FROM week_start) = (1)::numeric))`
- Check `ck_demand_week_copy_qty`: `CHECK (((sale_qty >= (0)::numeric) AND (repair_qty >= (0)::numeric) AND (planned_kit_qty >= (0)::numeric)))`

**Indexes**

- `ix_demand_week_copy_part` — `btree (part_id, warehouse_id, week_start)`
- `pk_demand_week_copy` — `btree (warehouse_id, week_start, part_id)`

### `forecast.demand_week_revision` (table)

Newest DemandWeekChanged revision applied per hub x week; an older or repeated event is ignored. Written only by forecast.apply_demand_week.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory hub id; no cross-module FK. |
| `week_start` | `date` | PK, NN |  | Monday of the ISO week (Europe/Vilnius). |
| `revision` | `bigint` | NN |  | Revision of the applied state. |
| `applied_at` | `timestamp with time zone` | NN | `now()` | Time the revision was applied. |

**Data quality expectations / integrity rules**

- Primary key `pk_demand_week_revision`: `PRIMARY KEY (warehouse_id, week_start)`
- Check `ck_demand_week_revision_monday`: `CHECK ((EXTRACT(isodow FROM week_start) = (1)::numeric))`

**Indexes**

- `pk_demand_week_revision` — `btree (warehouse_id, week_start)`

### `forecast.feature_importance` (table)

Permutation feature importance of a model version on the validation rows of its demand class: RMSE rise when a feature is shuffled (STAGE_8_PLAN 15.3).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | Model version. |
| `feature` | `character varying(40)` | PK, NN |  | Feature as the model reads it (a categorical feature is shuffled as a whole). |
| `rank` | `integer` | NN |  | 1 for the most important feature. |
| `rmse_increase` | `numeric(12,4)` | NN |  | Mean rise of the validation RMSE in units over the seeded permutations. |
| `rmse_increase_std` | `numeric(12,4)` | NN |  | Standard deviation of the rise over the permutations. |

**Data quality expectations / integrity rules**

- Foreign key `fk_feature_importance_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_feature_importance`: `PRIMARY KEY (model_version_id, feature)`

**Indexes**

- `pk_feature_importance` — `btree (model_version_id, feature)`

### `forecast.forecast_run` (table)

One execution of the forecasting pipeline (Quartz.NET weekly or user-triggered, horizon 4-12 weeks).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `model_version_id` | `integer` | FK → `forecast.ml_model_version` |  | A class version of the training the run served (every class version of a training shares its model file); NULL until the run has computed. |
| `status` | `forecast.run_status` | NN | `'running'::forecast.run_status` | Workflow status (state machine guarded by trigger). |
| `horizon_weeks` | `smallint` | NN |  |  |
| `first_week` | `date` | NN |  |  |
| `triggered_by` | `character varying(10)` | NN |  |  |
| `requested_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `started_at` | `timestamp with time zone` |  | `now()` | Time the run was first claimed; NULL while it is pending (ADR 0035). |
| `finished_at` | `timestamp with time zone` |  |  | Time of the finished event. |
| `error_message` | `text` |  |  |  |
| `planning_snapshot_id` | `bigint` | FK → `forecast.planning_snapshot` |  | The planning snapshot whose stock and maintenance inputs the run used (ADR 0034 decision 1). |
| `series_count` | `integer` |  |  | Series (hub x demand key) the run forecast. |
| `timings` | `jsonb` |  |  | Phase timings in milliseconds (read, features, inference, plan, write; NFR02, STAGE_8_PLAN 7). |
| `attempts` | `smallint` | NN | `0` | Times the run was claimed; a run interrupted three times is failed (ADR 0035). |
| `lease_expires_at` | `timestamp with time zone` |  |  | When the lease ends unless the worker's heartbeat renews it; an expired lease lets the run be claimed again. |
| `lease_owner` | `character varying(100)` |  |  | The worker that holds the running run's lease (ADR 0035). |
| `requested_at` | `timestamp with time zone` | NN | `now()` | Time the run was requested. |
| `scope` | `character varying(20)` | NN | `'all'::character varying` | What the run covers: all hubs today. At most one pending or running run per scope (uq_forecast_run_active, ADR 0035). |

**Data quality expectations / integrity rules**

- Foreign key `fk_forecast_run_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id)`
- Foreign key `fk_forecast_run_snapshot`: `FOREIGN KEY (planning_snapshot_id) REFERENCES forecast.planning_snapshot(id)`
- Primary key `pk_forecast_run`: `PRIMARY KEY (id)`
- Check `ck_forecast_run_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_forecast_run_error`: `CHECK (((status = 'failed'::forecast.run_status) = (error_message IS NOT NULL)))`
- Check `ck_forecast_run_finished`: `CHECK (((status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status])) = (finished_at IS NULL)))`
- Check `ck_forecast_run_first_week_monday`: `CHECK ((EXTRACT(isodow FROM first_week) = (1)::numeric))`
- Check `ck_forecast_run_horizon`: `CHECK (((horizon_weeks >= 4) AND (horizon_weeks <= 12)))`
- Check `ck_forecast_run_lease`: `CHECK (((status = 'running'::forecast.run_status) = ((lease_owner IS NOT NULL) AND (lease_expires_at IS NOT NULL))))`
- Check `ck_forecast_run_started`: `CHECK (((status = 'pending'::forecast.run_status) = (started_at IS NULL)))`
- Check `ck_forecast_run_timeline`: `CHECK (((finished_at IS NULL) OR (finished_at >= started_at)))`
- Check `ck_forecast_run_trigger`: `CHECK (((triggered_by)::text = ANY ((ARRAY['scheduler'::character varying, 'user'::character varying])::text[])))`
- Check `ck_forecast_run_user`: `CHECK ((((triggered_by)::text = 'scheduler'::text) OR (requested_by IS NOT NULL)))`

**Indexes**

- `ix_forecast_run_latest` — `btree (started_at DESC) WHERE (status = 'succeeded'::forecast.run_status)`
- `ix_forecast_run_model` — `btree (model_version_id)`
- `ix_forecast_run_user` — `btree (requested_by)`
- `pk_forecast_run` — `btree (id)`
- `uq_forecast_run_active` — `btree (scope) WHERE (status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status]))`

### `forecast.hyperparameter_search` (table)

A run of the seeded random search over the FastTree hyperparameters, scored on the validation origins (STAGE_8_PLAN 15.1).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Search id. |
| `seed` | `integer` | NN |  | Seed of the trial draw and of every training. |
| `trial_count` | `integer` | NN |  | Trials run; trial 0 is ADR 0034's set. |
| `chosen_trial` | `integer` |  |  | Trial with the lowest validation RMSSE (ties to fewer trees); NULL while running. |
| `series_count` | `integer` | NN |  | Series the trials were scored on. |
| `started_at` | `timestamp with time zone` | NN |  | When the search started. |
| `finished_at` | `timestamp with time zone` |  |  | When it finished; NULL while running. |

**Data quality expectations / integrity rules**

- Primary key `pk_hyperparameter_search`: `PRIMARY KEY (id)`
- Check `ck_hyperparameter_search_trials`: `CHECK ((trial_count >= 1))`

**Indexes**

- `pk_hyperparameter_search` — `btree (id)`

### `forecast.hyperparameter_trial` (table)

One trial of a hyperparameter search with its scores on the validation origins 1-6 (STAGE_8_PLAN 15.1, 15.15).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `search_id` | `integer` | PK, FK → `forecast.hyperparameter_search`, NN |  | Search. |
| `trial` | `integer` | PK, NN |  | Trial number; 0 is ADR 0034's set. |
| `trees` | `integer` | NN |  | Number of trees. |
| `leaves` | `integer` | NN |  | Leaves per tree. |
| `min_examples_per_leaf` | `integer` | NN |  | Minimum examples per leaf. |
| `learning_rate` | `numeric(8,4)` | NN |  | Learning rate. |
| `tweedie_power` | `numeric(4,2)` | NN |  | Tweedie variance power. |
| `validation_rmsse` | `numeric(10,4)` | NN |  | Series-weighted mean RMSSE on the validation origins. |
| `validation_mase` | `numeric(10,4)` | NN |  | Series-weighted mean MASE on the validation origins. |
| `seconds` | `numeric(10,1)` | NN |  | Time the trial took. |

**Data quality expectations / integrity rules**

- Foreign key `fk_hyperparameter_trial_search`: `FOREIGN KEY (search_id) REFERENCES forecast.hyperparameter_search(id) ON DELETE CASCADE`
- Primary key `pk_hyperparameter_trial`: `PRIMARY KEY (search_id, trial)`

**Indexes**

- `pk_hyperparameter_trial` — `btree (search_id, trial)`

### `forecast.inbox_message` (table)

Integration events already handled by a consumer of this module (idempotent receiver, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `message_id` | `uuid` | PK, NN |  | Id of the handled event. |
| `consumer` | `character varying(300)` | PK, NN |  | Handler that consumed the event. |
| `processed_at` | `timestamp with time zone` | NN | `now()` | Time the event was handled. |

**Data quality expectations / integrity rules**

- Primary key `pk_inbox_message`: `PRIMARY KEY (message_id, consumer)`

**Indexes**

- `pk_inbox_message` — `btree (message_id, consumer)`

### `forecast.interval_calibration` (table)

Error quantiles of the served methods per class version, serving policy and horizon band: the 80 % interval of a forecast run (STAGE_8_PLAN 5.1).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | The class version. |
| `policy` | `character varying(8)` | PK, NN |  | choice = each series' selected method (a class that passed the gate); fallback = each series' best baseline. |
| `band` | `smallint` | PK, NN |  | Horizon band: 1 = weeks 1-4, 2 = 5-8, 3 = 9-12. |
| `lower_error` | `numeric(12,4)` | NN |  | 10 % quantile of forecast - actual. |
| `upper_error` | `numeric(12,4)` | NN |  | 90 % quantile of forecast - actual. |

**Data quality expectations / integrity rules**

- Foreign key `fk_interval_calibration_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_interval_calibration`: `PRIMARY KEY (model_version_id, policy, band)`
- Check `ck_interval_calibration_band`: `CHECK (((band >= 1) AND (band <= 3)))`
- Check `ck_interval_calibration_order`: `CHECK ((lower_error <= upper_error))`
- Check `ck_interval_calibration_policy`: `CHECK (((policy)::text = ANY (ARRAY['choice'::text, 'fallback'::text])))`

**Indexes**

- `pk_interval_calibration` — `btree (model_version_id, policy, band)`

### `forecast.lead_time_default_copy` (table)

Read-only copy of Procurement's default lead time, fed by LeadTimeDefaultChanged. Written only by forecast.apply_lead_time_default.

Rows (demo): **1**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN |  | Always 1: one default. |
| `default_lead_time_days` | `smallint` | NN |  | Default lead time in days. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_lead_time_default_copy`: `PRIMARY KEY (id)`
- Check `ck_lead_time_default_copy_days`: `CHECK (((default_lead_time_days >= 1) AND (default_lead_time_days <= 365)))`
- Check `ck_lead_time_default_copy_single`: `CHECK ((id = 1))`

**Indexes**

- `pk_lead_time_default_copy` — `btree (id)`

### `forecast.learning_curve` (table)

Learning curve of a search's chosen set per tree count: validation RMSSE and RMSE, and RMSE on the training rows (STAGE_8_PLAN 15.1).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `search_id` | `integer` | PK, FK → `forecast.hyperparameter_search`, NN |  | Search. |
| `trees` | `integer` | PK, NN |  | Number of trees. |
| `validation_rmsse` | `numeric(10,4)` | NN |  | Series-weighted mean RMSSE on the validation origins. |
| `training_rmse` | `numeric(12,4)` | NN |  | RMSE on the training rows of the last validation origin, in units. |
| `validation_rmse` | `numeric(12,4)` | NN |  | RMSE on the forecast rows of the last validation origin, in units. |

**Data quality expectations / integrity rules**

- Foreign key `fk_learning_curve_search`: `FOREIGN KEY (search_id) REFERENCES forecast.hyperparameter_search(id) ON DELETE CASCADE`
- Primary key `pk_learning_curve`: `PRIMARY KEY (search_id, trees)`

**Indexes**

- `pk_learning_curve` — `btree (search_id, trees)`

### `forecast.maintenance_backtest` (table)

The maintenance projection made as of each rolling origin against the planned kits that followed, with and without the attach rate (STAGE_8_PLAN 2.3, 14.3): RMSSE, MASE and scaled bias per origin, hub and variant, for the thesis (8l).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `run_id` | `integer` | PK, FK → `forecast.maintenance_backtest_run`, NN |  | Reference to forecast.maintenance_backtest_run. |
| `origin_number` | `smallint` | PK, NN |  | Origin 1-8 of the weekly design; 1-6 validation, 7-8 test. |
| `origin_week` | `date` | NN |  | Monday of the origin week: the snapshot's as-of and the first forecast week. |
| `origin_set` | `character varying(10)` | NN |  | validation or test. |
| `warehouse_id` | `smallint` | PK, NN |  | Hub; no cross-module FK. |
| `variant` | `character varying(12)` | PK, NN |  | uncalibrated or attach_rate. |
| `rmsse` | `numeric(10,4)` |  |  | Mean RMSSE over the scored series; NULL when none had a scale. |
| `mase` | `numeric(10,4)` |  |  | Mean MASE over the scored series. |
| `bias` | `numeric(10,4)` |  |  | Mean scaled bias (positive over-forecasts). |
| `series_scored` | `integer` | NN |  | Parts scored (a planned kit before the origin gives the scale). |
| `weeks_scored` | `integer` | NN |  | Planned-kit weeks scored: series x horizon. |
| `snapshot_id` | `bigint` | FK → `forecast.planning_snapshot`, NN |  | The backtest snapshot the projection came from. |

**Data quality expectations / integrity rules**

- Foreign key `fk_maintenance_backtest_run`: `FOREIGN KEY (run_id) REFERENCES forecast.maintenance_backtest_run(id) ON DELETE CASCADE`
- Foreign key `fk_maintenance_backtest_snapshot`: `FOREIGN KEY (snapshot_id) REFERENCES forecast.planning_snapshot(id) ON DELETE RESTRICT`
- Primary key `pk_maintenance_backtest`: `PRIMARY KEY (run_id, origin_number, warehouse_id, variant)`
- Check `ck_maintenance_backtest_origin_set`: `CHECK (((origin_set)::text = ANY ((ARRAY['validation'::character varying, 'test'::character varying])::text[])))`
- Check `ck_maintenance_backtest_scored`: `CHECK (((series_scored >= 0) AND (weeks_scored >= 0) AND ((series_scored = 0) = (rmsse IS NULL))))`
- Check `ck_maintenance_backtest_variant`: `CHECK (((variant)::text = ANY ((ARRAY['uncalibrated'::character varying, 'attach_rate'::character varying])::text[])))`

**Indexes**

- `pk_maintenance_backtest` — `btree (run_id, origin_number, warehouse_id, variant)`

### `forecast.maintenance_backtest_run` (table)

A run of the maintenance projection's backtest at the base's rolling origins (STAGE_8_PLAN 2.3, 14.3).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Run id. |
| `first_week` | `date` | NN |  | First week of the 104-week window the origins index. |
| `started_at` | `timestamp with time zone` | NN |  | When the run asked for its snapshots. |
| `finished_at` | `timestamp with time zone` |  |  | When its results were stored; NULL while running or after a failure. |

**Data quality expectations / integrity rules**

- Primary key `pk_maintenance_backtest_run`: `PRIMARY KEY (id)`

**Indexes**

- `pk_maintenance_backtest_run` — `btree (id)`

### `forecast.ml_model_artifact` (table)

Trained ML.NET models (ADR 0034 amendment 4): the zip of a model version with its hash over the zip's entries; written by the training job in the version's transaction, loaded only if the hash matches.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | Reference to forecast.ml_model_version. |
| `content` | `bytea` | NN |  | The ML.NET model zip. |
| `sha256` | `character(64)` | NN |  | SHA-256 over the zip's entry names and contents in name order (not the container, whose timestamps change). |
| `size_bytes` | `integer` | NN |  | Size of the zip in bytes. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the model was stored. |

**Data quality expectations / integrity rules**

- Foreign key `fk_ml_model_artifact_version`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_ml_model_artifact`: `PRIMARY KEY (model_version_id)`
- Check `ck_ml_model_artifact_sha`: `CHECK ((sha256 ~ '^[0-9a-f]{64}$'::text))`
- Check `ck_ml_model_artifact_size`: `CHECK (((size_bytes > 0) AND (size_bytes = octet_length(content))))`

**Indexes**

- `pk_ml_model_artifact` — `btree (model_version_id)`

### `forecast.ml_model_version` (table)

Versioned ML / benchmark models. A candidate is promoted to active only if it beats the best benchmark (forecast.promote_model).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `integer` | PK, NN, ID | `identity` | Surrogate primary key. |
| `algorithm` | `forecast.forecast_method` | NN |  |  |
| `version_label` | `character varying(30)` | NN |  |  |
| `demand_class_code` | `character varying(15)` | FK → `ref.demand_class` |  | Reference to ref.demand_class. |
| `status` | `forecast.model_status` | NN | `'training'::forecast.model_status` | Workflow status (state machine guarded by trigger). |
| `training_from` | `date` | NN |  |  |
| `training_to` | `date` | NN |  |  |
| `holdout_from` | `date` | NN |  |  |
| `holdout_to` | `date` | NN |  |  |
| `rmsse` | `numeric(8,4)` |  |  | Root mean squared scaled error on the holdout period (KPI-02 metric). |
| `mase` | `numeric(8,4)` |  |  | Mean absolute scaled error on the holdout period. |
| `mae` | `numeric(12,4)` |  |  |  |
| `rmse` | `numeric(12,4)` |  |  |  |
| `hyperparameters` | `jsonb` | NN | `'{}'::jsonb` | Algorithm-specific settings as a JSON object, e.g. {"numberOfTrees":200,"numberOfLeaves":31,"learningRate":0.1}. |
| `artifact_uri` | `character varying(500)` |  |  | Location of the serialised ML.NET model (.zip) in Azure Blob Storage. |
| `artifact_sha256` | `character(64)` |  |  |  |
| `trained_at` | `timestamp with time zone` |  |  | Time of the trained event. |
| `promoted_at` | `timestamp with time zone` |  |  | Time of the promoted event. |
| `retired_at` | `timestamp with time zone` |  |  | Time of the retired event. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `is_pinned` | `boolean` | NN | `false` | Pinned: the artefact is never deleted by the retention rule (ADR 0034 amendment 4); set with Forecasting.Model.Manage. |
| `pinned_at` | `timestamp with time zone` |  |  | When the model was pinned. |
| `pinned_by` | `uuid` |  |  | Who pinned the model; no cross-module FK. |
| `data_sha256` | `character(64)` |  |  | SHA-256 of the training snapshot: the ordered series, the window and the demand-key revision (15.7). |
| `git_commit` | `character varying(40)` |  |  | Commit the training code was built from (STAGE_8_PLAN 15.7); NULL when the build had no git history. |
| `seed` | `integer` |  |  | Seed of the training (15.7); the same commit, data and seed give the same model hash. |

**Data quality expectations / integrity rules**

- Foreign key `fk_ml_model_version_class`: `FOREIGN KEY (demand_class_code) REFERENCES ref.demand_class(code)`
- Primary key `pk_ml_model_version`: `PRIMARY KEY (id)`
- Unique `uq_ml_model_version_label`: `UNIQUE (algorithm, version_label)`
- Check `ck_ml_model_version_active`: `CHECK (((status <> 'active'::forecast.model_status) OR (promoted_at IS NOT NULL)))`
- Check `ck_ml_model_version_artifact`: `CHECK (((algorithm <> 'fasttree'::forecast.forecast_method) OR (status = 'training'::forecast.model_status) OR (artifact_uri IS NOT NULL)))`
- Check `ck_ml_model_version_chronological_holdout`: `CHECK (((holdout_from > training_to) AND (holdout_to >= holdout_from)))`
- Check `ck_ml_model_version_evaluated`: `CHECK (((status = ANY (ARRAY['training'::forecast.model_status, 'rejected'::forecast.model_status])) OR ((rmsse IS NOT NULL) AND (trained_at IS NOT NULL))))`
- Check `ck_ml_model_version_hyperparameters`: `CHECK ((jsonb_typeof(hyperparameters) = 'object'::text))`
- Check `ck_ml_model_version_label`: `CHECK (((version_label)::text ~ '^v\d+\.\d+(\.\d+)?$'::text))`
- Check `ck_ml_model_version_metrics`: `CHECK ((((rmsse IS NULL) OR (rmsse >= (0)::numeric)) AND ((mase IS NULL) OR (mase >= (0)::numeric)) AND ((mae IS NULL) OR (mae >= (0)::numeric)) AND ((rmse IS NULL) OR (rmse >= (0)::numeric))))`
- Check `ck_ml_model_version_sha`: `CHECK (((artifact_sha256 IS NULL) OR (artifact_sha256 ~ '^[0-9a-f]{64}$'::text)))`
- Check `ck_ml_model_version_training`: `CHECK ((training_to > training_from))`

**Indexes**

- `ix_ml_model_version_class` — `btree (demand_class_code)`
- `pk_ml_model_version` — `btree (id)`
- `uq_ml_model_version_label` — `btree (algorithm, version_label)`
- `uq_ml_model_version_one_active` — `btree (COALESCE(demand_class_code, '*'::character varying)) WHERE (status = 'active'::forecast.model_status)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_model_status_guard: forecast.trg_model_status_guard`

### `forecast.outbox_message` (table)

Integration events of this module waiting for delivery (transactional outbox, ADR 0003).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `uuid` | PK, NN |  | Event id; receivers deduplicate by it. |
| `occurred_at` | `timestamp with time zone` | NN |  | Time the event occurred. |
| `type` | `character varying(300)` | NN |  | CLR type of the event (Namespace.Type, Assembly). |
| `payload` | `jsonb` | NN |  | Event serialized as a JSON object. |
| `processed_at` | `timestamp with time zone` |  |  | Time the event was delivered to every consumer; NULL = pending. |
| `attempts` | `integer` | NN | `0` | Failed delivery attempts so far. |
| `error` | `character varying(2000)` |  |  | Last delivery error, if any. |
| `exhausted_at` | `timestamp with time zone` |  |  | Time the event ran out of delivery attempts and was parked for an operator; NULL = still being delivered. |
| `next_attempt_at` | `timestamp with time zone` |  |  | Earliest time of the next delivery attempt after a failure (exponential back-off); NULL = now. |
| `trace_parent` | `character varying(64)` |  |  | W3C traceparent of the request that raised the event; the publish span links to it. NULL outside a trace. |

**Data quality expectations / integrity rules**

- Primary key `pk_outbox_message`: `PRIMARY KEY (id)`
- Check `ck_outbox_message_attempts`: `CHECK ((attempts >= 0))`
- Check `ck_outbox_message_payload`: `CHECK ((jsonb_typeof(payload) = 'object'::text))`

**Indexes**

- `ix_outbox_message_exhausted` — `btree (exhausted_at) WHERE ((exhausted_at IS NOT NULL) AND (processed_at IS NULL))`
- `ix_outbox_message_pending` — `btree (occurred_at) WHERE ((processed_at IS NULL) AND (exhausted_at IS NULL))`
- `pk_outbox_message` — `btree (id)`

### `forecast.part_snapshot` (table)

Read-only copy of Inventory's catalogue parts (MODULE_MAPPING X17, ADR 0034), fed by PartCatalogChanged, newest event per part wins; the brand id scopes decisions. Written only by forecast.apply_parts.

Rows (demo): **2,032**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | PK, NN |  | Inventory part id; no cross-module FK. |
| `brand_id` | `smallint` |  |  | Inventory brand id; NULL until an event that carries it arrives. |
| `brand_code` | `character varying(10)` | NN |  | Brand code. |
| `oem_part_number` | `character varying(40)` | NN |  | OEM part number. |
| `description` | `character varying(300)` | NN |  | Part description. |
| `unit_of_measure` | `character varying(10)` | NN |  | Unit of measure code. |
| `is_active` | `boolean` | NN |  | False for an archived part. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event the row came from; an older event is ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time the row was last applied. |
| `category_code` | `character varying(30)` |  |  | Part category code (a feature of the model, PR 8f2a); NULL until an event that carries it arrives. |

**Data quality expectations / integrity rules**

- Primary key `pk_part_snapshot`: `PRIMARY KEY (part_id)`

**Indexes**

- `ix_part_snapshot_brand` — `btree (brand_id)`
- `pk_part_snapshot` — `btree (part_id)`

### `forecast.planning_policy` (table)

The planning policy of the forecast runs (one row): the service level, the review period and the horizon.

Rows (demo): **1**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `smallint` | PK, NN |  | Always 1: the table holds the one policy (the audit trail names the record by it). |
| `service_level` | `numeric(4,3)` | NN |  | Target cycle service level (0.800-0.999): the probability of no stock-out within a cover period; z follows from it. |
| `review_weeks` | `smallint` | NN |  | Review period R in weeks: the time until the next forecast run, covered by the order-up-to level. |
| `horizon_weeks` | `smallint` | NN |  | Forecast horizon of a run in weeks (4-12). |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change (maintained by trigger). |

**Data quality expectations / integrity rules**

- Primary key `pk_planning_policy`: `PRIMARY KEY (id)`
- Check `ck_planning_policy_horizon_weeks`: `CHECK (((horizon_weeks >= 4) AND (horizon_weeks <= 12)))`
- Check `ck_planning_policy_review_weeks`: `CHECK (((review_weeks >= 1) AND (review_weeks <= 4)))`
- Check `ck_planning_policy_service_level`: `CHECK (((service_level >= 0.800) AND (service_level <= 0.999)))`
- Check `ck_planning_policy_single_row`: `CHECK ((id = 1))`

**Indexes**

- `pk_planning_policy` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`, `trg_planning_policy_updated_at: util.trg_set_updated_at`, `trg_require_write_permission: util.trg_require_write_permission`

### `forecast.planning_snapshot` (table)

A planning snapshot asked of Inventory (stock) and Fleet (maintenance) by PlanningSnapshotRequested (STAGE_8_PLAN 2.2); complete when every hub active at the request has answered, timed out after 10 minutes with the missing answers named.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Snapshot id, carried by the request and every answer. |
| `as_of` | `timestamp with time zone` | NN |  | The moment the inputs describe (a past rolling origin for a backtest snapshot). |
| `horizon_weeks` | `smallint` | NN |  | Weeks the maintenance projection covers. |
| `is_backtest` | `boolean` | NN |  | TRUE for a backtest snapshot: maintenance only, no stock answer. |
| `expected_hubs` | `smallint[]` | NN |  | Hubs active in the warehouse copy at the request; each must answer. |
| `status` | `character varying(10)` | NN |  | awaiting, complete or timed_out. |
| `requested_at` | `timestamp with time zone` | NN |  | When the snapshot was asked for; the timeout counts from here. |
| `finished_at` | `timestamp with time zone` |  |  | When it was found complete or timed out. |
| `missing` | `text` |  |  | The answers still missing at the timeout, e.g. 'KLP (stock)'. |

**Data quality expectations / integrity rules**

- Primary key `pk_planning_snapshot`: `PRIMARY KEY (id)`
- Check `ck_planning_snapshot_finished`: `CHECK ((((status)::text = 'awaiting'::text) = (finished_at IS NULL)))`
- Check `ck_planning_snapshot_horizon`: `CHECK (((horizon_weeks >= 1) AND (horizon_weeks <= 52)))`
- Check `ck_planning_snapshot_missing`: `CHECK ((((status)::text = 'timed_out'::text) = (missing IS NOT NULL)))`
- Check `ck_planning_snapshot_status`: `CHECK (((status)::text = ANY ((ARRAY['awaiting'::character varying, 'complete'::character varying, 'timed_out'::character varying])::text[])))`

**Indexes**

- `ix_planning_snapshot_awaiting` — `btree (requested_at) WHERE ((status)::text = 'awaiting'::text)`
- `pk_planning_snapshot` — `btree (id)`

### `forecast.policy_gate` (table)

The gate on the served per-series policy of a class version (ADR 0034 amendment 6): chosen on validation origins 1-4, judged on 5-6 against the best of the BA's five.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `model_version_id` | `integer` | PK, FK → `forecast.ml_model_version`, NN |  | The class version the gate decides. |
| `series_count` | `integer` | NN |  | Series of the class scored on origins 5-6: the base of the policy's figure (two origins of 12 weeks each). |
| `policy_rmsse` | `numeric(10,4)` | NN |  | Mean RMSSE on origins 5-6 of each series' method chosen on origins 1-4. |
| `served_share` | `numeric(5,4)` | NN |  | Share of the class's series whose method chosen on origins 1-6 uses the model (alone or in the TSB + model mean): served after a pass. |
| `benchmark_method` | `forecast.forecast_method` |  |  | The best of the BA's five on origins 5-6 (set by promote_policy). |
| `benchmark_rmsse` | `numeric(10,4)` |  |  | Its mean RMSSE on origins 5-6 (set by promote_policy). |
| `passed` | `boolean` |  |  | TRUE when the policy is at least 10 % below the benchmark: the class serves each series' choice; else each series' best baseline. |
| `model_passed` | `boolean` |  |  | The standalone model's own gate on validation origins 1-6 (the rule of promote_model), information only. |

**Data quality expectations / integrity rules**

- Foreign key `fk_policy_gate_model`: `FOREIGN KEY (model_version_id) REFERENCES forecast.ml_model_version(id) ON DELETE CASCADE`
- Primary key `pk_policy_gate`: `PRIMARY KEY (model_version_id)`
- Check `ck_policy_gate_decided`: `CHECK (((passed IS NULL) = (benchmark_rmsse IS NULL)))`
- Check `ck_policy_gate_rmsse`: `CHECK (((policy_rmsse >= (0)::numeric) AND ((benchmark_rmsse IS NULL) OR (benchmark_rmsse >= (0)::numeric))))`
- Check `ck_policy_gate_series`: `CHECK ((series_count > 0))`
- Check `ck_policy_gate_share`: `CHECK (((served_share >= (0)::numeric) AND (served_share <= (1)::numeric)))`

**Indexes**

- `pk_policy_gate` — `btree (model_version_id)`

### `forecast.prediction_try` (table)

One row per call of POST /api/v1/forecasting/predictions (8g2d): who, when, the number of weeks, the class and the method served; never the series. Written only by forecast.record_prediction_try; rows older than 90 days are purged by the forecast run.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `user_id` | `uuid` | NN |  | The user who tried the series (iam.app_user); no cross-module FK. |
| `tried_at` | `timestamp with time zone` | NN | `now()` | Time of the call. |
| `weeks` | `smallint` | NN |  | Number of weeks of history sent (1 to 260). |
| `demand_class_code` | `character varying(20)` | NN |  | Demand class of the series (SBC: SMOOTH, ERRATIC, INTERMITTENT, LUMPY). |
| `method` | `forecast.forecast_method` | NN |  | The method that served the forecast. |
| `model_compared` | `boolean` | NN |  | Whether the model's forecast was shown beside it for comparison. |

**Data quality expectations / integrity rules**

- Primary key `pk_prediction_try`: `PRIMARY KEY (id)`
- Check `ck_prediction_try_class`: `CHECK (((demand_class_code)::text = ANY (ARRAY['SMOOTH'::text, 'ERRATIC'::text, 'INTERMITTENT'::text, 'LUMPY'::text])))`
- Check `ck_prediction_try_weeks`: `CHECK (((weeks >= 1) AND (weeks <= 260)))`

**Indexes**

- `ix_prediction_try_tried_at` — `btree (tried_at)`
- `pk_prediction_try` — `btree (id)`

### `forecast.primary_supplier_copy` (table)

Read-only copy of each part's primary supplier and lead time in Procurement, fed by PrimarySupplierChanged. Written only by forecast.apply_primary_suppliers.

Rows (demo): **2,032**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `part_id` | `bigint` | PK, NN |  | Inventory part id; no cross-module FK. |
| `supplier_id` | `integer` |  |  | Procurement supplier id of the primary supplier; NULL = none. |
| `lead_time_days` | `smallint` |  |  | Lead time of the primary supplier in days; NULL = none (the default applies). |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the row; older events are ignored. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |
| `currency_code` | `character(3)` |  |  | Currency of unit_price (ISO 4217). |
| `moq` | `numeric(12,3)` |  |  | Minimum order quantity of the primary supplier (PR 8c2b); NULL = none or not yet stated. |
| `pack_size` | `numeric(12,3)` |  |  | Pack size of the primary supplier (PR 8c2b); NULL = none or not yet stated. |
| `unit_price` | `numeric(12,2)` |  |  | Price of the primary supplier in effect when the event was written, an estimate for the recommendation (PR 8c2b, ADR 0030); NULL = no price in effect. |

**Data quality expectations / integrity rules**

- Primary key `pk_primary_supplier_copy`: `PRIMARY KEY (part_id)`
- Check `ck_primary_supplier_copy_lead_time`: `CHECK (((lead_time_days IS NULL) OR ((lead_time_days >= 1) AND (lead_time_days <= 365))))`

**Indexes**

- `pk_primary_supplier_copy` — `btree (part_id)`

### `forecast.recommendation` (table)

Explainable transfer / purchase proposal. Stores every driver of the calculation (NFR08) and the human decision (KPI-04).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `forecast_run_id` | `bigint` | FK → `forecast.forecast_run`, NN |  | Reference to forecast.forecast_run. |
| `kind` | `forecast.recommendation_kind` | NN |  |  |
| `warehouse_id` | `smallint` | NN |  | Reference to inventory.warehouse_part. |
| `part_id` | `bigint` | NN |  | Reference to inventory.warehouse_part. |
| `donor_warehouse_id` | `smallint` |  |  | Reference to inventory.warehouse. |
| `supplier_id` | `integer` |  |  | Reference to procurement.supplier. |
| `base_demand_qty` | `numeric(12,3)` | NN |  | NFR08 (a): ML forecast over the horizon. |
| `maintenance_demand_qty` | `numeric(12,3)` | NN |  | NFR08 (b): planned maintenance demand not yet reserved. |
| `lead_time_buffer_qty` | `numeric(12,3)` | NN |  | NFR08 (c): demand expected during the replenishment lead time. |
| `safety_stock_qty` | `numeric(12,3)` | NN |  | NFR08 (d): safety stock of the hub. |
| `available_qty` | `numeric(12,3)` | NN |  |  |
| `in_transit_qty` | `numeric(12,3)` | NN |  |  |
| `net_position_qty` | `numeric(12,3)` | NN |  | Available + in transit - (a + b + c + d); negative = shortage. |
| `recommended_qty` | `numeric(12,3)` | NN |  |  |
| `estimated_cost_eur` | `numeric(12,2)` |  |  | Cost of the proposal: the route's transport cost, or quantity x the supplier's EUR price; NULL when the price is unknown (8h). |
| `alternative_cost_eur` | `numeric(12,2)` |  |  | Cost of the alternative (e.g. emergency supplier order EUR 280 vs. transfer EUR 45, UC01 step 9). |
| `status` | `forecast.recommendation_status` | NN | `'open'::forecast.recommendation_status` | Workflow status (state machine guarded by trigger). |
| `final_qty` | `numeric(12,3)` |  |  | Quantity decided by the user (KPI-04: accepted when equal to recommended_qty). |
| `decided_by` | `uuid` |  |  | User who performed the step (iam.app_user). |
| `decided_at` | `timestamp with time zone` |  |  | Time of the decided event. |
| `decision_reason` | `character varying(300)` |  |  |  |
| `transfer_order_id` | `bigint` |  |  | Reference to inventory.transfer_order. |
| `purchase_order_id` | `bigint` |  |  | Reference to procurement.purchase_order. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the record was created. |
| `moq` | `numeric(12,3)` |  |  | A purchase's minimum order quantity from the primary supplier's terms as of the run. |
| `no_supplier` | `boolean` | NN | `false` | A purchase with no primary supplier for the part: flagged and kept (STAGE_8_PLAN 5.3). |
| `pack_size` | `numeric(12,3)` |  |  | A purchase's pack size: the quantity is rounded up to whole packs. |
| `shortage_qty` | `numeric(12,3)` |  |  | The hub's shortage, ceil(-net), that the proposal covers in whole or part (8h, STAGE_8_PLAN 5.3); NULL for proposals before 8h. |
| `transit_hours` | `numeric(6,2)` |  |  | A transfer's route transit time as of the run (at most 24 h, US10). |
| `unit_price_eur` | `numeric(12,4)` |  |  | The primary supplier's unit price in EUR as of the run; NULL when unknown or in another currency. |
| `decided_in_batch` | `boolean` | NN | `false` | Accepted together with others in a batch (#657); false for an individual decision. KPI-04 counts both and shows the individual ones apart. |

**Data quality expectations / integrity rules**

- Foreign key `fk_recommendation_run`: `FOREIGN KEY (forecast_run_id) REFERENCES forecast.forecast_run(id) ON DELETE CASCADE`
- Primary key `pk_recommendation`: `PRIMARY KEY (id)`
- Check `ck_recommendation_accepted`: `CHECK (((status <> 'accepted'::forecast.recommendation_status) OR (final_qty = recommended_qty)))`
- Check `ck_recommendation_batch`: `CHECK (((NOT decided_in_batch) OR ((status = 'accepted'::forecast.recommendation_status) AND (kind = 'purchase'::forecast.recommendation_kind))))`
- Check `ck_recommendation_cost`: `CHECK (((estimated_cost_eur >= (0)::numeric) AND ((alternative_cost_eur IS NULL) OR (alternative_cost_eur >= (0)::numeric))))`
- Check `ck_recommendation_decided`: `CHECK (((status = ANY (ARRAY['open'::forecast.recommendation_status, 'expired'::forecast.recommendation_status])) = (decided_at IS NULL)))`
- Check `ck_recommendation_drivers`: `CHECK (((base_demand_qty >= (0)::numeric) AND (maintenance_demand_qty >= (0)::numeric) AND (lead_time_buffer_qty >= (0)::numeric) AND (safety_stock_qty >= (0)::numeric) AND (available_qty >= (0)::numeric) AND (in_transit_qty >= (0)::numeric)))`
- Check `ck_recommendation_final_qty`: `CHECK (((status <> ALL (ARRAY['accepted'::forecast.recommendation_status, 'overridden'::forecast.recommendation_status])) OR ((final_qty > (0)::numeric) AND (decided_by IS NOT NULL))))`
- Check `ck_recommendation_kind_purchase`: `CHECK (((kind <> 'purchase'::forecast.recommendation_kind) OR (((supplier_id IS NOT NULL) <> no_supplier) AND (donor_warehouse_id IS NULL))))`
- Check `ck_recommendation_kind_transfer`: `CHECK (((kind <> 'transfer'::forecast.recommendation_kind) OR ((donor_warehouse_id IS NOT NULL) AND (supplier_id IS NULL) AND (donor_warehouse_id <> warehouse_id))))`
- Check `ck_recommendation_net_position`: `CHECK ((net_position_qty = ((available_qty + in_transit_qty) - (((base_demand_qty + maintenance_demand_qty) + lead_time_buffer_qty) + safety_stock_qty))))`
- Check `ck_recommendation_no_supplier`: `CHECK (((NOT no_supplier) OR (kind = 'purchase'::forecast.recommendation_kind)))`
- Check `ck_recommendation_override`: `CHECK (((status <> ALL (ARRAY['overridden'::forecast.recommendation_status, 'rejected'::forecast.recommendation_status])) OR (decision_reason IS NOT NULL)))`
- Check `ck_recommendation_override_qty`: `CHECK (((status <> 'overridden'::forecast.recommendation_status) OR (final_qty <> recommended_qty)))`
- Check `ck_recommendation_qty`: `CHECK ((recommended_qty > (0)::numeric))`

**Indexes**

- `ix_recommendation_decided_by` — `btree (decided_by)`
- `ix_recommendation_donor` — `btree (donor_warehouse_id) WHERE (donor_warehouse_id IS NOT NULL)`
- `ix_recommendation_open` — `btree (kind, created_at) WHERE (status = 'open'::forecast.recommendation_status)`
- `ix_recommendation_po` — `btree (purchase_order_id) WHERE (purchase_order_id IS NOT NULL)`
- `ix_recommendation_run` — `btree (forecast_run_id)`
- `ix_recommendation_supplier` — `btree (supplier_id) WHERE (supplier_id IS NOT NULL)`
- `ix_recommendation_transfer` — `btree (transfer_order_id) WHERE (transfer_order_id IS NOT NULL)`
- `ix_recommendation_wh_part` — `btree (warehouse_id, part_id)`
- `pk_recommendation` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`

### `forecast.route_copy` (table)

Read-only copy of Inventory's active routes (ADR 0034), replaced per origin warehouse by an event that states them. Written only by forecast.apply_warehouses.

Rows (demo): **42**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `from_warehouse_id` | `smallint` | PK, NN |  | Origin warehouse. |
| `to_warehouse_id` | `smallint` | PK, NN |  | Destination warehouse. |
| `distance_km` | `numeric(6,1)` | NN |  | Road distance in km. |
| `transit_hours` | `numeric(5,1)` | NN |  | Transit time in hours. |
| `transport_cost_eur` | `numeric(10,2)` | NN |  | Transport cost per shipment in EUR. |

**Data quality expectations / integrity rules**

- Primary key `pk_route_copy`: `PRIMARY KEY (from_warehouse_id, to_warehouse_id)`

**Indexes**

- `pk_route_copy` — `btree (from_warehouse_id, to_warehouse_id)`

### `forecast.run_issue` (table)

Per forecast run: the series it skipped because of invalid or unknown input, and a fallback from a missing or corrupt model file, each with a code (STAGE_8_PLAN 15.8). Written only by the run (app_ml).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `forecast_run_id` | `bigint` | PK, FK → `forecast.forecast_run`, NN |  | The forecast run. |
| `issue_no` | `integer` | PK, NN |  | Number of the issue within its run, from 1. |
| `code` | `character varying(20)` | NN |  | NEGATIVE_QUANTITY, MISSING_QUANTITY, EMPTY_SERIES, UNKNOWN_HUB, UNKNOWN_PART and UNKNOWN_KEY_PART skip a series; MODEL_UNAVAILABLE: the series the model would serve took their best baseline. |
| `warehouse_id` | `smallint` |  |  | Inventory hub id of the series; no cross-module FK; NULL for MODEL_UNAVAILABLE. |
| `part_id` | `bigint` |  |  | The unknown part (UNKNOWN_PART, UNKNOWN_KEY_PART); no cross-module FK. |
| `group_id` | `bigint` |  |  | Demand key of the series; no cross-module FK. |
| `detail` | `character varying(500)` | NN |  | What was found and what the run did, in plain language. |
| `created_at` | `timestamp with time zone` | NN | `now()` | Time the issue was recorded. |

**Data quality expectations / integrity rules**

- Foreign key `fk_run_issue_run`: `FOREIGN KEY (forecast_run_id) REFERENCES forecast.forecast_run(id) ON DELETE CASCADE`
- Primary key `pk_run_issue`: `PRIMARY KEY (forecast_run_id, issue_no)`
- Check `ck_run_issue_code`: `CHECK (((code)::text = ANY (ARRAY['NEGATIVE_QUANTITY'::text, 'MISSING_QUANTITY'::text, 'EMPTY_SERIES'::text, 'UNKNOWN_HUB'::text, 'UNKNOWN_PART'::text, 'UNKNOWN_KEY_PART'::text, 'MODEL_UNAVAILABLE'::text])))`
- Check `ck_run_issue_no`: `CHECK ((issue_no >= 1))`

**Indexes**

- `pk_run_issue` — `btree (forecast_run_id, issue_no)`

### `forecast.series_plan` (table)

Per forecast run, hub and part: the served method, sigma, lead time and policy, safety stock, reorder point and the NFR08 drivers (STAGE_8_PLAN 5.1-5.2).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `forecast_run_id` | `bigint` | PK, FK → `forecast.forecast_run`, NN |  | The forecast run. |
| `warehouse_id` | `smallint` | PK, NN |  | Inventory hub id; no cross-module FK. |
| `part_id` | `bigint` | PK, NN |  | Part id; no cross-module FK. |
| `group_id` | `bigint` |  |  | Demand key of the series that served the part; NULL for a part with maintenance demand only. |
| `pooled` | `boolean` | NN |  | TRUE when the series pools several parts (ADR 0027). |
| `method` | `character varying(15)` |  |  | The served method (forecast_method's names); NULL for maintenance only. |
| `demand_class_code` | `character varying(15)` |  |  | Demand class of the series. |
| `mean_weekly_demand` | `numeric(12,3)` | NN |  | Mean weekly total forecast (base + maintenance) over the lead time. |
| `sigma` | `numeric(12,3)` | NN |  | σ: the series' one-step RMSE floored at its class median, scaled by the part's share. |
| `lead_time_weeks` | `numeric(12,3)` | NN |  | Lead time L in weeks. |
| `lead_time_source` | `character varying(8)` | NN |  | supplier = the primary supplier's lead time; default = the dealer's default; none = no lead time known yet. |
| `z` | `numeric(5,3)` | NN |  | Safety factor of the policy's service level. |
| `review_weeks` | `smallint` | NN |  | Review period R of the policy. |
| `safety_stock_qty` | `numeric(12,3)` | NN |  | SS = z · σ · √(L + R), or the planner's level (safety_stock_source = planner). |
| `safety_stock_source` | `character varying(8)` | NN |  | computed, or planner when a planner set the level (STAGE_8_PLAN 14.2). |
| `reorder_point_qty` | `numeric(12,3)` | NN |  | ROP = mean weekly demand · L + SS. |
| `base_over_review` | `numeric(12,3)` | NN |  | (a) base demand over R. |
| `maintenance_over_cover` | `numeric(12,3)` | NN |  | (b) maintenance demand over R + L. |
| `lead_time_buffer` | `numeric(12,3)` | NN |  | (c) base demand over L. |

**Data quality expectations / integrity rules**

- Foreign key `fk_series_plan_run`: `FOREIGN KEY (forecast_run_id) REFERENCES forecast.forecast_run(id) ON DELETE CASCADE`
- Primary key `pk_series_plan`: `PRIMARY KEY (forecast_run_id, warehouse_id, part_id)`
- Check `ck_series_plan_lead_time_source`: `CHECK (((lead_time_source)::text = ANY (ARRAY['supplier'::text, 'default'::text, 'none'::text])))`
- Check `ck_series_plan_quantities`: `CHECK (((mean_weekly_demand >= (0)::numeric) AND (sigma >= (0)::numeric) AND (lead_time_weeks >= (0)::numeric) AND (safety_stock_qty >= (0)::numeric) AND (reorder_point_qty >= (0)::numeric) AND (base_over_review >= (0)::numeric) AND (maintenance_over_cover >= (0)::numeric) AND (lead_time_buffer >= (0)::numeric)))`
- Check `ck_series_plan_review`: `CHECK (((review_weeks >= 1) AND (review_weeks <= 4)))`
- Check `ck_series_plan_safety_stock_source`: `CHECK (((safety_stock_source)::text = ANY (ARRAY['computed'::text, 'planner'::text])))`

**Indexes**

- `pk_series_plan` — `btree (forecast_run_id, warehouse_id, part_id)`

### `forecast.snapshot_answer` (table)

Each hub's answer to a planning snapshot per source (stock, maintenance). Written only by forecast.apply_stock_positions (and the maintenance twin of 8g1b).

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `snapshot_id` | `bigint` | PK, FK → `forecast.planning_snapshot`, NN |  | Reference to forecast.planning_snapshot. |
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id; no cross-module FK. |
| `source` | `character varying(12)` | PK, NN |  | stock or maintenance. |
| `captured_at` | `timestamp with time zone` | NN |  | When the answering module read its data. |
| `line_count` | `integer` | NN |  | Lines in the answer. |
| `answered_at` | `timestamp with time zone` | NN | `now()` | When the answer was applied. |

**Data quality expectations / integrity rules**

- Foreign key `fk_snapshot_answer_snapshot`: `FOREIGN KEY (snapshot_id) REFERENCES forecast.planning_snapshot(id) ON DELETE CASCADE`
- Primary key `pk_snapshot_answer`: `PRIMARY KEY (snapshot_id, warehouse_id, source)`
- Check `ck_snapshot_answer_lines`: `CHECK ((line_count >= 0))`
- Check `ck_snapshot_answer_source`: `CHECK (((source)::text = ANY ((ARRAY['stock'::character varying, 'maintenance'::character varying])::text[])))`

**Indexes**

- `pk_snapshot_answer` — `btree (snapshot_id, warehouse_id, source)`

### `forecast.snapshot_maintenance_input` (table)

Maintenance demand per hub, part and ISO week as Fleet projected it for a planning snapshot (MaintenanceDemandCaptured, STAGE_8_PLAN 2.3): the additive maintenance part of the forecast. Written only by forecast.apply_maintenance_demand.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `snapshot_id` | `bigint` | PK, FK → `forecast.planning_snapshot`, NN |  | Reference to forecast.planning_snapshot. |
| `warehouse_id` | `smallint` | PK, NN |  | Home hub of the machines; no cross-module FK. |
| `part_id` | `bigint` | PK, NN |  | Kit part; no cross-module FK. |
| `week_start` | `date` | PK, NN |  | Monday of the ISO week the services fall due in. |
| `source` | `character varying(12)` | PK, NN |  | projected (plans, calibrated) or open_order (unheld kit of an open order, rate 1). |
| `quantity` | `numeric(12,3)` | NN |  | Calibrated quantity: kit x due services x attach rate. |
| `uncalibrated_qty` | `numeric(12,3)` | NN |  | Kit x due services, before the attach rate. |
| `attach_rate` | `numeric(5,4)` | NN |  | Quantity / uncalibrated quantity (14.3). |
| `machine_count` | `integer` | NN |  | Machines behind the line (the installed base). |
| `machine_model_ids` | `integer[]` | NN |  | Fleet machine model ids behind the line; never customers. |

**Data quality expectations / integrity rules**

- Foreign key `fk_snapshot_maintenance_input_snapshot`: `FOREIGN KEY (snapshot_id) REFERENCES forecast.planning_snapshot(id) ON DELETE CASCADE`
- Primary key `pk_snapshot_maintenance_input`: `PRIMARY KEY (snapshot_id, warehouse_id, part_id, week_start, source)`
- Check `ck_snapshot_maintenance_input_rate`: `CHECK (((attach_rate >= (0)::numeric) AND (attach_rate <= (1)::numeric)))`
- Check `ck_snapshot_maintenance_input_source`: `CHECK (((source)::text = ANY ((ARRAY['projected'::character varying, 'open_order'::character varying])::text[])))`
- Check `ck_snapshot_maintenance_input_week_monday`: `CHECK ((EXTRACT(isodow FROM week_start) = (1)::numeric))`

**Indexes**

- `pk_snapshot_maintenance_input` — `btree (snapshot_id, warehouse_id, part_id, week_start, source)`

### `forecast.snapshot_stock_input` (table)

Stock positions and levels per hub and part as Inventory reported them for a planning snapshot (StockPositionsCaptured, STAGE_8_PLAN 2.2); a run and its explanation use them as of the snapshot (NFR08). Written only by forecast.apply_stock_positions.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `snapshot_id` | `bigint` | PK, FK → `forecast.planning_snapshot`, NN |  | Reference to forecast.planning_snapshot. |
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id; no cross-module FK. |
| `part_id` | `bigint` | PK, NN |  | Inventory part id; no cross-module FK. |
| `available_qty` | `numeric(12,3)` | NN |  | On hand minus reserved. |
| `in_transit_qty` | `numeric(12,3)` | NN |  | Transfers dispatched to the hub plus open purchase receipts expected there. |
| `safety_stock_qty` | `numeric(12,3)` | NN |  | Inventory's safety stock; used only when levels_set_by_planner (14.2). |
| `max_stock_qty` | `numeric(12,3)` |  |  | Maximum stock; caps the order-up-to level whenever set. |
| `levels_set_by_planner` | `boolean` | NN |  | TRUE = a planner set the levels: the manual safety stock wins over the computed one. |
| `levels_set_by` | `character varying(200)` |  |  | The planner as named in record history (e.g. Rasa K.). |
| `levels_set_at` | `timestamp with time zone` |  |  | When the planner set the levels. |

**Data quality expectations / integrity rules**

- Foreign key `fk_snapshot_stock_input_snapshot`: `FOREIGN KEY (snapshot_id) REFERENCES forecast.planning_snapshot(id) ON DELETE CASCADE`
- Primary key `pk_snapshot_stock_input`: `PRIMARY KEY (snapshot_id, warehouse_id, part_id)`

**Indexes**

- `pk_snapshot_stock_input` — `btree (snapshot_id, warehouse_id, part_id)`

### `forecast.v_recommendation_explained` (view)

NFR08, US09: each proposal with its drivers (a) base demand, (b) maintenance, (c) lead-time buffer, (d) safety stock and their shares, the position, the economics and the run's plan for the hub and part; from Forecasting's own tables only (8h).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `forecast_run_id` | `bigint` |  |  |  |
| `kind` | `text` |  |  |  |
| `status` | `text` |  |  |  |
| `created_at` | `timestamp with time zone` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `warehouse_code` | `character varying(10)` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `oem_part_number` | `character varying(40)` |  |  |  |
| `description` | `character varying(300)` |  |  |  |
| `brand_code` | `character varying(10)` |  |  |  |
| `donor_warehouse_id` | `smallint` |  |  |  |
| `donor_warehouse_code` | `character varying(10)` |  |  |  |
| `supplier_id` | `integer` |  |  |  |
| `no_supplier` | `boolean` |  |  |  |
| `a_base_demand` | `numeric(12,3)` |  |  |  |
| `b_maintenance_demand` | `numeric(12,3)` |  |  |  |
| `c_lead_time_buffer` | `numeric(12,3)` |  |  |  |
| `d_safety_stock` | `numeric(12,3)` |  |  |  |
| `total_requirement` | `numeric` |  |  |  |
| `available_qty` | `numeric(12,3)` |  |  |  |
| `in_transit_qty` | `numeric(12,3)` |  |  |  |
| `net_position_qty` | `numeric(12,3)` |  |  |  |
| `shortage_qty` | `numeric(12,3)` |  |  |  |
| `recommended_qty` | `numeric(12,3)` |  |  |  |
| `a_share_pct` | `numeric` |  |  |  |
| `b_share_pct` | `numeric` |  |  |  |
| `c_share_pct` | `numeric` |  |  |  |
| `d_share_pct` | `numeric` |  |  |  |
| `transit_hours` | `numeric(6,2)` |  |  |  |
| `moq` | `numeric(12,3)` |  |  |  |
| `pack_size` | `numeric(12,3)` |  |  |  |
| `unit_price_eur` | `numeric(12,4)` |  |  |  |
| `estimated_cost_eur` | `numeric(12,2)` |  |  |  |
| `alternative_cost_eur` | `numeric(12,2)` |  |  |  |
| `saving_vs_alternative_eur` | `numeric` |  |  |  |
| `final_qty` | `numeric(12,3)` |  |  |  |
| `decision_reason` | `character varying(300)` |  |  |  |
| `decided_by` | `uuid` |  |  |  |
| `decided_at` | `timestamp with time zone` |  |  |  |
| `method` | `character varying(15)` |  |  |  |
| `demand_class_code` | `character varying(15)` |  |  |  |
| `sigma` | `numeric(12,3)` |  |  |  |
| `z` | `numeric(5,3)` |  |  |  |
| `review_weeks` | `smallint` |  |  |  |
| `lead_time_weeks` | `numeric(12,3)` |  |  |  |
| `lead_time_source` | `character varying(8)` |  |  |  |
| `safety_stock_source` | `character varying(8)` |  |  |  |
| `group_id` | `bigint` |  |  |  |
| `pooled` | `boolean` |  |  |  |
| `model_version_id` | `integer` |  |  |  |
| `model_version` | `character varying(30)` |  |  |  |
| `version` | `text` |  |  |  |
| `transfer_order_id` | `bigint` |  |  |  |
| `purchase_order_id` | `bigint` |  |  |  |

### `forecast.warehouse_copy` (table)

Read-only copy of Inventory's warehouses (ADR 0034, X17), fed by WarehouseCatalogChanged, newest event per warehouse wins; routes_occurred_at gates the routes, which only some events state. Written only by forecast.apply_warehouses.

Rows (demo): **7**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` | PK, NN |  | Inventory warehouse id; no cross-module FK. |
| `code` | `character varying(10)` | NN |  | Warehouse code. |
| `name` | `character varying(120)` | NN |  | Warehouse name. |
| `is_central_hub` | `boolean` | NN |  | TRUE for the central hub. |
| `is_archived` | `boolean` | NN |  | TRUE = archived; not planned. |
| `source_occurred_at` | `timestamp with time zone` | NN |  | OccurredAt of the event that wrote the warehouse fields; older events are ignored. |
| `routes_occurred_at` | `timestamp with time zone` |  |  | OccurredAt of the event that wrote the routes; NULL = none stated yet. |
| `updated_at` | `timestamp with time zone` | NN | `now()` | Time of the last change. |

**Data quality expectations / integrity rules**

- Primary key `pk_warehouse_copy`: `PRIMARY KEY (warehouse_id)`

**Indexes**

- `pk_warehouse_copy` — `btree (warehouse_id)`

## 9. Schema `audit` — Platform — audit

### `audit.audit_log` (partitioned table)

Immutable audit trail of state-changing operations: timestamp, user, action, previous and new values, reason (US18).

Rows (demo): **27,852** · Partitioning: `RANGE (occurred_at)`, 49 partitions

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `occurred_at` | `timestamp with time zone` | PK, NN | `clock_timestamp()` | Time of the occurred event. |
| `user_id` | `uuid` |  |  | Application user (GUC app.user_id); NULL for background jobs. |
| `db_role` | `name` | NN | `SESSION_USER` |  |
| `action` | `character varying(10)` | NN |  |  |
| `table_name` | `character varying(80)` | NN |  |  |
| `record_id` | `character varying(80)` | NN |  |  |
| `old_values` | `jsonb` |  |  | Previous values of the changed columns only (personal data columns are excluded). |
| `new_values` | `jsonb` |  |  |  |
| `changed_columns` | `text[]` |  |  |  |
| `reason` | `character varying(300)` |  |  | Business justification (GUC app.reason), e.g. reason for a manual override. |
| `transaction_id` | `bigint` | NN | `txid_current()` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_audit_log`: `PRIMARY KEY (id, occurred_at)`
- Check `ck_audit_log_action`: `CHECK (((action)::text = ANY ((ARRAY['INSERT'::character varying, 'UPDATE'::character varying, 'DELETE'::character varying])::text[])))`
- Check `ck_audit_log_new`: `CHECK (((new_values IS NULL) OR (jsonb_typeof(new_values) = 'object'::text)))`
- Check `ck_audit_log_old`: `CHECK (((old_values IS NULL) OR (jsonb_typeof(old_values) = 'object'::text)))`
- Check `ck_audit_log_shape`: `CHECK (((((action)::text = 'INSERT'::text) AND (old_values IS NULL) AND (new_values IS NOT NULL)) OR (((action)::text = 'UPDATE'::text) AND (old_values IS NOT NULL) AND (new_values IS NOT NULL)) OR (((action)::text = 'DELETE'::text) AND (old_values IS NOT NULL) AND (new_values IS NULL))))`

**Indexes**

- `ix_audit_log_occurred_brin` — `brin (occurred_at)`
- `ix_audit_log_record` — `btree (table_name, record_id, occurred_at DESC)`
- `ix_audit_log_user` — `btree (user_id, occurred_at DESC) WHERE (user_id IS NOT NULL)`
- `pk_audit_log` — `btree (id, occurred_at)`

**Triggers:** `trg_audit_log_immutable: util.trg_forbid_modification`

### `audit.history_table` (table)

Catalogue tables whose per-record change history the application may show (audit.record_history).

Rows (demo): **14**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `table_name` | `character varying(80)` | PK, NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk_history_table`: `PRIMARY KEY (table_name)`
- Check `ck_history_table_name`: `CHECK (((table_name)::text ~ '^[a-z_]+\.[a-z_]+$'::text))`

**Indexes**

- `pk_history_table` — `btree (table_name)`

### `audit.v_audit_log_masked` (view)

Deprecated alias of mart.v_audit_log_masked (9d, decision P5); kept until after 16 February 2027 (#504).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `occurred_at` | `timestamp with time zone` |  |  |  |
| `action` | `character varying(10)` |  |  |  |
| `table_name` | `character varying(80)` |  |  |  |
| `record_id` | `character varying(80)` |  |  |  |
| `changed_columns` | `text[]` |  |  |  |
| `old_values` | `jsonb` |  |  |  |
| `new_values` | `jsonb` |  |  |  |
| `reason` | `character varying(300)` |  |  |  |
| `user_name` | `citext` |  |  |  |
| `actor_masked` | `text` |  |  |  |
| `db_role` | `name` |  |  |  |

## 10. Schema `raw` — Inventory — import layer 1 (raw)

### `raw.demand_history_row` (table)

Raw layer: historical demand (ERP sales/service issues) CSV rows as text.

Rows (demo): **203,306**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `import_batch_id` | `bigint` | PK, FK → `raw.import_batch`, NN |  | Reference to raw.import_batch. |
| `line_no` | `integer` | PK, NN |  | Line number in the uploaded file. |
| `doc_date` | `text` |  |  |  |
| `warehouse_code` | `text` |  |  |  |
| `brand_code` | `text` |  |  |  |
| `oem_part_number` | `text` |  |  |  |
| `quantity` | `text` |  |  | Quantity in the unit of measure of the part. |
| `doc_ref` | `text` |  |  |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_demand_history_row_batch`: `FOREIGN KEY (import_batch_id) REFERENCES raw.import_batch(id) ON DELETE CASCADE`
- Primary key `pk_demand_history_row`: `PRIMARY KEY (import_batch_id, line_no)`
- Check `ck_demand_history_row_line`: `CHECK ((line_no > 0))`

**Indexes**

- `pk_demand_history_row` — `btree (import_batch_id, line_no)`

### `raw.import_batch` (table)

One uploaded CSV file: source, SHA-256 (duplicate-file protection), processing status and row counts (load monitoring).

Rows (demo): **4**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `source` | `raw.import_source` | NN |  |  |
| `file_name` | `character varying(255)` | NN |  |  |
| `file_sha256` | `character(64)` | NN |  | SHA-256 of the file content; the same file cannot be imported twice. |
| `status` | `raw.import_status` | NN | `'uploaded'::raw.import_status` | Workflow status (state machine guarded by trigger). |
| `total_rows` | `integer` | NN | `0` |  |
| `valid_rows` | `integer` |  |  |  |
| `error_rows` | `integer` |  |  |  |
| `loaded_rows` | `integer` |  |  |  |
| `uploaded_by` | `uuid` |  |  | User who created the record (iam.app_user). |
| `uploaded_at` | `timestamp with time zone` | NN | `now()` | Time of the uploaded event. |
| `processed_at` | `timestamp with time zone` |  |  | Time of the processed event. |
| `message` | `text` |  |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk_import_batch`: `PRIMARY KEY (id)`
- Unique `uq_import_batch_file`: `UNIQUE (source, file_sha256)`
- Check `ck_import_batch_counts`: `CHECK (((total_rows >= 0) AND ((COALESCE(valid_rows, 0) + COALESCE(error_rows, 0)) <= total_rows) AND (COALESCE(loaded_rows, 0) <= COALESCE(valid_rows, total_rows))))`
- Check `ck_import_batch_processed`: `CHECK (((status = 'uploaded'::raw.import_status) OR (processed_at IS NOT NULL)))`
- Check `ck_import_batch_sha`: `CHECK ((file_sha256 ~ '^[0-9a-f]{64}$'::text))`

**Indexes**

- `ix_import_batch_status` — `btree (status, uploaded_at DESC)`
- `ix_import_batch_user` — `btree (uploaded_by)`
- `pk_import_batch` — `btree (id)`
- `uq_import_batch_file` — `btree (source, file_sha256)`

### `raw.part_catalog_row` (table)

Raw layer: part catalogue CSV rows as text (columns: brand, oem_part_number, description, category, uom, weight_kg, unit_cost, condition_based).

Rows (demo): **2,070**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `import_batch_id` | `bigint` | PK, FK → `raw.import_batch`, NN |  | Reference to raw.import_batch. |
| `line_no` | `integer` | PK, NN |  | Line number in the uploaded file. |
| `brand_code` | `text` |  |  |  |
| `oem_part_number` | `text` |  |  |  |
| `description` | `text` |  |  | Description. |
| `category_code` | `text` |  |  |  |
| `uom_code` | `text` |  |  |  |
| `weight_kg` | `text` |  |  |  |
| `unit_cost` | `text` |  |  |  |
| `condition_based` | `text` |  |  |  |
| `manufacturer_code` | `text` |  |  | Manufacturer code; the column is optional in the file (PR 7h3). |

**Data quality expectations / integrity rules**

- Foreign key `fk_part_catalog_row_batch`: `FOREIGN KEY (import_batch_id) REFERENCES raw.import_batch(id) ON DELETE CASCADE`
- Primary key `pk_part_catalog_row`: `PRIMARY KEY (import_batch_id, line_no)`
- Check `ck_part_catalog_row_line`: `CHECK ((line_no > 0))`

**Indexes**

- `pk_part_catalog_row` — `btree (import_batch_id, line_no)`

## 11. Schema `staging` — Inventory — import layer 2 (staging)

### `staging.demand_history` (table)

Staging layer: typed historical demand rows; duplicates (same row_hash as an earlier loaded row) are flagged, not loaded.

Rows (demo): **203,306**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `import_batch_id` | `bigint` | PK, FK → `raw.demand_history_row`, NN |  | Reference to raw.demand_history_row. |
| `line_no` | `integer` | PK, FK → `raw.demand_history_row`, NN |  | Reference to raw.demand_history_row. |
| `occurred_at` | `timestamp with time zone` |  |  | Time of the occurred event. |
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `quantity` | `numeric(12,3)` |  |  | Quantity in the unit of measure of the part. |
| `doc_ref` | `character varying(40)` |  |  |  |
| `row_hash` | `bytea` |  |  | SHA-256 of the normalised business key (date\|hub\|part\|doc_ref\|qty) for deduplication. |
| `is_valid` | `boolean` | NN |  | Flag: valid. |
| `is_duplicate` | `boolean` | NN | `false` | TRUE if the row was already loaded by this or an earlier batch. |

**Data quality expectations / integrity rules**

- Foreign key `fk_staging_demand_history_raw`: `FOREIGN KEY (import_batch_id, line_no) REFERENCES raw.demand_history_row(import_batch_id, line_no) ON DELETE CASCADE`
- Primary key `pk_staging_demand_history`: `PRIMARY KEY (import_batch_id, line_no)`
- Check `ck_staging_demand_history_valid`: `CHECK (((NOT is_valid) OR ((occurred_at IS NOT NULL) AND (warehouse_id IS NOT NULL) AND (part_id IS NOT NULL) AND (quantity > (0)::numeric) AND (row_hash IS NOT NULL))))`

**Indexes**

- `ix_staging_demand_history_hash` — `btree (row_hash) WHERE (is_valid AND (NOT is_duplicate))`
- `pk_staging_demand_history` — `btree (import_batch_id, line_no)`

### `staging.import_error` (table)

Data-quality errors found while validating raw rows (shown to the user after an upload).

Rows (demo): **163**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `import_batch_id` | `bigint` | FK → `raw.import_batch`, NN |  | Reference to raw.import_batch. |
| `line_no` | `integer` | NN |  | Line number in the uploaded file. |
| `column_name` | `character varying(40)` | NN |  |  |
| `error_code` | `character varying(30)` | NN |  |  |
| `message` | `character varying(300)` | NN |  |  |

**Data quality expectations / integrity rules**

- Foreign key `fk_import_error_batch`: `FOREIGN KEY (import_batch_id) REFERENCES raw.import_batch(id) ON DELETE CASCADE`
- Primary key `pk_import_error`: `PRIMARY KEY (id)`
- Check `ck_import_error_code`: `CHECK (((error_code)::text = ANY ((ARRAY['REQUIRED'::character varying, 'TYPE'::character varying, 'RANGE'::character varying, 'FORMAT'::character varying, 'UNKNOWN_REF'::character varying, 'DUPLICATE'::character varying])::text[])))`

**Indexes**

- `ix_import_error_batch` — `btree (import_batch_id, line_no)`
- `pk_import_error` — `btree (id)`

### `staging.part_catalog` (table)

Staging layer: typed and validated part catalogue rows (valid rows are upserted into catalog.part).

Rows (demo): **2,070**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `import_batch_id` | `bigint` | PK, FK → `raw.part_catalog_row`, NN |  | Reference to raw.part_catalog_row. |
| `line_no` | `integer` | PK, FK → `raw.part_catalog_row`, NN |  | Reference to raw.part_catalog_row. |
| `brand_id` | `smallint` |  |  |  |
| `oem_part_number` | `character varying(40)` |  |  |  |
| `description` | `character varying(300)` |  |  | Description. |
| `category_id` | `integer` |  |  |  |
| `uom_id` | `smallint` |  |  |  |
| `weight_kg` | `numeric(9,3)` |  |  |  |
| `unit_cost` | `numeric(12,2)` |  |  |  |
| `is_condition_based` | `boolean` |  |  | Flag: condition based. |
| `is_valid` | `boolean` | NN |  | Flag: valid. |
| `manufacturer_id` | `smallint` |  |  | Resolved manufacturer, if the row named one (PR 7h3). |

**Data quality expectations / integrity rules**

- Foreign key `fk_staging_part_catalog_raw`: `FOREIGN KEY (import_batch_id, line_no) REFERENCES raw.part_catalog_row(import_batch_id, line_no) ON DELETE CASCADE`
- Primary key `pk_staging_part_catalog`: `PRIMARY KEY (import_batch_id, line_no)`
- Check `ck_staging_part_catalog_valid`: `CHECK (((NOT is_valid) OR ((brand_id IS NOT NULL) AND (oem_part_number IS NOT NULL) AND (description IS NOT NULL) AND (category_id IS NOT NULL) AND (uom_id IS NOT NULL) AND (unit_cost IS NOT NULL))))`

**Indexes**

- `pk_staging_part_catalog` — `btree (import_batch_id, line_no)`

## 12. Schema `mart` — Reporting — data mart

### `mart.__ef_migrations_history` (table)

Rows (demo): **14**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `mart.mv_demand_profile` (materialized view)

Data mart: ADI / CV² demand classification per series (intermittent, lumpy, smooth, erratic).

Rows (demo): **7,227**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `first_week` | `date` |  |  |  |
| `last_week` | `date` |  |  |  |
| `last_demand_week` | `date` |  |  |  |
| `periods` | `integer` |  |  |  |
| `nonzero_weeks` | `bigint` |  |  |  |
| `total_qty` | `numeric` |  |  |  |
| `adi` | `numeric` |  |  |  |
| `cv2` | `numeric` |  |  |  |
| `demand_class_code` | `character varying` |  |  |  |
| `computed_at` | `timestamp with time zone` |  |  |  |

**Indexes**

- `ix_mv_demand_profile_class` — `btree (demand_class_code)`
- `uq_mv_demand_profile` — `btree (warehouse_id, part_id)`

### `mart.mv_weekly_demand` (materialized view)

Data mart: weekly demand (only non-zero weeks) per warehouse and part; source for ML training and accuracy.

Rows (demo): **208,323**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `week_start` | `date` |  |  |  |
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `demand_qty` | `numeric` |  |  |  |
| `demand_lines` | `bigint` |  |  |  |
| `service_qty` | `numeric` |  |  |  |

**Indexes**

- `ix_mv_weekly_demand_week` — `btree (week_start)`
- `uq_mv_weekly_demand` — `btree (warehouse_id, part_id, week_start)`

### `mart.refresh_log` (table)

Monitoring of data mart refreshes (duration, row count, failures).

Rows (demo): **2**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` | Surrogate primary key. |
| `view_name` | `character varying(80)` | NN |  |  |
| `started_at` | `timestamp with time zone` | NN |  | Time of the started event. |
| `finished_at` | `timestamp with time zone` | NN |  | Time of the finished event. |
| `row_count` | `bigint` |  |  |  |
| `status` | `character varying(10)` | NN |  | Workflow status (state machine guarded by trigger). |
| `message` | `text` |  |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk_refresh_log`: `PRIMARY KEY (id)`
- Check `ck_refresh_log_status`: `CHECK (((status)::text = ANY ((ARRAY['ok'::character varying, 'failed'::character varying])::text[])))`
- Check `ck_refresh_log_time`: `CHECK ((finished_at >= started_at))`

**Indexes**

- `ix_refresh_log_view_time` — `btree (view_name, started_at DESC)`
- `pk_refresh_log` — `btree (id)`

### `mart.v_audit_log_masked` (view)

Audit trail with the actor's name masked (UC08, US18; moved from audit in 9d). app_read reads every column but user_name.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `occurred_at` | `timestamp with time zone` |  |  |  |
| `action` | `character varying(10)` |  |  |  |
| `table_name` | `character varying(80)` |  |  |  |
| `record_id` | `character varying(80)` |  |  |  |
| `changed_columns` | `text[]` |  |  |  |
| `old_values` | `jsonb` |  |  |  |
| `new_values` | `jsonb` |  |  |  |
| `reason` | `character varying(300)` |  |  |  |
| `user_name` | `citext` |  |  |  |
| `actor_masked` | `text` |  |  |  |
| `db_role` | `name` |  |  |  |

### `mart.v_data_quality` (view)

Automated reconciliation checks (ledger vs. balance, reservations, PO totals, odometer, duplicates, parked outbox events, primary suppliers, analogue rules). Expected: all failed_rows = 0.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `check_name` | `text` |  |  |  |
| `failed_rows` | `bigint` |  |  |  |

### `mart.v_forecast_accuracy` (view)

Forecast vs. actual per run and demand class (MAE, RMSE, bias) for completed weeks.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `forecast_run_id` | `bigint` |  |  |  |
| `demand_class_code` | `character varying` |  |  |  |
| `points` | `bigint` |  |  |  |
| `mae` | `numeric` |  |  |  |
| `rmse` | `numeric` |  |  |  |
| `bias` | `numeric` |  |  |  |

### `mart.v_import_monitor` (view)

Load report of every CSV import (row counts, error rate, duration).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` |  |  |  |
| `source` | `raw.import_source` |  |  |  |
| `file_name` | `character varying(255)` |  |  |  |
| `status` | `raw.import_status` |  |  |  |
| `total_rows` | `integer` |  |  |  |
| `valid_rows` | `integer` |  |  |  |
| `error_rows` | `integer` |  |  |  |
| `loaded_rows` | `integer` |  |  |  |
| `error_rate_pct` | `numeric` |  |  |  |
| `uploaded_at` | `timestamp with time zone` |  |  |  |
| `processed_at` | `timestamp with time zone` |  |  |  |
| `processing_time` | `interval` |  |  |  |
| `message` | `text` |  |  |  |

### `mart.v_kpi_dead_stock` (view)

KPI-05: value share of stock without any demand in 12 months, per hub and for the network (target <= 10 %).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_code` | `character varying` |  |  |  |
| `stock_value_eur` | `numeric` |  |  |  |
| `dead_stock_value_eur` | `numeric` |  |  |  |
| `dead_stock_ratio_pct` | `numeric` |  |  |  |
| `target_pct` | `numeric` |  |  |  |

### `mart.v_kpi_decision_modes` (view)

KPI-04 by mode (#657): the individual decisions with their acceptance rate, and the purchases accepted in batches. The KPI itself counts both.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `individual_decided` | `bigint` |  |  |  |
| `individual_acceptance_rate_pct` | `numeric` |  |  |  |
| `batch_accepted` | `bigint` |  |  |  |

### `mart.v_kpi_recommendation_acceptance` (view)

KPI-04: share of recommendations accepted without change (target >= 80 %); ROLLUP gives subtotals.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `month` | `date` |  |  |  |
| `kind` | `forecast.recommendation_kind` |  |  |  |
| `decided` | `bigint` |  |  |  |
| `accepted` | `bigint` |  |  |  |
| `overridden` | `bigint` |  |  |  |
| `rejected` | `bigint` |  |  |  |
| `acceptance_rate_pct` | `numeric` |  |  |  |
| `target_pct` | `numeric` |  |  |  |

### `mart.v_ml_training_set` (view)

ML.NET training/inference features: dense weekly series with season, lags (1,2,4,52) and rolling means (window functions).

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `warehouse_id` | `smallint` |  |  |  |
| `part_id` | `bigint` |  |  |  |
| `week_start` | `date` |  |  |  |
| `iso_week` | `smallint` |  |  |  |
| `season_phase_code` | `character varying(20)` |  |  |  |
| `seasonal_weight` | `numeric(4,2)` |  |  |  |
| `brand_id` | `smallint` |  |  |  |
| `category_id` | `integer` |  |  |  |
| `demand_class_code` | `character varying` |  |  |  |
| `demand_qty` | `numeric` |  |  |  |
| `lag_1` | `numeric` |  |  |  |
| `lag_2` | `numeric` |  |  |  |
| `lag_4` | `numeric` |  |  |  |
| `lag_52` | `numeric` |  |  |  |
| `rolling_mean_4` | `numeric` |  |  |  |
| `rolling_mean_13` | `numeric` |  |  |  |
| `nonzero_weeks_13` | `bigint` |  |  |  |

## 13. Schema `util` — Platform — technical utilities

### `util.__ef_migrations_history` (table)

Rows (demo): **16**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `migration_id` | `character varying(150)` | PK, NN |  |  |
| `product_version` | `character varying(32)` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk___ef_migrations_history`: `PRIMARY KEY (migration_id)`

**Indexes**

- `pk___ef_migrations_history` — `btree (migration_id)`

### `util.demo_refresh_log` (table)

Every demo refresh (MigrationRunner refresh-demo-data, ADR 0032): kept by the refresh itself.

Rows (demo): **0**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `id` | `bigint` | PK, NN, ID | `identity` |  |
| `refreshed_at` | `timestamp with time zone` | NN | `now()` |  |
| `run_by` | `text` | NN |  |  |
| `environment` | `text` | NN |  |  |
| `parts` | `integer` | NN |  |  |
| `queues_purged` | `integer` | NN |  |  |

**Data quality expectations / integrity rules**

- Primary key `pk_demo_refresh_log`: `PRIMARY KEY (id)`
- Check `ck_demo_refresh_log_parts`: `CHECK ((parts > 0))`
- Check `ck_demo_refresh_log_queues`: `CHECK ((queues_purged >= 0))`

**Indexes**

- `pk_demo_refresh_log` — `btree (id)`

**Triggers:** `trg_audit: audit.trg_row_audit`

### `util.document_counter` (table)

Last issued business document number per prefix and year (gap-less numbering).

Rows (demo): **5**

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `prefix` | `character varying(4)` | PK, NN |  |  |
| `year` | `smallint` | PK, NN |  |  |
| `last_value` | `integer` | NN | `0` |  |

**Data quality expectations / integrity rules**

- Primary key `pk_document_counter`: `PRIMARY KEY (prefix, year)`
- Check `document_counter_last_value_check`: `CHECK ((last_value >= 0))`
- Check `document_counter_prefix_check`: `CHECK (((prefix)::text ~ '^[A-Z]{2,4}$'::text))`
- Check `document_counter_year_check`: `CHECK (((year >= 2000) AND (year <= 2100)))`

**Indexes**

- `pk_document_counter` — `btree (prefix, year)`

### `util.v_privilege_findings` (view)

Security self-check: must return zero rows. Executed by the test suite after every migration.

| Column | Type | Keys / flags | Default | Description |
|---|---|---|---|---|
| `finding` | `text` |  |  |  |
| `object_name` | `text` |  |  |  |

## 14. Functions, procedures and trigger functions

| Routine | Kind | Security | Returns | Description |
|---|---|---|---|---|
| `iam.anonymise_employee(uuid)` | function (plpgsql) | DEFINER | `void` | GDPR Art. 17: erases the employee's and the account's personal data and redacts the name in Identity's EmployeeDirectoryChanged payloads (ADR 0029). |
| `iam.anonymise_user(uuid)` | function (plpgsql) | DEFINER | `void` | Irreversibly replaces personal data of a user; the row (and audit references) remain. |
| `iam.apply_brands(timestamp with time zone,smallint[],text[],text[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one BrandCatalogChanged to the brand copy, newest event wins; the only write path of iam.brand_snapshot. |
| `iam.apply_responsibilities(text,smallint,timestamp with time zone,uuid[],text[])` | function (plpgsql) | DEFINER | `boolean` | Applies one ResponsibilitiesChanged state transfer to the projection if it is newer, and rotates the affected stamps; the only write path (ADR 0026). |
| `iam.apply_warehouses(timestamp with time zone,smallint[],text[],text[],boolean[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one WarehouseCatalogChanged to the warehouse copy, newest event wins; the only write path of iam.warehouse_snapshot. |
| `iam.grant_default_permission(text,text,text)` | function (plpgsql) | invoker | `void` | For migrations: grants a permission to a seeded role, audited as the system user ("granted by upgrade &lt;version&gt;"); a customised role is marked upgrade_pending (#211). |
| `iam.purge_processed_messages(timestamp with time zone,timestamp with time zone,integer)` | function (plpgsql) | DEFINER | `TABLE(outbox_deleted integer, inbox_deleted integer)` | Deletes delivered outbox and handled inbox rows older than the cut-offs, one batch of each; never undelivered rows (#30). |
| `iam.trg_app_user_write_rule()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE INSERT OR UPDATE on app_user: no change of employee or user name; a new account, activation and anonymisation need user administration; the password, stamp and lockout change only on the session user's own row or with user administration (SS301, STAGE_9_PLAN 8 R7). The table owner is exempt. |
| `iam.user_has_role(uuid,text[])` | function (sql) | invoker | `boolean` | TRUE if the active user's employee holds a position whose role template has at least one of the given roles (ADR 0026). |
| `catalog.brand_archive_reasons(smallint)` | function (plpgsql) | invoker | `text[]` | What still uses a brand, in the API's words; empty when it may be archived. Used by the API guard and trg_brand_catalogue_guard (SS501). |
| `catalog.manufacturer_archive_reasons(smallint)` | function (plpgsql) | invoker | `text[]` | What still uses a manufacturer, in the API's words; empty when it may be archived. Used by the API guard and trg_manufacturer_catalogue_guard (SS501). |
| `catalog.trg_brand_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Brands: archiving is refused while catalog.brand_archive_reasons lists anything (SS501 with every reason). |
| `catalog.trg_manufacturer_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Manufacturers: archiving is refused while catalog.manufacturer_archive_reasons lists anything (SS501 with every reason). |
| `catalog.trg_part_analogue_rules()` | trigger function (plpgsql) | invoker | `trigger` | ADR 0027: no self-link, one link per pair, one successor, no supersession cycle (SS502), no archived part (SS500); serialised by an advisory lock. |
| `catalog.trg_part_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Parts: an archived brand or manufacturer cannot be chosen (SS500); a part with stock, open transfers, kit holds, responsible employees, interchangeable links or that is another part's successor cannot be archived (SS501 with every reason). |
| `inventory.apply_employees(timestamp with time zone,uuid[],text[],text[],boolean[],uuid[])` | function (plpgsql) | DEFINER | `integer` | Applies one EmployeeDirectoryChanged to the employee copy, newest event wins; the only write path of inventory.employee_snapshot. |
| `inventory.apply_fleet_hub_references(timestamp with time zone,text[],bigint[],smallint[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one HubReferencesChanged to the projection, newest event wins per record; the only write path of inventory.fleet_hub_reference. |
| `inventory.apply_purchase_order_closed(timestamp with time zone,bigint,text,integer)` | function (plpgsql) | DEFINER | `boolean` | Applies PurchaseOrderReturnedToDraft or PurchaseOrderCancelled if its revision is newer than the last handled (14.14): the open receipts go, a tombstone keeps the revision. |
| `inventory.apply_purchase_order_released(timestamp with time zone,bigint,text,integer,smallint,date,integer,bigint[],bigint[],numeric[])` | function (plpgsql) | DEFINER | `boolean` | Applies PurchaseOrderReleased if its revision is newer than the last handled for the order (14.14); a release for an archived hub is parked with its reason, not raised (14.10 item 3, ADR 0029 amendment 4). A write path of inventory.expected_receipt. |
| `inventory.approve_transfer(bigint)` | function (plpgsql) | DEFINER | `void` | UC01 step 10-11: approves a proposed transfer and places firm reservations at the donor (atomic, all lines or none). |
| `inventory.cancel_transfer(bigint,text)` | function (plpgsql) | DEFINER | `void` |  |
| `inventory.claim_demand_keys()` | function (plpgsql) | DEFINER | `bigint` | ADR 0034: claims the changed demand keys for inventory.demand-publish with their next revision; NULL if unchanged. |
| `inventory.claim_demand_weeks(integer)` | function (plpgsql) | DEFINER | `TABLE(warehouse_id smallint, week_start date, revision bigint)` | ADR 0034: claims dirty hub x weeks for inventory.demand-publish, oldest first, each with its next revision. |
| `inventory.claim_route_warehouses()` | function (plpgsql) | DEFINER | `TABLE(warehouse_id smallint)` | ADR 0034: claims the warehouses whose routes changed, for inventory.demand-publish. |
| `inventory.demand_keys()` | function (sql) | DEFINER | `TABLE(part_id bigint, current_part_id bigint, group_id bigint, factor numeric)` | ADR 0034: the non-trivial rows of catalog.v_part_demand_key (a part without a row maps to itself); the state PartDemandKeysChanged carries. |
| `inventory.demand_week_lines(smallint,date)` | function (sql) | DEFINER | `TABLE(part_id bigint, sale_qty numeric, repair_qty numeric, planned_kit_qty numeric)` | ADR 0034: one hub x week of demand per part, split into sale, repair and planned kit (exceptional demand left out); the state DemandWeekChanged carries. |
| `inventory.demand_week_of(timestamp with time zone)` | function (sql) | invoker | `date` | ADR 0034: the Monday of the ISO week (Europe/Vilnius) a demand movement belongs to, as mart.mv_weekly_demand counts it. |
| `inventory.dispatch_transfer(bigint)` | function (plpgsql) | DEFINER | `void` | US11: consumes the firm reservations, posts TRANSFER_OUT movements, status -&gt; dispatched (stock is now in transit). |
| `inventory.expire_soft_reservations(timestamp with time zone)` | function (plpgsql) | DEFINER | `TABLE(service_order_line_id bigint, quantity numeric)` | Expires soft holds overdue at the given time and returns their service order lines (STAGE_6_PLAN 5.5); the job publishes ServiceKitReservationExpired. |
| `inventory.find_exceptional_demand_candidates(numeric,interval,integer)` | function (sql) | invoker | `TABLE(movement_id bigint, occurred_at timestamp with time zone, warehouse_id smallint, part_id bigint, quantity numeric, mean_qty numeric, stddev_qty numeric, z_score numeric)` | US08: demand lines above mean + 3 sigma of the SKU (window functions), not yet flagged. |
| `inventory.flag_exceptional_demand(bigint,timestamp with time zone,text,text)` | function (plpgsql) | DEFINER | `void` |  |
| `inventory.fn_in_transit_qty(smallint,bigint)` | function (sql) | invoker | `numeric` | Inbound quantity: dispatched transfers + expected receipts of released purchase orders (inventory.expected_receipt, X13). |
| `inventory.fulfil_transfer_request(bigint,smallint,smallint,bigint,numeric,numeric,text)` | function (plpgsql) | DEFINER | `TABLE(transfer_order_id bigint, error_code text, message text)` | #14: the TransferRequested consumer creates and approves the transfer of a recommendation as the deciding user (attribution only, ADR 0024); a business refusal (SS code) comes back as a row for TransferRejected; idempotent per recommendation. |
| `inventory.issue_service_kit(smallint,bigint[],bigint[],numeric[])` | function (plpgsql) | DEFINER | `TABLE(service_order_line_id bigint, issued_qty numeric, shortfall_qty numeric)` | Consumes the holds of a completed service order and issues its kit up to the available stock, idempotent per line; returns issued and shortfall (STAGE_6_PLAN 5.4, F7). |
| `inventory.mark_demand_weeks_dirty(smallint[],date[])` | function (sql) | DEFINER | `void` | ADR 0034: marks hub x weeks as changed, for inventory.demand-publish; called by the demand triggers only. |
| `inventory.post_goods_receipt(timestamp with time zone,bigint,text,smallint,bigint[],bigint[],bigint[],numeric[],numeric[])` | function (plpgsql) | DEFINER | `integer` | Posts a GoodsReceiptPosted into stock: one RECEIPT_PO per receipt line, guaranteed by inventory.goods_receipt_posting (ADR 0031); balances locked in (part, hub) order. Returns the movements written. |
| `inventory.purge_processed_messages(timestamp with time zone,timestamp with time zone,integer)` | function (plpgsql) | DEFINER | `TABLE(outbox_deleted integer, inbox_deleted integer)` | Deletes delivered outbox and handled inbox rows older than the cut-offs, one batch of each; never undelivered rows (#30). |
| `inventory.receive_transfer(bigint)` | function (plpgsql) | DEFINER | `void` | US11: posts TRANSFER_IN movements at the recipient hub, status -&gt; received. |
| `inventory.record_counter_sale(smallint,bigint,numeric,text)` | function (plpgsql) | DEFINER | `bigint` | A counter sale through the stock ledger (9e, #479): Inventory.Sale.Record (SS301), the hub (SS302), no archived hub or part (SS500), no negative stock (SS200); the sale feeds the weekly demand copy. |
| `inventory.record_planned_kit(bigint[],numeric[])` | function (plpgsql) | DEFINER | `integer` | ADR 0034 amendment: records the part of each service order line the plan's kit prescribes; the only write path of inventory.service_line_plan. |
| `inventory.release_service_kit(bigint[])` | function (plpgsql) | DEFINER | `integer` | Releases the open holds of service order lines (cancellation, or a reservation that reached a closed order); ordered locks, idempotent (STAGE_6_PLAN 5.5). |
| `inventory.reserve_service_kit(smallint,bigint[],bigint[],numeric[],timestamp with time zone)` | function (plpgsql) | DEFINER | `TABLE(service_order_line_id bigint, reserved_qty numeric)` | Soft-reserves a service kit at one hub, partially if stock is short, idempotent per line; balances locked in (part_id, warehouse_id) order (STAGE_6_PLAN 5.3, 5.7). |
| `inventory.reserve_transfer(bigint,uuid)` | function (plpgsql) | invoker | `void` | The reservation core of a transfer approval (US10 safety rule, firm reservations in part order, status approved); called by approve_transfer and fulfil_transfer_request only (#14). |
| `inventory.trg_demand_exception_demand_week()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `inventory.trg_demand_exception_validate()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `inventory.trg_no_self_grant()` | trigger function (plpgsql) | invoker | `trigger` | Row trigger of the rights-bearing responsibles: the acting account's employee (from the employee copy) cannot gain or lose a rights-bearing assignment (SS301, ADR 0028); the table owner is exempt. |
| `inventory.trg_part_analogue_demand_keys()` | trigger function (plpgsql) | DEFINER | `trigger` | ADR 0034: marks the demand keys changed after an analogue write, for inventory.demand-publish. |
| `inventory.trg_require_assignment_permission()` | trigger function (plpgsql) | invoker | `trigger` | Statement trigger of the responsibles tables: the session must hold the permission given as argument (SS301); the table owner is exempt (ADR 0028). |
| `inventory.trg_service_line_plan_demand_week()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `inventory.trg_stock_adjustment_references_active()` | trigger function (plpgsql) | DEFINER | `trigger` | A new stock adjustment cannot use an archived warehouse, part or adjustment reason (SS500, STAGE_7_PLAN 4.1); the API checks the same (StockMovement.Adjust). |
| `inventory.trg_stock_movement_adjustment_reason()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE INSERT on the ledger: a new adjustment names a reason that allows its direction; other movements have none (ADR 0025). |
| `inventory.trg_stock_movement_apply()` | trigger function (plpgsql) | DEFINER | `trigger` | AFTER INSERT on the ledger: applies +/- quantity to stock_balance with a row lock; rejects issues exceeding available stock (SS200). |
| `inventory.trg_stock_movement_demand_week()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `inventory.trg_stock_movement_write_permission()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE INSERT on stock_movement: an adjustment needs Inventory.Stock.Adjust (SS301) and the hub (SS302); any other type only through its SECURITY DEFINER function (STAGE_9_PLAN 8 R4). The table owner is exempt. |
| `inventory.trg_stock_reservation_guard()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `inventory.trg_stock_reservation_sync()` | trigger function (plpgsql) | DEFINER | `trigger` | Keeps stock_balance.reserved_qty equal to the sum of active (soft/firm) reservations. |
| `inventory.trg_transfer_line_editable()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `inventory.trg_transfer_line_part_active()` | trigger function (plpgsql) | DEFINER | `trigger` | A new transfer line, or a changed part on one, cannot use an archived part (SS500, STAGE_7_PLAN 4.1); the API checks the same (TransferReferences). |
| `inventory.trg_transfer_order_insert_rule()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE INSERT on transfer_order: a direct insert needs Inventory.Transfer.Create and must be a proposal (SS301, STAGE_9_PLAN 8 R5). The table owner is exempt. |
| `inventory.trg_transfer_order_status_guard()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `inventory.trg_transfer_order_warehouses_active()` | trigger function (plpgsql) | DEFINER | `trigger` | A new transfer, or a changed hub on one, cannot use an archived source or destination warehouse (SS500, STAGE_7_PLAN 4.1); the API checks the same (TransferReferences). |
| `inventory.trg_transfer_route_not_archived()` | trigger function (plpgsql) | invoker | `trigger` | A new transfer cannot use an archived route (SS500, PR 7j2b). |
| `inventory.trg_warehouse_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Warehouses: archiving is refused while inventory.warehouse_archive_reasons lists anything (SS501 with every reason). |
| `inventory.trg_warehouse_part_levels()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE UPDATE on warehouse_part: changing the levels or the "set by planner" mark needs Inventory.Stock.EditLevels (SS301); a level change marks them with the session user and now(), clearing the mark alone reverts to computed (STAGE_8_PLAN 14.2). The table owner is exempt. |
| `inventory.trg_warehouse_route_guard()` | trigger function (plpgsql) | invoker | `trigger` | Routes: no route between archived warehouses (SS500); no change or archiving while open transfers run between the pair in this direction (SS501). |
| `inventory.trg_warehouse_route_publication()` | trigger function (plpgsql) | DEFINER | `trigger` | ADR 0034: marks the origin warehouse of a written route, for inventory.demand-publish. |
| `inventory.unflag_exceptional_demand(bigint,timestamp with time zone,text)` | function (plpgsql) | DEFINER | `void` | US08: removes an exceptional-demand flag with the user's reason (audit trail); needs Inventory.Demand.Flag; no_data_found if the line is not flagged. |
| `inventory.warehouse_archive_reasons(smallint)` | function (plpgsql) | invoker | `text[]` | What still uses a warehouse, in the API's words; empty when it may be archived. Used by the API guard and trg_warehouse_catalogue_guard (SS501). |
| `fleet.anonymise_customer(bigint)` | function (plpgsql) | DEFINER | `void` | GDPR Art. 17: erases a private farmer's name and ERP hash (the row, its code and its machines stay for history); a company is refused (SS504); idempotent. Needs Fleet.Customer.Anonymise. |
| `fleet.apply_brands(timestamp with time zone,smallint[],text[],text[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one BrandCatalogChanged to the brand copy, newest event wins; the only write path of fleet.brand_snapshot. |
| `fleet.apply_employees(timestamp with time zone,uuid[],text[],text[],boolean[],uuid[])` | function (plpgsql) | DEFINER | `integer` | Applies one EmployeeDirectoryChanged to the employee copy, newest event wins; the only write path of fleet.employee_snapshot. |
| `fleet.apply_warehouses(timestamp with time zone,smallint[],text[],text[],boolean[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one WarehouseCatalogChanged to the warehouse copy, newest event wins; the only write path of fleet.warehouse_snapshot. |
| `fleet.backfill_planned_kit()` | function (plpgsql) | DEFINER | `integer` | ADR 0034 amendment: sets qty_planned on the lines of orders completed before PR 8c1; fleet.planned-kit-publish then sends them to Inventory. |
| `fleet.cancel_service_order(bigint,text)` | function (plpgsql) | DEFINER | `void` |  |
| `fleet.complete_service_order(bigint,numeric)` | function (plpgsql) | DEFINER | `void` | Closes an open service order; Inventory issues the kit on ServiceOrderCompleted (ISSUE_SERVICE = demand). |
| `fleet.create_service_order_draft(bigint,integer,numeric)` | function (plpgsql) | DEFINER | `bigint` |  |
| `fleet.customer_archive_reasons(bigint)` | function (plpgsql) | invoker | `text[]` | What still uses a customer, in the API's words; empty when it may be archived. Used by the API guard and trg_customer_catalogue_guard (SS501). |
| `fleet.fn_maintenance_due(bigint,numeric)` | function (sql) | invoker | `TABLE(maintenance_plan_id integer, plan_name character varying, interval_hours integer, effective_interval numeric, due_engine_hours numeric, current_engine_hours numeric, remaining_hours numeric, is_overdue boolean)` | Planned services of a machine due within the horizon (effective interval = OEM interval x condition factor). |
| `fleet.log_engine_hours(bigint,numeric,timestamp with time zone,fleet.reading_source)` | function (plpgsql) | DEFINER | `TABLE(service_order_id bigint, service_order_number character varying, due_engine_hours numeric, fully_reserved boolean)` | UC02: validates and stores an engine-hours reading and drafts every plan due within 50 h; at a home hub archived in the warehouse copy it stores the reading and drafts nothing (ADR 0029). |
| `fleet.machine_archive_reasons(bigint)` | function (plpgsql) | invoker | `text[]` | What still uses a machine, in the API's words; empty when it may be decommissioned. Used by the API guard and trg_machine_catalogue_guard (SS501). |
| `fleet.machine_model_archive_reasons(integer)` | function (plpgsql) | invoker | `text[]` | What still uses a machine model, in the API's words; empty when it may be archived. Used by the API guard and trg_machine_model_catalogue_guard (SS501). |
| `fleet.machine_model_default_code(smallint,text,integer)` | function (plpgsql) | DEFINER | `text` | A machine model code from the brand code and the model name (CLAAS-LEXION-8700), with the id appended when it would repeat; for the backfill and SQL writers that give no code. |
| `fleet.plan_service_work(integer)` | function (plpgsql) | DEFINER | `integer` | The plan's own service work (code PLAN-&lt;id&gt;), created on first use: norm hours of the two known plan kinds, otherwise a placeholder marked for review (ADR 0025 amendment, PR 7m2). |
| `fleet.planned_kit_share(boolean,numeric,numeric,numeric)` | function (sql) | invoker | `numeric` | ADR 0034 amendment: the part of a service order line's open quantity the maintenance plan's kit prescribes; the rule of PlannedKitShare. |
| `fleet.purge_processed_messages(timestamp with time zone,timestamp with time zone,integer)` | function (plpgsql) | DEFINER | `TABLE(outbox_deleted integer, inbox_deleted integer)` | Deletes delivered outbox and handled inbox rows older than the cut-offs, one batch of each; never undelivered rows (#30). |
| `fleet.require_hub_not_archived(smallint,text)` | function (plpgsql) | DEFINER | `void` | Raises SS500 when the warehouse copy says the hub is archived; a hub missing from the copy is allowed. |
| `fleet.sees_customer_personal_data()` | function (sql) | DEFINER | `boolean` | Whether the session holds Fleet.Customer.ViewPersonalData (plan 14.5); fleet.v_customer masks the name otherwise. |
| `fleet.service_work_archive_reasons(integer)` | function (plpgsql) | invoker | `text[]` | What still uses a service work, in the API's words; empty when it may be archived. Used by the API guard and trg_service_work_catalogue_guard (SS501). |
| `fleet.trg_customer_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Customers: archiving is refused while fleet.customer_archive_reasons lists anything (SS501 with every reason). |
| `fleet.trg_customer_personal_data()` | trigger function (plpgsql) | invoker | `trigger` | Customers: an insert or change (not an archive or restore) needs the personal-data permission given as the trigger's argument (SS301), so a masked name is never written back; an anonymised customer is only archived or restored (SS503). The table owner is exempt from the permission. |
| `fleet.trg_customer_region_hub_not_archived()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_engine_hours_apply()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_engine_hours_validate()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `fleet.trg_machine_archive_status()` | trigger function (plpgsql) | invoker | `trigger` | Machines: archiving decommissions (status decommissioned), restoring makes active, in the same write (ADR 0025 amendment). |
| `fleet.trg_machine_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Machines: decommissioning (archiving) is refused while fleet.machine_archive_reasons lists anything (SS501 with every reason). |
| `fleet.trg_machine_home_hub_not_archived()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_machine_model_brand_not_archived()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_machine_model_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Machine models: archiving is refused while fleet.machine_model_archive_reasons lists anything (SS501 with every reason). |
| `fleet.trg_machine_model_default_code()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_machine_model_renamed()` | trigger function (plpgsql) | DEFINER | `trigger` | A renamed machine model renames its machines (model and year); runs as the table owner. |
| `fleet.trg_machine_name()` | trigger function (plpgsql) | DEFINER | `trigger` | A machine's name is its model and year, e.g. Lexion 8700 (2022); no client sets it. |
| `fleet.trg_machine_references_not_archived()` | trigger function (plpgsql) | DEFINER | `trigger` | Machines: an archived model or customer cannot be chosen for a new machine or a changed reference (SS500). |
| `fleet.trg_maintenance_plan_part_insert()` | trigger function (plpgsql) | DEFINER | `trigger` | SQL writers that insert into the plan kit view (the demo data, test setups) add the row to the plan's own service work. |
| `fleet.trg_service_order_hub_not_archived()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `fleet.trg_service_order_line_part_active()` | trigger function (plpgsql) | invoker | `trigger` | A new service-order line, or a changed part on one, cannot use a part that Fleet's copy marks inactive (SS500); a part missing from the copy passes (Inventory checks the real part). The table owner is exempt. |
| `fleet.trg_service_order_machine_active()` | trigger function (plpgsql) | invoker | `trigger` | A new service order, or one moved to another machine, needs a machine that is not decommissioned (SS102) and an active customer (SS500); the API checks the same (OrderReferences). The table owner is exempt. |
| `fleet.trg_service_order_planned_kit()` | trigger function (plpgsql) | DEFINER | `trigger` | ADR 0034 amendment: sets qty_planned on every line of an order when it is completed (fleet.planned_kit_share). |
| `fleet.trg_service_order_status_guard()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `fleet.trg_service_order_work_valid()` | trigger function (plpgsql) | DEFINER | `trigger` | An order's service work is active and applies to the machine's model or brand, or to any machine (SS500); the API checks the same (RepairWorks). |
| `fleet.trg_service_work_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Service works: archiving is refused while fleet.service_work_archive_reasons lists anything (SS501 with every reason). |
| `fleet.trg_service_work_part_active()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `fleet.trg_service_work_references_active()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `procurement.anonymise_supplier_contact(bigint)` | function (plpgsql) | DEFINER | `void` | GDPR Art. 17: erases the personal data of a supplier contact (the row stays for history); idempotent. Needs Procurement.Supplier.Edit. |
| `procurement.apply_brands(timestamp with time zone,smallint[],text[],text[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one BrandCatalogChanged to the brand copy, newest event wins; the only write path of procurement.brand_snapshot. |
| `procurement.apply_employees(timestamp with time zone,uuid[],text[],text[],boolean[],uuid[])` | function (plpgsql) | DEFINER | `integer` | Applies one EmployeeDirectoryChanged to the employee copy, newest event wins; the only write path of procurement.employee_snapshot. |
| `procurement.apply_parts(timestamp with time zone,bigint[],text[],text[],text[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one PartCatalogChanged to the part copy, newest event wins; the only write path of procurement.part_snapshot. |
| `procurement.apply_warehouses(timestamp with time zone,smallint[],text[],text[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies one WarehouseCatalogChanged to the warehouse copy, newest event wins; the only write path of procurement.warehouse_snapshot. |
| `procurement.approval_required(text,numeric)` | function (sql) | DEFINER | `boolean` | Whether an order of this total needs approval: above its currency's threshold, or always without one (no FX; STAGE_7_PLAN 14.12). |
| `procurement.approve_purchase_order(bigint)` | function (plpgsql) | DEFINER | `void` | Approves an order that requires approval: never by its author, the Superadministrator included (STAGE_7_PLAN 14.12; SS301 and ck_purchase_order_four_eyes). |
| `procurement.cancel_purchase_order(bigint,text)` | function (plpgsql) | DEFINER | `void` |  |
| `procurement.expected_arrival(bigint)` | function (sql) | invoker | `date` | Today plus the longest supplier lead time of the order's lines. |
| `procurement.export_purchase_order(bigint)` | function (plpgsql) | DEFINER | `void` |  |
| `procurement.fulfil_purchase_request(bigint,integer,smallint,bigint,numeric,numeric,text)` | function (plpgsql) | DEFINER | `TABLE(purchase_order_id bigint, purchase_order_number text, error_code text, message text)` | #14: the PurchaseRequested consumer adds a recommendation's line to the consolidated draft order of the supplier and hub as the deciding user (attribution only, ADR 0024); a refusal (SS code) comes back as a row; idempotent per recommendation. |
| `procurement.post_goods_receipt(integer,smallint,text,bigint[],numeric[])` | function (plpgsql) | DEFINER | `bigint` | Creates and posts a goods receipt (ADR 0031): Receive permission and the hub; lines of released orders of the supplier and hub; no over-receipt (SS403); raises received_qty and the order status. The only write path of procurement.goods_receipt. |
| `procurement.price_at(bigint,date)` | function (sql) | invoker | `procurement.supplier_price` | The price of a supplier-part at a date: the row with the latest valid_from on or before it (ADR 0030); NULL if none. |
| `procurement.purchase_order_brand_ids(bigint)` | function (sql) | DEFINER | `smallint[]` | The brands of an order's lines by id (part copy, brand copy); -1 for a brand not copied yet, which no one manages (#53). |
| `procurement.purge_processed_messages(timestamp with time zone,timestamp with time zone,integer)` | function (plpgsql) | DEFINER | `TABLE(outbox_deleted integer, inbox_deleted integer)` | Deletes delivered outbox and handled inbox rows older than the cut-offs, one batch of each; never undelivered rows (#30). |
| `procurement.return_purchase_order_to_draft(bigint,text)` | function (plpgsql) | DEFINER | `void` | Returns a pending or released order to draft, clearing any approval and the decision of submit (STAGE_7_PLAN 14.12 item 5); brand-scoped (#53), the reason audited. |
| `procurement.submit_purchase_order(bigint)` | function (plpgsql) | DEFINER | `void` | Submits a draft: stores whether approval is required (STAGE_7_PLAN 14.12) and releases an order that needs none at once, without an approver. |
| `procurement.supplier_archive_reasons(integer)` | function (plpgsql) | invoker | `text[]` | What still uses a supplier, in the API's words; empty when it may be archived. Used by the API guard and trg_supplier_catalogue_guard (SS501). |
| `procurement.supplier_part_archive_reasons(bigint)` | function (plpgsql) | invoker | `text[]` | What still uses a part supplier, in the API's words; empty when it may be archived. Used by the API guard and trg_supplier_part_guard (SS501). |
| `procurement.trg_contact_personal_data()` | trigger function (plpgsql) | invoker | `trigger` | Supplier contacts: an insert or change needs the personal-data permission given as the trigger's argument (SS301), so a masked contact is never written back; the table owner is exempt. |
| `procurement.trg_goods_receipt_final()` | trigger function (plpgsql) | invoker | `trigger` | Refuses any change or removal of a posted goods receipt or its lines (ADR 0031 decision 5); corrections are stock adjustments. |
| `procurement.trg_po_line_total()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `procurement.trg_po_line_validate()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `procurement.trg_po_revision()` | trigger function (plpgsql) | invoker | `trigger` | Raises procurement.purchase_order.revision by one on a status change or an explicit raise (a receipt), keeps it otherwise (STAGE_7_PLAN 14.14 item 5, ADR 0031). |
| `procurement.trg_po_status_guard()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `procurement.trg_purchase_order_insert_rule()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE INSERT on purchase_order: a direct insert needs Procurement.PurchaseOrder.Create, is a draft and is created by the session user (SS301, STAGE_9_PLAN 8 R5). The table owner is exempt. |
| `procurement.trg_purchase_order_references_active()` | trigger function (plpgsql) | DEFINER | `trigger` | A new purchase order, or a changed supplier or hub, cannot use an archived supplier or a hub that Procurement's copy marks archived (SS500, STAGE_7_PLAN 4.1). |
| `procurement.trg_supplier_catalogue_guard()` | trigger function (plpgsql) | invoker | `trigger` | Suppliers: archiving is refused while procurement.supplier_archive_reasons lists anything (SS501 with every reason). |
| `procurement.trg_supplier_contact_anonymised()` | trigger function (plpgsql) | invoker | `trigger` | An anonymised supplier contact is never changed again (SS503). |
| `procurement.trg_supplier_part_guard()` | trigger function (plpgsql) | invoker | `trigger` | Part suppliers: a new or primary one needs an active supplier and part (SS500); archiving is refused while procurement.supplier_part_archive_reasons lists anything (SS501). |
| `procurement.trg_supplier_price_immutable()` | trigger function (plpgsql) | invoker | `trigger` | Prices are immutable (ADR 0030): no UPDATE, no DELETE of a price in effect (SS503); a future price may be withdrawn. |
| `procurement.trg_supplier_price_new()` | trigger function (plpgsql) | invoker | `trigger` | A new price starts today or later (SS503; the table owner, i.e. seed and tests, may back-date) and never on an archived part supplier (SS500). |
| `forecast.apply_demand_keys(bigint,bigint[],bigint[],bigint[],numeric[])` | function (plpgsql) | DEFINER | `boolean` | Applies one PartDemandKeysChanged (the whole non-trivial set) to the copy if its revision is newer; the only write path of forecast.demand_key_copy and forecast.demand_key_revision. |
| `forecast.apply_demand_week(smallint,date,bigint,bigint[],numeric[],numeric[],numeric[])` | function (plpgsql) | DEFINER | `boolean` | Applies one DemandWeekChanged (full state of a hub x week) to the copy if its revision is newer; the only write path of forecast.demand_week_copy and forecast.demand_week_revision. |
| `forecast.apply_lead_time_default(timestamp with time zone,smallint)` | function (plpgsql) | DEFINER | `integer` | Applies one LeadTimeDefaultChanged to the copy, newest event wins; the only write path of forecast.lead_time_default_copy. |
| `forecast.apply_maintenance_demand(bigint,smallint,timestamp with time zone,bigint[],date[],numeric[],numeric[],numeric[],text[],integer[],text[])` | function (plpgsql) | DEFINER | `boolean` | Applies one MaintenanceDemandCaptured (a hub's full maintenance answer) to a planning snapshot that still waits; false for an unknown or finished snapshot. The only write path of forecast.snapshot_maintenance_input and of the maintenance answers in forecast.snapshot_answer. |
| `forecast.apply_parts(timestamp with time zone,bigint[],smallint[],text[],text[],text[],text[],boolean[],text[])` | function (plpgsql) | DEFINER | `integer` | Applies one PartCatalogChanged to the part copy, newest event per part wins; an event without categories keeps the copied one; the only write path of forecast.part_snapshot. |
| `forecast.apply_primary_suppliers(timestamp with time zone,bigint[],integer[],smallint[],numeric[],numeric[],numeric[],text[])` | function (plpgsql) | DEFINER | `integer` | Applies one PrimarySupplierChanged (primary supplier, lead time, order terms and price in effect) to the copy, newest event wins; the only write path of forecast.primary_supplier_copy. |
| `forecast.apply_routes(timestamp with time zone,smallint,smallint[],numeric[],numeric[],numeric[])` | function (plpgsql) | DEFINER | `boolean` | Replaces the routes of one warehouse from a WarehouseCatalogChanged that states them, if newer than the routes copied; the only write path of forecast.route_copy. |
| `forecast.apply_stock_positions(bigint,smallint,timestamp with time zone,bigint[],numeric[],numeric[],numeric[],numeric[],boolean[],text[],timestamp with time zone[])` | function (plpgsql) | DEFINER | `boolean` | Applies one StockPositionsCaptured (a hub's full stock answer) to a planning snapshot that still waits; false for an unknown or finished snapshot. The only write path of forecast.snapshot_stock_input and of the stock answers in forecast.snapshot_answer. |
| `forecast.apply_warehouses(timestamp with time zone,smallint[],text[],text[],boolean[],boolean[])` | function (plpgsql) | DEFINER | `integer` | Applies the warehouses of one WarehouseCatalogChanged to the copy, newest event per warehouse wins; the only write path of forecast.warehouse_copy. |
| `forecast.claim_forecast_run(text,integer,integer)` | function (plpgsql) | DEFINER | `bigint` | ADR 0035: claims the oldest pending run, or a running run whose lease expired, for one worker (FOR UPDATE SKIP LOCKED); fails a run interrupted p_max_attempts times; NULL when nothing is left. |
| `forecast.clear_run_recommendations(bigint)` | function (plpgsql) | DEFINER | `integer` | ADR 0035: a run computed again after an interruption removes its own open proposals first; decided ones are never removed. |
| `forecast.enqueue_forecast_run(text,text,uuid)` | function (plpgsql) | DEFINER | `bigint` | ADR 0035: stores a pending run of the scope, or returns the scope's active run (one per scope); called by start_forecast_run and schedule_forecast_run only. |
| `forecast.expire_open_recommendations(interval)` | procedure (sql) | invoker | `procedure` |  |
| `forecast.expire_superseded_recommendations(bigint)` | function (plpgsql) | DEFINER | `integer` | STAGE_8_PLAN 5.3: expires the open proposals of earlier runs for every hub x part the run planned; returns how many. |
| `forecast.finish_forecast_run(bigint,text,text)` | function (sql) | DEFINER | `boolean` | ADR 0035: ends a running run as succeeded, or failed with p_error; only the lease's owner can; FALSE when the lease was lost. |
| `forecast.fn_classify_demand(numeric,numeric)` | function (sql) | invoker | `character varying` | Syntetos-Boylan class from ADI and CV² using the ranges in ref.demand_class. |
| `forecast.link_recommendation_document(bigint,bigint,bigint)` | function (plpgsql) | DEFINER | `boolean` | #14: TransferApproved or an accepted PurchaseRequestAnswered names the document of an accepted or overridden recommendation; false when it is no longer decided. |
| `forecast.promote_model(integer,numeric)` | function (plpgsql) | DEFINER | `boolean` | Promotes a candidate only if its weighted RMSSE on the validation origins is &gt;= 10 % lower than the best of the BA's five benchmarks; retires the previous active model atomically (STAGE_8_PLAN 4.2, 12.1 F4). |
| `forecast.promote_policy(integer,numeric)` | function (plpgsql) | DEFINER | `boolean` | ADR 0034 amendment 6: activates a class version only if its served policy (chosen on validation origins 1-4) is &gt;= 10 % below the best of the BA's five on origins 5-6; records the standalone model's gate for information; retires the previous active version atomically. |
| `forecast.purge_prediction_tries(integer)` | function (plpgsql) | DEFINER | `integer` | STAGE_8_PLAN 15.36: deletes the records of try-a-series calls older than p_days (never fewer than 90); called by every forecast run. |
| `forecast.purge_processed_messages(timestamp with time zone,timestamp with time zone,integer)` | function (plpgsql) | DEFINER | `TABLE(outbox_deleted integer, inbox_deleted integer)` | Deletes delivered outbox and handled inbox rows older than the cut-offs, one batch of each; never undelivered rows (#30). |
| `forecast.record_prediction_try(integer,text,forecast.forecast_method,boolean)` | function (plpgsql) | DEFINER | `bigint` | STAGE_8_PLAN 15.36: records one call of POST /predictions for the signed-in user; needs Forecasting.Prediction.Try (the DB twin of the endpoint). |
| `forecast.record_recommendation_decision(bigint,text,numeric,text,boolean)` | function (plpgsql) | DEFINER | `void` | #14, #657: accept, override (quantity and reason) or reject an open recommendation; needs Forecasting.Recommendation.Decide and the part's brand in the user's scope unless DecideAnyBrand (the DB twin of the decide endpoints). p_in_batch marks a purchase accepted in a batch, which needs a known EUR price. |
| `forecast.renew_forecast_lease(bigint,text,integer)` | function (sql) | DEFINER | `boolean` | ADR 0035: the heartbeat; renews the lease only for its owner while the run is running; FALSE when the lease was lost. |
| `forecast.reopen_recommendation(bigint,text)` | function (plpgsql) | DEFINER | `boolean` | #14: TransferRejected, TransferCancelled or a refused PurchaseRequestAnswered returns an accepted or overridden recommendation to open; the reason is kept in the audit trail. |
| `forecast.schedule_forecast_run(text)` | function (sql) | DEFINER | `bigint` | ADR 0035: the weekly job's request for a forecast run (no user); returns the scope's active run if there is one. |
| `forecast.set_model_pinned(integer,boolean,text)` | function (plpgsql) | DEFINER | `boolean` | ADR 0034 amendment 4: pins or unpins a model version (a pinned model keeps its file); needs Forecasting.Model.Manage; audited. |
| `forecast.start_forecast_run(text)` | function (plpgsql) | DEFINER | `bigint` | ADR 0035: a user's request for a forecast run; needs Forecasting.Run.Start (the DB twin of POST /runs); returns the scope's active run if there is one. |
| `forecast.trg_model_status_guard()` | trigger function (plpgsql) | invoker | `trigger` |  |
| `audit.purge_expired(interval)` | procedure (plpgsql) | DEFINER | `procedure` | Drops audit partitions older than the retention period (default and minimum 180 days, BA 2.8). Runs as its owner; called daily by the job reporting.audit-purge. |
| `audit.record_history(text,text,integer,integer)` | function (plpgsql) | DEFINER | `TABLE(occurred_at timestamp with time zone, action character varying, user_id uuid, changed_columns text[], old_values jsonb, new_values jsonb, reason character varying, total_count bigint)` | Change history of one record of an allow-listed catalogue table (audit.history_table), newest first (ADR 0025). |
| `audit.trg_row_audit()` | trigger function (plpgsql) | DEFINER | `trigger` | AFTER ROW trigger writing changed columns into audit.audit_log; record_id = id column or the *_id columns of a composite key; arguments = excluded columns (PII, secrets). |
| `staging.load_demand_history(bigint)` | function (plpgsql) | invoker | `integer` |  |
| `staging.load_part_catalog(bigint)` | function (plpgsql) | invoker | `integer` |  |
| `staging.process_batch(bigint,numeric)` | function (plpgsql) | DEFINER | `raw.import_batch` | Validates a raw batch into staging and loads core tables if the share of invalid rows &lt;= threshold (default 5 %). Returns the load report. |
| `staging.validate_demand_history(bigint)` | function (plpgsql) | invoker | `integer` |  |
| `staging.validate_part_catalog(bigint)` | function (plpgsql) | invoker | `integer` |  |
| `mart.audit_ledger(text,text,text,text,timestamp with time zone,timestamp with time zone,timestamp with time zone,bigint,integer)` | function (plpgsql) | DEFINER | `TABLE(id bigint, occurred_at timestamp with time zone, action character varying, table_name character varying, record_id character varying, changed_columns text[], old_values jsonb, new_values jsonb, reason character varying, user_name text, actor_masked text, db_role name)` | The audit ledger (UC08, US18; 9d): newest first, filtered, keyset-paged on (occurred_at, id), at most 200 rows; needs Audit.Log.View (SS301). |
| `mart.holds_demo_data()` | function (sql) | DEFINER | `boolean` | True when the demo dataset (T001) is loaded: its import batches carry fixed file hashes. The KPI dashboard labels KPI-04 and KPI-05 with it. |
| `mart.kpi_dashboard()` | function (plpgsql) | DEFINER | `TABLE(kpi_code text, value numeric, target numeric, as_of timestamp with time zone, sample_size bigint, breakdown jsonb, source_id bigint)` | The KPI dashboard's figures (STAGE_9_PLAN 1): KPI-02 to KPI-05 with target, as-of time, sample, breakdown and source record (KPI-03: the run); needs Reporting.Kpi.View (SS301). |
| `mart.refresh_all()` | procedure (plpgsql) | DEFINER | `procedure` | Refreshes the data marts (concurrently once populated) and logs duration/rows/failures. Nightly Quartz.NET job and after imports. |
| `util.current_app_permissions()` | function (sql) | invoker | `text[]` | Permissions of the application user of the current transaction (GUC app.user_permissions set by the EF Core interceptor, ADR 0028); empty for system jobs. |
| `util.current_app_roles()` | function (sql) | invoker | `text[]` | Role codes of the application user of the current transaction (GUC app.user_roles set by the EF Core interceptor); empty for system jobs. |
| `util.current_app_user()` | function (sql) | invoker | `uuid` | Application user of the current transaction (GUC app.user_id set by the EF Core interceptor); NULL for system jobs. |
| `util.current_brand_ids()` | function (sql) | invoker | `smallint[]` | Brand ids of the application user's brand scope (GUC app.brand_ids set by the EF Core interceptor from the ss:brand claims, #53); empty without any. |
| `util.current_home_warehouse_id()` | function (sql) | invoker | `smallint` | Home warehouse of the application user of the current transaction (GUC app.home_warehouse_id set by the EF Core interceptor); NULL if the user has none. |
| `util.current_warehouse_ids()` | function (sql) | invoker | `smallint[]` | Hubs the application user of the current transaction may write at (GUC app.warehouse_ids set by the EF Core interceptor, ADR 0026); empty if none. |
| `util.ensure_monthly_partitions(regclass,date,integer)` | function (plpgsql) | invoker | `integer` | Creates missing monthly RANGE partitions of a partitioned table; returns the number created. |
| `util.mask_email(text)` | function (sql) | invoker | `text` | An e-mail address is fully hidden from roles without access to personal data (one masking rule): always NULL. |
| `util.mask_name(text)` | function (sql) | invoker | `text` | Masks a person's name to initials, e.g. J. P. (one masking rule, STAGE_7_PLAN 14.7). |
| `util.mask_phone(text)` | function (sql) | invoker | `text` | A phone number is fully hidden from roles without access to personal data (one masking rule): always NULL. |
| `util.next_document_number(text,timestamp with time zone)` | function (plpgsql) | invoker | `text` | Returns the next gap-less document number, e.g. SO-2026-000412. Runs inside the caller's transaction, so a rollback releases nothing and no gap appears. |
| `util.pseudonymise(text)` | function (plpgsql) | invoker | `bytea` | Keyed HMAC-SHA256 pseudonym of an external identifier (GDPR Art. 4(5)). Key supplied per session via app.pseudonym_key. |
| `util.raise_archived_reference(text,text)` | function (plpgsql) | invoker | `void` | Raises SS500 "The &lt;what&gt; &lt;code&gt; is archived and cannot be chosen." for a document write that chooses an archived record; the C# twin is CatalogErrors.ArchivedReference (STAGE_7_PLAN 4.1). |
| `util.require_any_permission(text)` | function (plpgsql) | invoker | `uuid` | Returns the session user if it holds any of the "\|"-separated permissions, otherwise raises SS301 (ADR 0028, #232). |
| `util.require_app_user()` | function (plpgsql) | invoker | `uuid` |  |
| `util.require_brand_scope(text,smallint[],text)` | function (plpgsql) | invoker | `void` | The database twin of the API's brand scope (#53): passes with the "any brand" permission or when every brand of the document is in app.brand_ids; otherwise SS301. |
| `util.require_hub(smallint)` | function (plpgsql) | invoker | `uuid` | Returns the session user if the user may write at the hub (Organisation.Scope.AllHubs, or the hub in app.warehouse_ids), otherwise raises SS302. Writes only (ADR 0026, ADR 0028). |
| `util.require_permission(text)` | function (plpgsql) | invoker | `uuid` | Returns the session user if it holds the permission (app.user_permissions), otherwise raises SS301 (ADR 0028). |
| `util.require_role(text[])` | function (plpgsql) | invoker | `uuid` | Returns the session user if the session roles (app.user_roles) include one of the roles, otherwise raises SS301 (defence in depth behind API authorisation). |
| `util.trg_assign_document_number()` | trigger function (plpgsql) | DEFINER | `trigger` |  |
| `util.trg_forbid_modification()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE UPDATE/DELETE trigger for append-only tables (stock ledger, audit log). |
| `util.trg_require_write_permission()` | trigger function (plpgsql) | invoker | `trigger` | Row trigger of catalogue tables: an insert, change (or delete) and archive need the permission of the first, second and third argument (SS301, #232); only the table owner is exempt. |
| `util.trg_set_updated_at()` | trigger function (plpgsql) | invoker | `trigger` | BEFORE UPDATE trigger: sets updated_at = now(). |
| `util.try_date(text)` | function (plpgsql) | invoker | `date` | Casts an ISO-8601 date (YYYY-MM-DD) to date; NULL if invalid. |
| `util.try_numeric(text)` | function (plpgsql) | invoker | `numeric` | Casts text to numeric (accepts decimal comma); NULL if not a number. |
