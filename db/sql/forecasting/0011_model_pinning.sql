-- =============================================================================
-- Forecasting 0011 — pinning models (migration ModelPinning, PR 8f1c, ADR 0034 amendment 4).
-- A pinned model keeps its file whatever the retention rule; the models behind ML_REPORT.md's figures are pinned.
-- forecast.set_model_pinned is the only way to pin or unpin (no role may update the columns): it needs
-- Forecasting.Model.Manage (the DB twin of the API policy), records who and when, and is audited through the audit trigger
-- of ml_model_version with the user's reason (app.reason).
-- =============================================================================

CREATE FUNCTION forecast.set_model_pinned(p_model_version_id integer, p_pinned boolean, p_reason text DEFAULT NULL) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Forecasting.Model.Manage');
BEGIN
    IF p_reason IS NOT NULL THEN
        PERFORM set_config('app.reason', p_reason, true);
    END IF;
    UPDATE forecast.ml_model_version
       SET is_pinned = p_pinned,
           pinned_by = CASE WHEN p_pinned THEN v_user END,
           pinned_at = CASE WHEN p_pinned THEN now() END
     WHERE id = p_model_version_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Model version % not found', p_model_version_id USING ERRCODE = 'no_data_found';
    END IF;
    RETURN p_pinned;
END $$;
COMMENT ON FUNCTION forecast.set_model_pinned(integer, boolean, text) IS
    'ADR 0034 amendment 4: pins or unpins a model version (a pinned model keeps its file); needs Forecasting.Model.Manage; audited.';
REVOKE EXECUTE ON FUNCTION forecast.set_model_pinned(integer, boolean, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.set_model_pinned(integer, boolean, text) TO app_write;
GRANT SELECT ON forecast.ml_model_version, forecast.benchmark_result TO app_write;
