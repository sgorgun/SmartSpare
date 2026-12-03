-- =============================================================================
-- Forecasting 0015 — the planning snapshot, stock side (migration PlanningSnapshot, PR 8g1a2, STAGE_8_PLAN 2.2, #335).
-- forecast.planning_snapshot is asked for by Forecasting (the run of 8g2, the job forecasting.planning-snapshot), with the
-- hubs active in the warehouse copy; PlanningSnapshotRequested goes out in the same transaction. Inventory answers every
-- active hub with StockPositionsCaptured, which forecast.apply_stock_positions stores: it replaces the hub's lines of a
-- snapshot that still waits and records the answer in forecast.snapshot_answer; an answer for an unknown or finished
-- snapshot changes nothing (false). The snapshot is complete when every expected hub answered, timed out after 10 minutes.
-- The input tables are written only by the apply function, executable only by the logins that host the Forecasting module.
-- =============================================================================

GRANT SELECT ON forecast.planning_snapshot, forecast.snapshot_answer, forecast.snapshot_stock_input TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.planning_snapshot TO app_write, app_ml;
GRANT UPDATE (status, finished_at, missing) ON forecast.planning_snapshot TO app_write, app_ml;
GRANT USAGE ON SEQUENCE forecast.planning_snapshot_id_seq TO app_write, app_ml;
GRANT SELECT ON forecast.warehouse_copy TO app_write;

CREATE FUNCTION forecast.apply_stock_positions(
    p_snapshot_id bigint, p_warehouse_id smallint, p_captured_at timestamptz,
    p_parts bigint[], p_available numeric[], p_in_transit numeric[], p_safety numeric[], p_max numeric[],
    p_marked boolean[], p_set_by text[], p_set_at timestamptz[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_count integer := coalesce(cardinality(p_parts), 0);
BEGIN
    IF coalesce(cardinality(p_available), 0) <> v_count OR coalesce(cardinality(p_in_transit), 0) <> v_count
       OR coalesce(cardinality(p_safety), 0) <> v_count OR coalesce(cardinality(p_max), 0) <> v_count
       OR coalesce(cardinality(p_marked), 0) <> v_count OR coalesce(cardinality(p_set_by), 0) <> v_count
       OR coalesce(cardinality(p_set_at), 0) <> v_count THEN
        RAISE EXCEPTION 'Stock position arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- The snapshot row is the lock: an answer is applied only while the snapshot waits, never after it finished.
    PERFORM 1 FROM forecast.planning_snapshot s WHERE s.id = p_snapshot_id AND s.status = 'awaiting' FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;

    DELETE FROM forecast.snapshot_stock_input WHERE snapshot_id = p_snapshot_id AND warehouse_id = p_warehouse_id;
    INSERT INTO forecast.snapshot_stock_input (snapshot_id, warehouse_id, part_id, available_qty, in_transit_qty, safety_stock_qty,
                                               max_stock_qty, levels_set_by_planner, levels_set_by, levels_set_at)
    SELECT p_snapshot_id, p_warehouse_id, x.part_id, x.available, x.in_transit, x.safety, x.max_qty, x.marked, x.set_by, x.set_at
    FROM unnest(p_parts, p_available, p_in_transit, p_safety, p_max, p_marked, p_set_by, p_set_at)
         AS x (part_id, available, in_transit, safety, max_qty, marked, set_by, set_at)
    ORDER BY x.part_id;

    INSERT INTO forecast.snapshot_answer AS a (snapshot_id, warehouse_id, source, captured_at, line_count, answered_at)
    VALUES (p_snapshot_id, p_warehouse_id, 'stock', p_captured_at, v_count, now())
    ON CONFLICT (snapshot_id, warehouse_id, source) DO UPDATE
        SET captured_at = EXCLUDED.captured_at, line_count = EXCLUDED.line_count, answered_at = now();
    RETURN true;
END $$;
COMMENT ON FUNCTION forecast.apply_stock_positions(bigint, smallint, timestamptz, bigint[], numeric[], numeric[], numeric[], numeric[], boolean[], text[], timestamptz[]) IS
    'Applies one StockPositionsCaptured (a hub''s full stock answer) to a planning snapshot that still waits; false for an unknown or finished snapshot. The only write path of forecast.snapshot_stock_input and of the stock answers in forecast.snapshot_answer.';

REVOKE EXECUTE ON FUNCTION forecast.apply_stock_positions(bigint, smallint, timestamptz, bigint[], numeric[], numeric[], numeric[], numeric[], boolean[], text[], timestamptz[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_stock_positions(bigint, smallint, timestamptz, bigint[], numeric[], numeric[], numeric[], numeric[], boolean[], text[], timestamptz[]) TO smartspare_api, smartspare_forecasting;
