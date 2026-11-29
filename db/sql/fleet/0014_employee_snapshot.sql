-- =============================================================================
-- Fleet 0014 — the employee copy (ADR 0029 amendment 2, PR 7l1a).
-- Fleet's catalogues (customers, machine models, machines, service works; STAGE_7_PLAN 3.5) show who changed a record
-- in its history. fleet.employee_snapshot is fed by EmployeeDirectoryChanged (newest event wins per employee) and
-- filled the first time by identity.employee-publish; it holds the display name (personal data: Identity's
-- anonymisation sends the anonymised name). It is read-only: fleet.apply_employees (SECURITY DEFINER), which the
-- consumer calls, is its only write path, executable only by the logins that host the Fleet module.
-- =============================================================================

GRANT SELECT ON fleet.employee_snapshot TO app_read;

CREATE FUNCTION fleet.apply_employees(
    p_occurred_at timestamptz, p_ids uuid[], p_codes text[], p_names text[], p_active boolean[], p_accounts uuid[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO fleet.employee_snapshot AS s (employee_id, code, display_name, is_active, account_id, source_occurred_at, updated_at)
    SELECT x.employee_id, x.code, x.display_name, x.is_active, x.account_id, p_occurred_at, now()
    FROM unnest(p_ids, p_codes, p_names, p_active, p_accounts) AS x (employee_id, code, display_name, is_active, account_id)
    ON CONFLICT (employee_id) DO UPDATE
       SET code = EXCLUDED.code, display_name = EXCLUDED.display_name, is_active = EXCLUDED.is_active, account_id = EXCLUDED.account_id,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION fleet.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) IS
    'Applies one EmployeeDirectoryChanged to the employee copy, newest event wins; the only write path of fleet.employee_snapshot.';

REVOKE EXECUTE ON FUNCTION fleet.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION fleet.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) TO smartspare_api, smartspare_fleet;
