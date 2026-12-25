-- =============================================================================
-- Forecasting 0027 — purchases accepted in batches (migration BatchAcceptance, #657).
-- recommendation.decided_in_batch (added by the migration, false for every existing decision) says whether a purchase was
-- accepted in a batch, so KPI-04 can show the individual decisions next to the overall figure.
-- * record_recommendation_decision gets a fifth parameter, p_in_batch, with the default false. The four-parameter function is
--   dropped first: two overloads would make a call with four arguments ambiguous. A call with four arguments (the service
--   version deployed before this migration, T002) resolves to the new function and records an individual decision.
--   A batch accepts purchases with a known EUR price only; these are the DB twins of Forecasting.NotAPurchase and
--   Forecasting.NoEurPrice (SS300). Every other rule is unchanged.
-- * reopen_recommendation clears the mark together with the decision.
-- =============================================================================

DROP FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text);

CREATE FUNCTION forecast.record_recommendation_decision(
    p_recommendation_id bigint, p_decision text, p_final_qty numeric, p_reason text, p_in_batch boolean DEFAULT false)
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
    IF p_in_batch IS NULL OR (p_in_batch AND p_decision <> 'accept') THEN
        RAISE EXCEPTION 'A batch only accepts recommendations' USING ERRCODE = 'invalid_parameter_value';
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
    IF p_in_batch AND v_rec.kind <> 'purchase' THEN
        RAISE EXCEPTION 'Only purchases can be accepted in a batch; decide the transfer on its own.' USING ERRCODE = 'SS300';
    END IF;
    IF p_in_batch AND v_rec.estimated_cost_eur IS NULL THEN
        RAISE EXCEPTION 'The purchase has no known price in EUR, so it cannot be accepted in a batch; decide it on its own.' USING ERRCODE = 'SS300';
    END IF;
    v_qty := CASE WHEN p_decision = 'accept' THEN v_rec.recommended_qty ELSE p_final_qty END;
    UPDATE forecast.recommendation
       SET status = CASE WHEN p_decision = 'accept' THEN 'accepted'::forecast.recommendation_status ELSE 'overridden'::forecast.recommendation_status END,
           final_qty = v_qty, decided_by = v_user, decided_at = now(), decision_reason = p_reason, decided_in_batch = p_in_batch
     WHERE id = p_recommendation_id;
END $$;
ALTER FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text, boolean) OWNER TO smartspare_owner;
COMMENT ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text, boolean) IS
    '#14, #657: accept, override (quantity and reason) or reject an open recommendation; needs Forecasting.Recommendation.Decide and the part''s brand in the user''s scope unless DecideAnyBrand (the DB twin of the decide endpoints). p_in_batch marks a purchase accepted in a batch, which needs a known EUR price.';
REVOKE EXECUTE ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text, boolean) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.record_recommendation_decision(bigint, text, numeric, text, boolean) TO app_write;

CREATE OR REPLACE FUNCTION forecast.reopen_recommendation(p_recommendation_id bigint, p_reason text)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    PERFORM set_config('app.reason', left(coalesce(p_reason, ''), 300), true);
    UPDATE forecast.recommendation
       SET status = 'open', final_qty = NULL, decided_by = NULL, decided_at = NULL, decision_reason = NULL,
           transfer_order_id = NULL, purchase_order_id = NULL, decided_in_batch = false
     WHERE id = p_recommendation_id AND status IN ('accepted', 'overridden');
    RETURN FOUND;
END $$;
