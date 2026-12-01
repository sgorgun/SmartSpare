-- =============================================================================
-- Forecasting 0006 — the weekly demand copy (migration DemandWeekCopy, PR 8c1, ADR 0034 decision 1 and its amendment).
-- forecast.demand_week_copy holds Inventory's demand per hub x ISO week x part, split into sale, repair and planned kit;
-- forecast.demand_week_revision the newest revision applied per hub x week. Both are written only by
-- forecast.apply_demand_week (full state per hub x week, newer revision wins), executable only by the logins that host the
-- Forecasting module. The forecast trains on sale + repair; planned kits come from the maintenance projection.
-- =============================================================================

GRANT SELECT ON forecast.demand_week_copy, forecast.demand_week_revision TO app_read, app_ml;

CREATE FUNCTION forecast.apply_demand_week(
    p_warehouse_id smallint, p_week_start date, p_revision bigint,
    p_parts bigint[], p_sale numeric[], p_repair numeric[], p_planned_kit numeric[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_applied boolean;
BEGIN
    IF cardinality(p_parts) IS DISTINCT FROM cardinality(p_sale) OR cardinality(p_parts) IS DISTINCT FROM cardinality(p_repair)
       OR cardinality(p_parts) IS DISTINCT FROM cardinality(p_planned_kit) THEN
        RAISE EXCEPTION 'Demand week arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- The revision row is the lock of the week: concurrent events of the same week apply one after the other.
    INSERT INTO forecast.demand_week_revision AS r (warehouse_id, week_start, revision, applied_at)
    VALUES (p_warehouse_id, p_week_start, p_revision, now())
    ON CONFLICT (warehouse_id, week_start) DO UPDATE SET revision = EXCLUDED.revision, applied_at = now()
     WHERE r.revision < EXCLUDED.revision          -- an older or repeated event never overwrites a newer one
    RETURNING true INTO v_applied;
    IF v_applied IS NULL THEN
        RETURN false;
    END IF;

    DELETE FROM forecast.demand_week_copy WHERE warehouse_id = p_warehouse_id AND week_start = p_week_start;
    INSERT INTO forecast.demand_week_copy (warehouse_id, week_start, part_id, sale_qty, repair_qty, planned_kit_qty)
    SELECT p_warehouse_id, p_week_start, x.part_id, x.sale_qty, x.repair_qty, x.planned_kit_qty
    FROM unnest(p_parts, p_sale, p_repair, p_planned_kit) AS x (part_id, sale_qty, repair_qty, planned_kit_qty)
    ORDER BY x.part_id;
    RETURN true;
END $$;
COMMENT ON FUNCTION forecast.apply_demand_week(smallint, date, bigint, bigint[], numeric[], numeric[], numeric[]) IS
    'Applies one DemandWeekChanged (full state of a hub x week) to the copy if its revision is newer; the only write path of forecast.demand_week_copy and forecast.demand_week_revision.';

REVOKE EXECUTE ON FUNCTION forecast.apply_demand_week(smallint, date, bigint, bigint[], numeric[], numeric[], numeric[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_demand_week(smallint, date, bigint, bigint[], numeric[], numeric[], numeric[]) TO smartspare_api, smartspare_forecasting;
