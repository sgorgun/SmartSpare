-- =============================================================================
-- Forecasting 0019 — the gate on the served policy (migration PolicyGate, ADR 0034 amendment 6, owner 4 December 2026).
-- The gate judges what is served: the per-series choice policy, not the standalone model. Each series chooses its method on
-- validation origins 1-4; that choice is scored on origins 5-6 (benchmark_result.origin_set = 'nested', every method) and
-- compared with the best of the BA's five there, at KPI-02's threshold. A class that passes serves each series' choice on
-- origins 1-6; a class that fails serves each series' best baseline (backtest_series.fallback_method). The test origins 7-8
-- are never used. forecast.promote_policy takes the decision from the stored rows; promote_model stays the standalone
-- model's gate, reported for information (policy_gate.model_passed).
-- =============================================================================

GRANT SELECT ON forecast.policy_gate TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.policy_gate TO app_ml;

CREATE FUNCTION forecast.promote_policy(p_candidate_id integer, p_min_improvement numeric DEFAULT 0.10) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_cand        forecast.ml_model_version;
    v_policy      numeric;
    v_bench       forecast.forecast_method;
    v_bench_rmsse numeric;
    v_model       numeric;
    v_model_best  numeric;
    v_passed      boolean;
BEGIN
    SELECT * INTO v_cand FROM forecast.ml_model_version WHERE id = p_candidate_id FOR UPDATE;
    IF NOT FOUND OR v_cand.status <> 'candidate' THEN
        RAISE EXCEPTION 'Model version % is not a candidate', p_candidate_id USING ERRCODE = 'SS300';
    END IF;
    SELECT policy_rmsse INTO v_policy FROM forecast.policy_gate WHERE model_version_id = p_candidate_id FOR UPDATE;
    SELECT method, rmsse INTO v_bench, v_bench_rmsse FROM forecast.benchmark_result
     WHERE model_version_id = p_candidate_id AND origin_set = 'nested' AND method IN ('zero', 'ma3', 'ses', 'croston', 'sba')
     ORDER BY rmsse, method LIMIT 1;
    IF v_policy IS NULL OR v_bench IS NULL THEN
        RAISE EXCEPTION 'Model version % has no policy score or nested benchmark rows', p_candidate_id USING ERRCODE = 'SS300';
    END IF;

    -- The standalone model's gate on validation origins 1-6 (the rule of promote_model), recorded for information only.
    SELECT rmsse INTO v_model FROM forecast.benchmark_result
     WHERE model_version_id = p_candidate_id AND origin_set = 'validation' AND method = v_cand.algorithm;
    SELECT min(rmsse) INTO v_model_best FROM forecast.benchmark_result
     WHERE model_version_id = p_candidate_id AND origin_set = 'validation' AND method IN ('zero', 'ma3', 'ses', 'croston', 'sba');

    v_passed := v_policy <= v_bench_rmsse * (1 - p_min_improvement);
    UPDATE forecast.policy_gate
       SET benchmark_method = v_bench, benchmark_rmsse = v_bench_rmsse, passed = v_passed,
           model_passed = v_model IS NOT NULL AND v_model_best IS NOT NULL AND v_model <= v_model_best * (1 - p_min_improvement)
     WHERE model_version_id = p_candidate_id;

    IF v_passed THEN
        UPDATE forecast.ml_model_version SET status = 'retired', retired_at = now()
         WHERE status = 'active' AND coalesce(demand_class_code, '*') = coalesce(v_cand.demand_class_code, '*');
        UPDATE forecast.ml_model_version SET status = 'active', promoted_at = now() WHERE id = p_candidate_id;
        RETURN true;
    END IF;
    UPDATE forecast.ml_model_version SET status = 'rejected' WHERE id = p_candidate_id;
    RETURN false;
END $$;
COMMENT ON FUNCTION forecast.promote_policy(integer, numeric) IS
    'ADR 0034 amendment 6: activates a class version only if its served policy (chosen on validation origins 1-4) is >= 10 % below the best of the BA''s five on origins 5-6; records the standalone model''s gate for information; retires the previous active version atomically.';
REVOKE EXECUTE ON FUNCTION forecast.promote_policy(integer, numeric) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.promote_policy(integer, numeric) TO app_ml;
