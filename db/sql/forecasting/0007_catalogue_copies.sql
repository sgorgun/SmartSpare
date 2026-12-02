-- =============================================================================
-- Forecasting 0007 — the demand-key and part copies (migration CatalogueCopies, PR 8c2a, ADR 0034 decision 1,
-- STAGE_8_PLAN 2.1, MODULE_MAPPING X17 and X21).
-- forecast.demand_key_copy holds the non-trivial demand keys of Inventory's catalogue (a part without a row maps to itself),
-- replaced as a whole by forecast.apply_demand_keys when a newer revision arrives (forecast.demand_key_revision).
-- forecast.part_snapshot holds the catalogue parts with their brand id, written by forecast.apply_parts, newest event per
-- part wins. Both are executable only by the logins that host the Forecasting module.
-- =============================================================================

GRANT SELECT ON forecast.demand_key_copy, forecast.demand_key_revision, forecast.part_snapshot TO app_read, app_ml;

CREATE FUNCTION forecast.apply_demand_keys(
    p_revision bigint, p_parts bigint[], p_current bigint[], p_groups bigint[], p_factors numeric[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_applied boolean;
BEGIN
    IF cardinality(p_parts) IS DISTINCT FROM cardinality(p_current) OR cardinality(p_parts) IS DISTINCT FROM cardinality(p_groups)
       OR cardinality(p_parts) IS DISTINCT FROM cardinality(p_factors) THEN
        RAISE EXCEPTION 'Demand key arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- The revision row is the lock of the set: concurrent events apply one after the other.
    INSERT INTO forecast.demand_key_revision AS r (id, revision, applied_at)
    VALUES (1, p_revision, now())
    ON CONFLICT (id) DO UPDATE SET revision = EXCLUDED.revision, applied_at = now()
     WHERE r.revision < EXCLUDED.revision          -- an older or repeated event never overwrites a newer one
    RETURNING true INTO v_applied;
    IF v_applied IS NULL THEN
        RETURN false;
    END IF;

    DELETE FROM forecast.demand_key_copy;
    INSERT INTO forecast.demand_key_copy (part_id, current_part_id, group_id, factor)
    SELECT x.part_id, x.current_part_id, x.group_id, x.factor
    FROM unnest(p_parts, p_current, p_groups, p_factors) AS x (part_id, current_part_id, group_id, factor)
    ORDER BY x.part_id;
    RETURN true;
END $$;
COMMENT ON FUNCTION forecast.apply_demand_keys(bigint, bigint[], bigint[], bigint[], numeric[]) IS
    'Applies one PartDemandKeysChanged (the whole non-trivial set) to the copy if its revision is newer; the only write path of forecast.demand_key_copy and forecast.demand_key_revision.';

CREATE FUNCTION forecast.apply_parts(
    p_occurred_at timestamptz, p_ids bigint[], p_brand_ids smallint[], p_brands text[], p_oems text[], p_descriptions text[],
    p_units text[], p_active boolean[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.part_snapshot AS s (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active,
                                             source_occurred_at, updated_at)
    SELECT x.part_id, x.brand_id, x.brand_code, x.oem_part_number, x.description, x.unit_of_measure, x.is_active, p_occurred_at, now()
    FROM unnest(p_ids, p_brand_ids, p_brands, p_oems, p_descriptions, p_units, p_active)
         AS x (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active)
    ORDER BY x.part_id
    ON CONFLICT (part_id) DO UPDATE
       SET brand_id = coalesce(EXCLUDED.brand_id, s.brand_id), brand_code = EXCLUDED.brand_code,
           oem_part_number = EXCLUDED.oem_part_number, description = EXCLUDED.description,
           unit_of_measure = EXCLUDED.unit_of_measure, is_active = EXCLUDED.is_active,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[]) IS
    'Applies one PartCatalogChanged to the part copy, newest event per part wins; the only write path of forecast.part_snapshot.';

REVOKE EXECUTE ON FUNCTION forecast.apply_demand_keys(bigint, bigint[], bigint[], bigint[], numeric[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_demand_keys(bigint, bigint[], bigint[], bigint[], numeric[]) TO smartspare_api, smartspare_forecasting;
GRANT EXECUTE ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[]) TO smartspare_api, smartspare_forecasting;
