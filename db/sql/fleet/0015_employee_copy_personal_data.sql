-- =============================================================================
-- Fleet 0015 — the employee copy's display name hidden from app_read (security fix, STAGE_7_PLAN 12.1).
-- As inventory/0030: fleet/0014 gave app_read the whole copy (and the schema's default privileges would too), so the
-- reporting login could read every employee's name. app_read now reads every column but display_name; the logins that
-- host Fleet read the whole row through app_write, which record history needs.
-- =============================================================================

REVOKE SELECT ON fleet.employee_snapshot FROM app_read;
GRANT SELECT (employee_id, code, is_active, account_id, source_occurred_at, updated_at) ON fleet.employee_snapshot TO app_read;
GRANT SELECT ON fleet.employee_snapshot TO app_write;
