-- =============================================================================
-- Inventory 0042 — unflagging exceptional demand (migration UnflagExceptionalDemand, PR 8d, #104, US08).
-- inventory.flag_exceptional_demand (0002, permission check from 0015) had no counterpart: a flag could only be removed by
-- the owner. inventory.unflag_exceptional_demand removes it with the user's reason (app.reason, into the audit trail),
-- needs the same permission (Inventory.Demand.Flag, the DB twin of the API policy) and refuses a line that is not flagged
-- (no_data_found; the API answers 404 first). The trigger of inventory/0039 marks the week dirty, so the line returns to Forecasting's series.
-- =============================================================================

CREATE FUNCTION inventory.unflag_exceptional_demand(p_movement_id bigint, p_occurred_at timestamptz, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Inventory.Demand.Flag');
BEGIN
    IF length(btrim(coalesce(p_reason, ''))) < 5 THEN
        RAISE EXCEPTION 'A reason of at least 5 characters is required to unflag demand' USING ERRCODE = 'check_violation';
    END IF;
    PERFORM set_config('app.reason', p_reason, true);
    DELETE FROM inventory.demand_exception WHERE movement_id = p_movement_id AND movement_occurred_at = p_occurred_at;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Movement % is not flagged as exceptional demand', p_movement_id USING ERRCODE = 'no_data_found';
    END IF;
END $$;
COMMENT ON FUNCTION inventory.unflag_exceptional_demand(bigint, timestamptz, text) IS
    'US08: removes an exceptional-demand flag with the user''s reason (audit trail); needs Inventory.Demand.Flag; no_data_found if the line is not flagged.';
REVOKE EXECUTE ON FUNCTION inventory.unflag_exceptional_demand(bigint, timestamptz, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.unflag_exceptional_demand(bigint, timestamptz, text) TO app_write;
