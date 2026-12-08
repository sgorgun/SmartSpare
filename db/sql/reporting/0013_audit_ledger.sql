-- =============================================================================
-- Reporting 0013 — the audit ledger in mart (PR 9d; STAGE_9_PLAN 3; #307 UC08 US18, #15's first half).
-- (a) mart.v_audit_log_masked: the masked audit trail, moved from audit (MODULE_MAPPING 3.1 X19, X21). app_audit and
--     app_admin read it as before; the reporting role (app_read) reads every column but the actor's login (user_name),
--     so finding (a) of util.v_privilege_findings stays empty and no personal column reaches it (STAGE_7_PLAN 14.7).
-- (b) audit.v_audit_log_masked stays as a deprecated alias of (a), same columns and grants, until after 16 February 2027
--     (the owner's decision P5: no breaking change, backward compatible with v0.8.0; dropped by #504).
-- (c) mart.audit_ledger(...): the database twin of GET /api/v1/reporting/audit. It checks Audit.Log.View (the existing
--     permission "Read the audit trail": administrators and the sponsor) and
--     returns the newest entries first, filtered by table, record, actor login, action and time range, with keyset paging
--     on (occurred_at, id).
-- (d) util.v_privilege_findings lists mart.v_audit_log_masked.user_name as a personal column (finding (b)); everything
--     else is unchanged from reporting/0010.
-- =============================================================================

CREATE VIEW mart.v_audit_log_masked AS
SELECT a.id, a.occurred_at, a.action, a.table_name, a.record_id, a.changed_columns,
       a.old_values, a.new_values, a.reason,
       u.user_name, util.mask_name(e.full_name) AS actor_masked, a.db_role
FROM audit.audit_log a
LEFT JOIN iam.app_user u ON u.id = a.user_id
LEFT JOIN iam.employee e ON e.id = u.employee_id;
COMMENT ON VIEW mart.v_audit_log_masked IS
    'Audit trail with the actor''s name masked (UC08, US18; moved from audit in 9d). app_read reads every column but user_name.';
GRANT SELECT ON mart.v_audit_log_masked TO app_audit;
GRANT SELECT ON mart.v_audit_log_masked TO app_admin;
-- mart's default privileges give app_read every new view whole: take it back, then grant the columns.
REVOKE SELECT ON mart.v_audit_log_masked FROM app_read;
GRANT SELECT (id, occurred_at, action, table_name, record_id, changed_columns, old_values, new_values, reason, actor_masked, db_role)
    ON mart.v_audit_log_masked TO app_read;

CREATE OR REPLACE VIEW audit.v_audit_log_masked AS
SELECT id, occurred_at, action, table_name, record_id, changed_columns, old_values, new_values, reason,
       user_name, actor_masked, db_role
FROM mart.v_audit_log_masked;
COMMENT ON VIEW audit.v_audit_log_masked IS
    'Deprecated alias of mart.v_audit_log_masked (9d, decision P5); kept until after 16 February 2027 (#504).';

CREATE FUNCTION mart.audit_ledger(
    p_table text, p_record text, p_actor text, p_action text, p_from timestamptz, p_to timestamptz,
    p_before_at timestamptz, p_before_id bigint, p_limit integer)
RETURNS TABLE (id bigint, occurred_at timestamptz, action varchar, table_name varchar, record_id varchar,
               changed_columns text[], old_values jsonb, new_values jsonb, reason varchar, user_name text,
               actor_masked text, db_role name)
LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    PERFORM util.require_permission('Audit.Log.View');

    RETURN QUERY
    SELECT v.id, v.occurred_at, v.action, v.table_name, v.record_id, v.changed_columns, v.old_values, v.new_values,
           v.reason, v.user_name::text, v.actor_masked, v.db_role
    FROM mart.v_audit_log_masked v
    WHERE (p_table IS NULL OR v.table_name = p_table)
      AND (p_record IS NULL OR v.record_id = p_record)
      AND (p_actor IS NULL OR v.user_name = p_actor)
      AND (p_action IS NULL OR v.action = p_action)
      AND (p_from IS NULL OR v.occurred_at >= p_from)
      AND (p_to IS NULL OR v.occurred_at < p_to)
      AND (p_before_at IS NULL OR (v.occurred_at, v.id) < (p_before_at, coalesce(p_before_id, 9223372036854775807)))
    ORDER BY v.occurred_at DESC, v.id DESC
    LIMIT least(greatest(coalesce(p_limit, 50), 1), 200);
END $$;
COMMENT ON FUNCTION mart.audit_ledger(text, text, text, text, timestamptz, timestamptz, timestamptz, bigint, integer) IS
    'The audit ledger (UC08, US18; 9d): newest first, filtered, keyset-paged on (occurred_at, id), at most 200 rows; needs Audit.Log.View (SS301).';
REVOKE EXECUTE ON FUNCTION mart.audit_ledger(text, text, text, text, timestamptz, timestamptz, timestamptz, bigint, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION mart.audit_ledger(text, text, text, text, timestamptz, timestamptz, timestamptz, bigint, integer) TO app_read;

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
             ('fleet.customer', 'name'),
             ('mart.v_audit_log_masked', 'user_name')) AS pd (t, col)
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
