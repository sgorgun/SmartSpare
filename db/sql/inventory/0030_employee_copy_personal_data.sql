-- =============================================================================
-- Inventory 0030 — the employee copy's display name hidden from app_read (security fix, STAGE_7_PLAN 12.1).
-- The display name is personal data. iam.employee keeps full_name from app_read (reporting), but inventory/0026
-- granted the whole copy to app_read and app_ml, so the reporting login could read every employee's name here.
-- app_read now reads every column but display_name (app_ml inherits that through app_read); the logins that host
-- Inventory read the whole row through app_write, which assignments and record history need.
-- =============================================================================

REVOKE SELECT ON inventory.employee_snapshot FROM app_read, app_ml;
GRANT SELECT (employee_id, code, is_active, account_id, source_occurred_at, updated_at) ON inventory.employee_snapshot TO app_read;
GRANT SELECT ON inventory.employee_snapshot TO app_write;
