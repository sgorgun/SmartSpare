-- =============================================================================
-- Forecasting 0016 — the planning snapshot, maintenance side (migration SnapshotMaintenance, PR 8g1b1, STAGE_8_PLAN 2.3, #347).
-- Fleet answers every active hub with MaintenanceDemandCaptured: the kits of the services its machines' plans are projected to
-- fall due within the horizon, calibrated by the attach rate (14.3), and the unheld kits of open service orders.
-- forecast.apply_maintenance_demand stores them for a snapshot that still waits and records the answer in
-- forecast.snapshot_answer (source 'maintenance'); an answer for an unknown or finished snapshot changes nothing (false).
-- A forecast run's snapshot now waits for both sources; a backtest snapshot for the maintenance answer only.
-- =============================================================================

GRANT SELECT ON forecast.snapshot_maintenance_input TO app_read, app_write, app_ml;

CREATE FUNCTION forecast.apply_maintenance_demand(
    p_snapshot_id bigint, p_warehouse_id smallint, p_captured_at timestamptz,
    p_parts bigint[], p_weeks date[], p_quantity numeric[], p_uncalibrated numeric[], p_rate numeric[],
    p_source text[], p_machines integer[], p_models text[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_lines integer := coalesce(cardinality(p_parts), 0);
BEGIN
    IF coalesce(cardinality(p_weeks), 0) <> v_lines OR coalesce(cardinality(p_quantity), 0) <> v_lines
       OR coalesce(cardinality(p_uncalibrated), 0) <> v_lines OR coalesce(cardinality(p_rate), 0) <> v_lines
       OR coalesce(cardinality(p_source), 0) <> v_lines OR coalesce(cardinality(p_machines), 0) <> v_lines
       OR coalesce(cardinality(p_models), 0) <> v_lines THEN
        RAISE EXCEPTION 'Maintenance demand arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- The snapshot row is the lock: an answer is applied only while the snapshot waits, never after it finished.
    PERFORM 1 FROM forecast.planning_snapshot s WHERE s.id = p_snapshot_id AND s.status = 'awaiting' FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;

    DELETE FROM forecast.snapshot_maintenance_input WHERE snapshot_id = p_snapshot_id AND warehouse_id = p_warehouse_id;
    INSERT INTO forecast.snapshot_maintenance_input (snapshot_id, warehouse_id, part_id, week_start, source, quantity, uncalibrated_qty,
                                                     attach_rate, machine_count, machine_model_ids)
    SELECT p_snapshot_id, p_warehouse_id, x.part_id, x.week_start, x.source, x.quantity, x.uncalibrated, x.rate, x.machines,
           coalesce(string_to_array(nullif(x.models, ''), ',')::integer[], '{}')
    FROM unnest(p_parts, p_weeks, p_quantity, p_uncalibrated, p_rate, p_source, p_machines, p_models)
         AS x (part_id, week_start, quantity, uncalibrated, rate, source, machines, models)
    ORDER BY x.part_id, x.week_start, x.source;

    INSERT INTO forecast.snapshot_answer AS a (snapshot_id, warehouse_id, source, captured_at, line_count, answered_at)
    VALUES (p_snapshot_id, p_warehouse_id, 'maintenance', p_captured_at, v_lines, now())
    ON CONFLICT (snapshot_id, warehouse_id, source) DO UPDATE
        SET captured_at = EXCLUDED.captured_at, line_count = EXCLUDED.line_count, answered_at = now();
    RETURN true;
END $$;
COMMENT ON FUNCTION forecast.apply_maintenance_demand(bigint, smallint, timestamptz, bigint[], date[], numeric[], numeric[], numeric[], text[], integer[], text[]) IS
    'Applies one MaintenanceDemandCaptured (a hub''s full maintenance answer) to a planning snapshot that still waits; false for an unknown or finished snapshot. The only write path of forecast.snapshot_maintenance_input and of the maintenance answers in forecast.snapshot_answer.';

REVOKE EXECUTE ON FUNCTION forecast.apply_maintenance_demand(bigint, smallint, timestamptz, bigint[], date[], numeric[], numeric[], numeric[], text[], integer[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_maintenance_demand(bigint, smallint, timestamptz, bigint[], date[], numeric[], numeric[], numeric[], text[], integer[], text[]) TO smartspare_api, smartspare_forecasting;
