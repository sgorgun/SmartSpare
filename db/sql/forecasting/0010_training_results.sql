-- =============================================================================
-- Forecasting 0010 — training results (migration TrainingResults, PR 8f1b, ADR 0034 decisions 3–4 and amendment 3,
-- STAGE_8_PLAN 4.2, 4.4 and section 15).
-- forecast_method gains naive, snaive and tsb (the EF migration adds the values). benchmark_result gains origin_set
-- (validation = origins 1–6, where every choice is made; test = origins 7–8, reported only) and bias.
-- forecast.backtest_series keeps each series' chosen method and its test scores. promote_model now decides on the
-- validation rows only and compares the model with the best of the BA's five benchmarks (zero, MA(3), SES, Croston, SBA),
-- so the held-out test origins never influence promotion (STAGE_8_PLAN 12.1 F4).
-- =============================================================================

GRANT SELECT ON forecast.backtest_series TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.backtest_series TO app_ml;

CREATE OR REPLACE FUNCTION forecast.promote_model(p_candidate_id integer, p_min_improvement numeric DEFAULT 0.10) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_cand  forecast.ml_model_version;
    v_score numeric;
    v_best  numeric;
BEGIN
    SELECT * INTO v_cand FROM forecast.ml_model_version WHERE id = p_candidate_id FOR UPDATE;
    IF NOT FOUND OR v_cand.status <> 'candidate' THEN
        RAISE EXCEPTION 'Model version % is not a candidate', p_candidate_id USING ERRCODE = 'SS300';
    END IF;

    -- series-weighted RMSSE over demand classes, on the validation origins only
    SELECT sum(rmsse * series_count) / sum(series_count) INTO v_score
    FROM forecast.benchmark_result
    WHERE model_version_id = p_candidate_id AND method = v_cand.algorithm AND origin_set = 'validation';
    v_score := coalesce(v_score, v_cand.rmsse);

    SELECT min(w) INTO v_best FROM (
        SELECT sum(rmsse * series_count) / sum(series_count) AS w
        FROM forecast.benchmark_result
        WHERE model_version_id = p_candidate_id AND method <> v_cand.algorithm AND origin_set = 'validation'
          AND method IN ('zero', 'ma3', 'ses', 'croston', 'sba')
        GROUP BY method) b;
    IF v_best IS NULL THEN
        RAISE EXCEPTION 'Model version % has no benchmark results', p_candidate_id USING ERRCODE = 'SS300';
    END IF;

    IF v_score <= v_best * (1 - p_min_improvement) THEN
        UPDATE forecast.ml_model_version SET status = 'retired', retired_at = now()
         WHERE status = 'active' AND coalesce(demand_class_code, '*') = coalesce(v_cand.demand_class_code, '*');
        UPDATE forecast.ml_model_version SET status = 'active', promoted_at = now() WHERE id = p_candidate_id;
        RETURN true;
    END IF;
    UPDATE forecast.ml_model_version SET status = 'rejected' WHERE id = p_candidate_id;
    RETURN false;
END $$;
COMMENT ON FUNCTION forecast.promote_model(integer, numeric) IS
    'Promotes a candidate only if its weighted RMSSE on the validation origins is >= 10 % lower than the best of the BA''s five benchmarks; retires the previous active model atomically (STAGE_8_PLAN 4.2, 12.1 F4).';
