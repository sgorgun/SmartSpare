-- =============================================================================
-- Forecasting 0005 — the lead-time copies (PR 7k3c2, ADR 0030 decision 4).
-- forecast.primary_supplier_copy (per part: Procurement's primary supplier and its lead time, or none) and
-- forecast.lead_time_default_copy (the default lead time, one row) are read-only copies fed by PrimarySupplierChanged and
-- LeadTimeDefaultChanged; procurement.lead-time-publish fills them the first time. Forecasting resolves a part's lead time
-- from them (the primary's, else the default) without asking Procurement. Their only write paths are the SECURITY
-- DEFINER apply functions (newest event wins), executable only by the logins that host the Forecasting module.
-- =============================================================================

GRANT SELECT ON forecast.primary_supplier_copy, forecast.lead_time_default_copy TO app_read, app_ml;

CREATE FUNCTION forecast.apply_primary_suppliers(
    p_occurred_at timestamptz, p_parts bigint[], p_suppliers integer[], p_lead_times smallint[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.primary_supplier_copy AS c (part_id, supplier_id, lead_time_days, source_occurred_at, updated_at)
    SELECT x.part_id, x.supplier_id, x.lead_time_days, p_occurred_at, now()
    FROM unnest(p_parts, p_suppliers, p_lead_times) AS x (part_id, supplier_id, lead_time_days)
    ON CONFLICT (part_id) DO UPDATE
       SET supplier_id = EXCLUDED.supplier_id, lead_time_days = EXCLUDED.lead_time_days,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE c.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[]) IS
    'Applies one PrimarySupplierChanged to the copy, newest event wins; the only write path of forecast.primary_supplier_copy.';

CREATE FUNCTION forecast.apply_lead_time_default(p_occurred_at timestamptz, p_days smallint) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO forecast.lead_time_default_copy AS c (id, default_lead_time_days, source_occurred_at, updated_at)
    VALUES (1, p_days, p_occurred_at, now())
    ON CONFLICT (id) DO UPDATE
       SET default_lead_time_days = EXCLUDED.default_lead_time_days, source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE c.source_occurred_at < EXCLUDED.source_occurred_at;
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION forecast.apply_lead_time_default(timestamptz, smallint) IS
    'Applies one LeadTimeDefaultChanged to the copy, newest event wins; the only write path of forecast.lead_time_default_copy.';

REVOKE EXECUTE ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION forecast.apply_lead_time_default(timestamptz, smallint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.apply_primary_suppliers(timestamptz, bigint[], integer[], smallint[]) TO smartspare_api, smartspare_forecasting;
GRANT EXECUTE ON FUNCTION forecast.apply_lead_time_default(timestamptz, smallint) TO smartspare_api, smartspare_forecasting;
