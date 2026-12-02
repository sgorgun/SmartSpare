-- =============================================================================
-- Forecasting 0008 — warehouse and route copies, supplier order terms (migration WarehouseCopies, PR 8c2b, ADR 0034
-- decision 1, STAGE_8_PLAN 2.1, MODULE_MAPPING X17).
-- forecast.warehouse_copy and forecast.route_copy are fed by WarehouseCatalogChanged: the warehouse fields by every event
-- (newest per warehouse wins), the routes of a warehouse only by an event that states them (WarehouseSnapshot.Routes),
-- gated by warehouse_copy.routes_occurred_at. forecast.primary_supplier_copy gains the primary's order terms and price in
-- effect: forecast.apply_primary_suppliers is replaced by a version with the four additive fields. Executable only by the
-- logins that host the Forecasting module.
-- =============================================================================

GRANT SELECT ON forecast.warehouse_copy, forecast.route_copy TO app_read, app_ml;

CREATE FUNCTION forecast.apply_warehouses(
    p_occurred_at timestamptz, p_ids smallint[], p_codes text[], p_names text[], p_central boolean[], p_archived boolean[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.warehouse_copy AS w (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at, updated_at)
    SELECT x.warehouse_id, x.code, x.name, x.is_central_hub, x.is_archived, p_occurred_at, now()
    FROM unnest(p_ids, p_codes, p_names, p_central, p_archived) AS x (warehouse_id, code, name, is_central_hub, is_archived)
    ORDER BY x.warehouse_id
    ON CONFLICT (warehouse_id) DO UPDATE
       SET code = EXCLUDED.code, name = EXCLUDED.name, is_central_hub = EXCLUDED.is_central_hub, is_archived = EXCLUDED.is_archived,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE w.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[], boolean[]) IS
    'Applies the warehouses of one WarehouseCatalogChanged to the copy, newest event per warehouse wins; the only write path of forecast.warehouse_copy.';

-- Replaces the routes of one warehouse if the event that states them is newer than the routes copied; the warehouse row
-- must exist (forecast.apply_warehouses runs first, in the same transaction).
CREATE FUNCTION forecast.apply_routes(
    p_occurred_at timestamptz, p_from smallint, p_to smallint[], p_distance numeric[], p_transit numeric[], p_cost numeric[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_applied boolean;
BEGIN
    IF cardinality(p_to) IS DISTINCT FROM cardinality(p_distance) OR cardinality(p_to) IS DISTINCT FROM cardinality(p_transit)
       OR cardinality(p_to) IS DISTINCT FROM cardinality(p_cost) THEN
        RAISE EXCEPTION 'Route arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    UPDATE forecast.warehouse_copy SET routes_occurred_at = p_occurred_at, updated_at = now()
     WHERE warehouse_id = p_from AND (routes_occurred_at IS NULL OR routes_occurred_at < p_occurred_at)
    RETURNING true INTO v_applied;
    IF v_applied IS NULL THEN
        RETURN false;
    END IF;

    DELETE FROM forecast.route_copy WHERE from_warehouse_id = p_from;
    INSERT INTO forecast.route_copy (from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur)
    SELECT p_from, x.to_warehouse_id, x.distance_km, x.transit_hours, x.transport_cost_eur
    FROM unnest(p_to, p_distance, p_transit, p_cost) AS x (to_warehouse_id, distance_km, transit_hours, transport_cost_eur)
    ORDER BY x.to_warehouse_id;
    RETURN true;
END $$;
COMMENT ON FUNCTION forecast.apply_routes(timestamptz, smallint, smallint[], numeric[], numeric[], numeric[]) IS
    'Replaces the routes of one warehouse from a WarehouseCatalogChanged that states them, if newer than the routes copied; the only write path of forecast.route_copy.';

-- The primary supplier with its order terms (PR 8c2b); replaces the version of forecasting/0005. The terms default to
-- NULL, so a call with the four original arguments (an older caller) still works and states no terms.
DROP FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[]);
CREATE FUNCTION forecast.apply_primary_suppliers(
    p_occurred_at timestamptz, p_parts bigint[], p_suppliers integer[], p_lead_times smallint[],
    p_moq numeric[] DEFAULT NULL, p_pack_size numeric[] DEFAULT NULL, p_unit_price numeric[] DEFAULT NULL,
    p_currency text[] DEFAULT NULL) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.primary_supplier_copy AS c (part_id, supplier_id, lead_time_days, moq, pack_size, unit_price, currency_code,
                                                     source_occurred_at, updated_at)
    SELECT x.part_id, x.supplier_id, x.lead_time_days, x.moq, x.pack_size, x.unit_price, x.currency_code, p_occurred_at, now()
    FROM unnest(p_parts, p_suppliers, p_lead_times,
                coalesce(p_moq, array_fill(NULL::numeric, ARRAY[cardinality(p_parts)])),
                coalesce(p_pack_size, array_fill(NULL::numeric, ARRAY[cardinality(p_parts)])),
                coalesce(p_unit_price, array_fill(NULL::numeric, ARRAY[cardinality(p_parts)])),
                coalesce(p_currency, array_fill(NULL::text, ARRAY[cardinality(p_parts)])))
         AS x (part_id, supplier_id, lead_time_days, moq, pack_size, unit_price, currency_code)
    ORDER BY x.part_id
    ON CONFLICT (part_id) DO UPDATE
       SET supplier_id = EXCLUDED.supplier_id, lead_time_days = EXCLUDED.lead_time_days, moq = EXCLUDED.moq,
           pack_size = EXCLUDED.pack_size, unit_price = EXCLUDED.unit_price, currency_code = EXCLUDED.currency_code,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE c.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[], numeric[], numeric[], numeric[], text[]) IS
    'Applies one PrimarySupplierChanged (primary supplier, lead time, order terms and price in effect) to the copy, newest event wins; the only write path of forecast.primary_supplier_copy.';

REVOKE EXECUTE ON FUNCTION forecast.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[], boolean[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION forecast.apply_routes(timestamptz, smallint, smallint[], numeric[], numeric[], numeric[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[], numeric[], numeric[], numeric[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[], boolean[]) TO smartspare_api, smartspare_forecasting;
GRANT EXECUTE ON FUNCTION forecast.apply_routes(timestamptz, smallint, smallint[], numeric[], numeric[], numeric[]) TO smartspare_api, smartspare_forecasting;
GRANT EXECUTE ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[], numeric[], numeric[], numeric[], text[]) TO smartspare_api, smartspare_forecasting;
