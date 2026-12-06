-- =============================================================================
-- Forecasting 0025 — the recommendation engine's database side (migration Recommendations, PR 8h, STAGE_8_PLAN 5.3-5.4).
-- * v_recommendation_explained: each proposal with its NFR08 drivers (a)-(d) and their shares, the position, the economics,
--   the hub, donor and part from Forecasting's own copies (warehouse_copy, part_snapshot) and the run's plan for the hub and
--   part (method, class, sigma, z, lead time and its source); the person who decided stays an id, resolved in C#;
-- * expire_superseded_recommendations: a run expires the open proposals of earlier runs for every hub x part it planned;
-- * clear_run_recommendations: a run computed again after an interruption removes its own open proposals first.
-- Both functions are the forecast run's (app_ml); the run inserts proposals with its INSERT grant (forecasting/0002).
-- =============================================================================

CREATE VIEW forecast.v_recommendation_explained AS
SELECT r.id, r.forecast_run_id, r.kind::text AS kind, r.status::text AS status, r.created_at,
       r.warehouse_id, w.code AS warehouse_code, r.part_id, p.oem_part_number, p.description, p.brand_code,
       r.donor_warehouse_id, dw.code AS donor_warehouse_code, r.supplier_id, r.no_supplier,
       r.base_demand_qty        AS a_base_demand,
       r.maintenance_demand_qty AS b_maintenance_demand,
       r.lead_time_buffer_qty   AS c_lead_time_buffer,
       r.safety_stock_qty       AS d_safety_stock,
       r.base_demand_qty + r.maintenance_demand_qty + r.lead_time_buffer_qty + r.safety_stock_qty AS total_requirement,
       r.available_qty, r.in_transit_qty, r.net_position_qty, r.shortage_qty, r.recommended_qty,
       round(100 * r.base_demand_qty        / nullif(r.base_demand_qty + r.maintenance_demand_qty + r.lead_time_buffer_qty + r.safety_stock_qty, 0), 1) AS a_share_pct,
       round(100 * r.maintenance_demand_qty / nullif(r.base_demand_qty + r.maintenance_demand_qty + r.lead_time_buffer_qty + r.safety_stock_qty, 0), 1) AS b_share_pct,
       round(100 * r.lead_time_buffer_qty   / nullif(r.base_demand_qty + r.maintenance_demand_qty + r.lead_time_buffer_qty + r.safety_stock_qty, 0), 1) AS c_share_pct,
       round(100 * r.safety_stock_qty       / nullif(r.base_demand_qty + r.maintenance_demand_qty + r.lead_time_buffer_qty + r.safety_stock_qty, 0), 1) AS d_share_pct,
       r.transit_hours, r.moq, r.pack_size, r.unit_price_eur,
       r.estimated_cost_eur, r.alternative_cost_eur,
       r.alternative_cost_eur - r.estimated_cost_eur AS saving_vs_alternative_eur,
       r.final_qty, r.decision_reason, r.decided_by, r.decided_at,
       sp.method, sp.demand_class_code, sp.sigma, sp.z, sp.review_weeks, sp.lead_time_weeks, sp.lead_time_source,
       sp.safety_stock_source, sp.group_id, sp.pooled,
       fr.model_version_id, mv.version_label AS model_version
FROM forecast.recommendation r
LEFT JOIN forecast.warehouse_copy w    ON w.warehouse_id = r.warehouse_id
LEFT JOIN forecast.warehouse_copy dw   ON dw.warehouse_id = r.donor_warehouse_id
LEFT JOIN forecast.part_snapshot p     ON p.part_id = r.part_id
LEFT JOIN forecast.series_plan sp      ON sp.forecast_run_id = r.forecast_run_id AND sp.warehouse_id = r.warehouse_id AND sp.part_id = r.part_id
JOIN forecast.forecast_run fr          ON fr.id = r.forecast_run_id
LEFT JOIN forecast.ml_model_version mv ON mv.id = fr.model_version_id;
COMMENT ON VIEW forecast.v_recommendation_explained IS
    'NFR08, US09: each proposal with its drivers (a) base demand, (b) maintenance, (c) lead-time buffer, (d) safety stock and their shares, the position, the economics and the run''s plan for the hub and part; from Forecasting''s own tables only (8h).';
GRANT SELECT ON forecast.v_recommendation_explained TO app_read;

CREATE FUNCTION forecast.expire_superseded_recommendations(p_run_id bigint) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_expired integer;
BEGIN
    UPDATE forecast.recommendation r SET status = 'expired'
     WHERE r.status = 'open' AND r.forecast_run_id < p_run_id
       AND EXISTS (SELECT 1 FROM forecast.series_plan sp
                    WHERE sp.forecast_run_id = p_run_id AND sp.warehouse_id = r.warehouse_id AND sp.part_id = r.part_id);
    GET DIAGNOSTICS v_expired = ROW_COUNT;
    RETURN v_expired;
END $$;
COMMENT ON FUNCTION forecast.expire_superseded_recommendations(bigint) IS
    'STAGE_8_PLAN 5.3: expires the open proposals of earlier runs for every hub x part the run planned; returns how many.';
REVOKE EXECUTE ON FUNCTION forecast.expire_superseded_recommendations(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.expire_superseded_recommendations(bigint) TO app_ml;

CREATE FUNCTION forecast.clear_run_recommendations(p_run_id bigint) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_cleared integer;
BEGIN
    DELETE FROM forecast.recommendation WHERE forecast_run_id = p_run_id AND status = 'open';
    GET DIAGNOSTICS v_cleared = ROW_COUNT;
    RETURN v_cleared;
END $$;
COMMENT ON FUNCTION forecast.clear_run_recommendations(bigint) IS
    'ADR 0035: a run computed again after an interruption removes its own open proposals first; decided ones are never removed.';
REVOKE EXECUTE ON FUNCTION forecast.clear_run_recommendations(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.clear_run_recommendations(bigint) TO app_ml;
