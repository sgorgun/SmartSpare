-- =============================================================================
-- Forecasting 0012 — the part's category in the part copy (migration PartCategory, PR 8f2a, STAGE_8_PLAN 15.15).
-- PartCatalogChanged gains the category code (additive); the model reads it as a feature. forecast.apply_parts takes the
-- categories as a ninth argument (NULL from an older message: the copied category stays), still newest event per part.
-- =============================================================================

DROP FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[]);

CREATE FUNCTION forecast.apply_parts(
    p_occurred_at timestamptz, p_ids bigint[], p_brand_ids smallint[], p_brands text[], p_oems text[], p_descriptions text[],
    p_units text[], p_active boolean[], p_categories text[] DEFAULT NULL) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.part_snapshot AS s (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active,
                                             category_code, source_occurred_at, updated_at)
    SELECT x.part_id, x.brand_id, x.brand_code, x.oem_part_number, x.description, x.unit_of_measure, x.is_active, x.category_code,
           p_occurred_at, now()
    FROM unnest(p_ids, p_brand_ids, p_brands, p_oems, p_descriptions, p_units, p_active, p_categories)
         AS x (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code)
    WHERE x.part_id IS NOT NULL
    ORDER BY x.part_id
    ON CONFLICT (part_id) DO UPDATE
       SET brand_id = coalesce(EXCLUDED.brand_id, s.brand_id), brand_code = EXCLUDED.brand_code,
           oem_part_number = EXCLUDED.oem_part_number, description = EXCLUDED.description,
           unit_of_measure = EXCLUDED.unit_of_measure, is_active = EXCLUDED.is_active,
           category_code = coalesce(EXCLUDED.category_code, s.category_code),
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[], text[]) IS
    'Applies one PartCatalogChanged to the part copy, newest event per part wins; an event without categories keeps the copied one; the only write path of forecast.part_snapshot.';
REVOKE EXECUTE ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_parts(timestamptz, bigint[], smallint[], text[], text[], text[], text[], boolean[], text[]) TO smartspare_api, smartspare_forecasting;
