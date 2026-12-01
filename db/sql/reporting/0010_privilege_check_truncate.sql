-- =============================================================================
-- Reporting 0010 — no application role may TRUNCATE (STAGE_7_PLAN 14.18, ADR 0032).
-- The append-only rules of the stock ledger, the audit trail and the price history are triggers on UPDATE and DELETE;
-- TRUNCATE fires neither. So TRUNCATE stays with the owner the migrations and the demo refresh run as
-- (smartspare_owner, which smartspare_migrator joins): finding (h) lists every application group role and every
-- application login, the service logins included, that may truncate a table. Everything else is unchanged from
-- reporting/0009, which runs in this context for the reason given in reporting/0007.
-- =============================================================================

CREATE OR REPLACE VIEW util.v_privilege_findings AS
-- (a) tables / views in business schemas that app_read cannot read at all
SELECT 'app_read cannot SELECT' AS finding, n.nspname || '.' || c.relname AS object_name
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname IN ('ref', 'catalog', 'inventory', 'fleet', 'procurement', 'forecast', 'mart')
  AND c.relkind IN ('r', 'p', 'v', 'm') AND NOT c.relispartition
  AND NOT has_table_privilege('app_read', c.oid, 'SELECT')
  AND NOT has_any_column_privilege('app_read', c.oid, 'SELECT')
UNION ALL
-- (b) personal-data columns readable by app_read (masked views are the way to show them)
SELECT 'app_read can read personal data column', pd.t || '.' || pd.col
FROM (VALUES ('iam.employee', 'full_name'), ('iam.employee', 'email'), ('iam.employee', 'phone'),
             ('iam.app_user', 'password_hash'),
             ('inventory.employee_snapshot', 'display_name'), ('procurement.employee_snapshot', 'display_name'),
             ('fleet.employee_snapshot', 'display_name'),
             ('procurement.supplier_contact', 'full_name'), ('procurement.supplier_contact', 'job_title'),
             ('procurement.supplier_contact', 'email'), ('procurement.supplier_contact', 'phone'),
             ('procurement.supplier_contact', 'note'),
             ('fleet.customer', 'name')) AS pd (t, col)
JOIN pg_attribute a ON a.attrelid = to_regclass(pd.t) AND a.attname = pd.col AND NOT a.attisdropped
WHERE has_column_privilege('app_read', a.attrelid, a.attnum, 'SELECT')
UNION ALL
-- (c) functions executable by PUBLIC
SELECT 'function executable by PUBLIC', p.oid::regprocedure::text
FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
WHERE n.nspname IN ('util', 'iam', 'catalog', 'inventory', 'fleet', 'procurement', 'forecast', 'audit', 'raw', 'staging', 'mart', 'ref')
  AND has_function_privilege('public', p.oid, 'EXECUTE')
UNION ALL
-- (d) SECURITY DEFINER without a pinned search_path (search_path hijacking)
SELECT 'SECURITY DEFINER without search_path', p.oid::regprocedure::text
FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND NOT EXISTS (SELECT 1 FROM unnest(p.proconfig) cfg WHERE cfg LIKE 'search_path=%')
UNION ALL
-- (e) application login roles that are superuser or can bypass RLS / create roles
SELECT 'privileged application login', r.rolname::text
FROM pg_roles r
WHERE r.rolname IN ('smartspare_api', 'smartspare_jobs', 'smartspare_reporting', 'smartspare_migrator')
  AND (r.rolsuper OR r.rolbypassrls OR r.rolcreaterole OR r.rolcreatedb)
UNION ALL
-- (f) application roles able to modify append-only or trigger-maintained tables
SELECT 'write privilege on protected table', r || ' -> ' || t
FROM unnest(ARRAY['app_write', 'app_ml', 'app_read']) AS r,
     unnest(ARRAY['inventory.stock_balance', 'audit.audit_log', 'inventory.stock_reservation']) AS t
WHERE has_table_privilege(r, t, 'UPDATE') OR has_table_privilege(r, t, 'DELETE')
UNION ALL
SELECT 'UPDATE/DELETE privilege on ledger', r
FROM unnest(ARRAY['app_write', 'app_ml', 'app_read', 'app_admin']) AS r
WHERE has_table_privilege(r, 'inventory.stock_movement', 'UPDATE') OR has_table_privilege(r, 'inventory.stock_movement', 'DELETE')
UNION ALL
-- (g) direct writes on Identity's rights projection (ADR 0026: only iam.apply_responsibilities changes it)
SELECT 'direct write privilege on rights projection', r || ' -> ' || t
FROM unnest(ARRAY['app_write', 'app_ml', 'app_read', 'app_admin']) AS r,
     unnest(ARRAY['iam.employee_responsibility', 'iam.responsibility_source']) AS t
WHERE has_table_privilege(r, t, 'INSERT') OR has_table_privilege(r, t, 'UPDATE') OR has_table_privilege(r, t, 'DELETE')
UNION ALL
-- (h) TRUNCATE bypasses the append-only triggers: only the owner the migrations and the demo refresh run as may use it
SELECT 'TRUNCATE privilege for an application role', r.rolname || ' -> ' || n.nspname || '.' || c.relname
FROM pg_roles r
CROSS JOIN pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE (r.rolname LIKE 'app\_%' OR r.rolname LIKE 'smartspare\_%')
  AND r.rolname NOT IN ('smartspare_owner', 'smartspare_migrator')
  AND NOT r.rolsuper
  AND c.relkind IN ('r', 'p') AND NOT c.relispartition
  AND n.nspname IN ('ref', 'catalog', 'inventory', 'raw', 'staging', 'fleet', 'procurement', 'forecast', 'mart', 'iam', 'audit', 'util')
  AND has_table_privilege(r.oid, c.oid, 'TRUNCATE');
