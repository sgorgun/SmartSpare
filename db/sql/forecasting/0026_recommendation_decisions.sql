-- =============================================================================
-- Forecasting 0026 — recommendation decisions as events (migration RecommendationDecisions, PR 8i, #14, STAGE_8_PLAN 6).
-- * record_recommendation_decision: the database twin of POST /recommendations/{id}/accept, /override and /reject. It checks
--   Forecasting.Recommendation.Decide and the brand scope of the part (util.require_brand_scope with the part's brand from
--   part_snapshot; DecideAnyBrand passes every part), then records the decision on an open recommendation. The API writes
--   TransferRequested or PurchaseRequested to the outbox in the same transaction. A purchase without a supplier cannot be
--   accepted (SS300): the part needs a primary supplier first.
-- * link_recommendation_document: TransferApproved or an accepted PurchaseRequestAnswered names the transfer or the
--   purchase order of an accepted or overridden recommendation.
-- * reopen_recommendation: TransferRejected, TransferCancelled or a refused PurchaseRequestAnswered returns it to open, with
--   the reason in the audit trail (app.reason), so the planner decides again or the next run supersedes it.
-- * decide_recommendation, the transitional function that wrote Inventory's and Procurement's tables (X16), is dropped.
-- Consumers act for attribution only (ADR 0024), so the two consumer functions need no permission; app_write runs them.
-- =============================================================================

DROP FUNCTION forecast.decide_recommendation(bigint, text, numeric, text);

CREATE FUNCTION forecast.record_recommendation_decision(p_recommendation_id bigint, p_decision text, p_final_qty numeric, p_reason text)
RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user  uuid := util.require_permission('Forecasting.Recommendation.Decide');
    v_rec   forecast.recommendation;
    v_brand smallint;
    v_qty   numeric;
BEGIN
    IF p_decision NOT IN ('accept', 'override', 'reject') THEN
        RAISE EXCEPTION 'Unknown decision %', p_decision USING ERRCODE = 'invalid_parameter_value';
    END IF;
    SELECT * INTO v_rec FROM forecast.recommendation WHERE id = p_recommendation_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Recommendation % not found', p_recommendation_id USING ERRCODE = 'no_data_found'; END IF;
    SELECT s.brand_id INTO v_brand FROM forecast.part_snapshot s WHERE s.part_id = v_rec.part_id;
    PERFORM util.require_brand_scope('Forecasting.Recommendation.DecideAnyBrand',
        CASE WHEN v_brand IS NULL THEN ARRAY[]::smallint[] ELSE ARRAY[v_brand] END, 'recommendation');
    IF v_rec.status <> 'open' THEN
        RAISE EXCEPTION 'The recommendation is already %; only an open one can be decided.', v_rec.status USING ERRCODE = 'SS300';
    END IF;
    PERFORM set_config('app.reason', coalesce(p_reason, ''), true);

    IF p_decision = 'reject' THEN
        UPDATE forecast.recommendation SET status = 'rejected', decided_by = v_user, decided_at = now(), decision_reason = p_reason
         WHERE id = p_recommendation_id;
        RETURN;
    END IF;
    IF v_rec.no_supplier THEN
        RAISE EXCEPTION 'The part has no primary supplier, so the purchase cannot be ordered; give the part a primary supplier, or reject the recommendation.'
            USING ERRCODE = 'SS300';
    END IF;
    v_qty := CASE WHEN p_decision = 'accept' THEN v_rec.recommended_qty ELSE p_final_qty END;
    UPDATE forecast.recommendation
       SET status = CASE WHEN p_decision = 'accept' THEN 'accepted'::forecast.recommendation_status ELSE 'overridden'::forecast.recommendation_status END,
           final_qty = v_qty, decided_by = v_user, decided_at = now(), decision_reason = p_reason
     WHERE id = p_recommendation_id;
END $$;
COMMENT ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text) IS
    '#14: accept, override (quantity and reason) or reject an open recommendation; needs Forecasting.Recommendation.Decide and the part''s brand in the user''s scope unless DecideAnyBrand (the DB twin of the decide endpoints).';
REVOKE EXECUTE ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text) TO app_write;

CREATE FUNCTION forecast.link_recommendation_document(p_recommendation_id bigint, p_transfer_order_id bigint, p_purchase_order_id bigint)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    UPDATE forecast.recommendation
       SET transfer_order_id = coalesce(p_transfer_order_id, transfer_order_id),
           purchase_order_id = coalesce(p_purchase_order_id, purchase_order_id)
     WHERE id = p_recommendation_id AND status IN ('accepted', 'overridden');
    RETURN FOUND;
END $$;
COMMENT ON FUNCTION forecast.link_recommendation_document(bigint, bigint, bigint) IS
    '#14: TransferApproved or an accepted PurchaseRequestAnswered names the document of an accepted or overridden recommendation; false when it is no longer decided.';
REVOKE EXECUTE ON FUNCTION forecast.link_recommendation_document(bigint, bigint, bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.link_recommendation_document(bigint, bigint, bigint) TO app_write;

CREATE FUNCTION forecast.reopen_recommendation(p_recommendation_id bigint, p_reason text)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    PERFORM set_config('app.reason', left(coalesce(p_reason, ''), 300), true);
    UPDATE forecast.recommendation
       SET status = 'open', final_qty = NULL, decided_by = NULL, decided_at = NULL, decision_reason = NULL,
           transfer_order_id = NULL, purchase_order_id = NULL
     WHERE id = p_recommendation_id AND status IN ('accepted', 'overridden');
    RETURN FOUND;
END $$;
COMMENT ON FUNCTION forecast.reopen_recommendation(bigint, text) IS
    '#14: TransferRejected, TransferCancelled or a refused PurchaseRequestAnswered returns an accepted or overridden recommendation to open; the reason is kept in the audit trail.';
REVOKE EXECUTE ON FUNCTION forecast.reopen_recommendation(bigint, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.reopen_recommendation(bigint, text) TO app_write;

-- The explanation view gains the row's version, so the decide endpoints can require If-Match, and the decision's transfer or
-- purchase order (forecasting/0025 otherwise unchanged).
CREATE OR REPLACE VIEW forecast.v_recommendation_explained AS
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
       fr.model_version_id, mv.version_label AS model_version,
       r.xmin::text AS version, r.transfer_order_id, r.purchase_order_id
FROM forecast.recommendation r
LEFT JOIN forecast.warehouse_copy w    ON w.warehouse_id = r.warehouse_id
LEFT JOIN forecast.warehouse_copy dw   ON dw.warehouse_id = r.donor_warehouse_id
LEFT JOIN forecast.part_snapshot p     ON p.part_id = r.part_id
LEFT JOIN forecast.series_plan sp      ON sp.forecast_run_id = r.forecast_run_id AND sp.warehouse_id = r.warehouse_id AND sp.part_id = r.part_id
JOIN forecast.forecast_run fr          ON fr.id = r.forecast_run_id
LEFT JOIN forecast.ml_model_version mv ON mv.id = fr.model_version_id;
