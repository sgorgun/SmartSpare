-- =============================================================================
-- Forecasting 0023 — "try a series" (migration PredictionTry, PR 8g2d, STAGE_8_PLAN 15.11 and 15.36).
-- POST /api/v1/forecasting/predictions forecasts a weekly history typed in by the user and stores nothing of it. Each call is
-- recorded in prediction_try (who, when, the number of weeks, the class and the method served; never the series), through
-- record_prediction_try: the database twin of Forecasting.Prediction.Try, which it checks. No application role writes the
-- table directly. Rows older than 90 days are deleted by purge_prediction_tries, which every forecast run calls (app_ml).
-- =============================================================================

GRANT SELECT ON forecast.prediction_try TO app_read, app_write, app_ml;

CREATE FUNCTION forecast.record_prediction_try(p_weeks integer, p_demand_class text, p_method forecast.forecast_method, p_model_compared boolean)
RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Forecasting.Prediction.Try');
    v_id bigint;
BEGIN
    INSERT INTO forecast.prediction_try (user_id, weeks, demand_class_code, method, model_compared)
    VALUES (v_user, p_weeks, p_demand_class, p_method, p_model_compared)
    RETURNING id INTO v_id;
    RETURN v_id;
END $$;
COMMENT ON FUNCTION forecast.record_prediction_try(integer, text, forecast.forecast_method, boolean) IS
    'STAGE_8_PLAN 15.36: records one call of POST /predictions for the signed-in user; needs Forecasting.Prediction.Try (the DB twin of the endpoint).';
REVOKE EXECUTE ON FUNCTION forecast.record_prediction_try(integer, text, forecast.forecast_method, boolean) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.record_prediction_try(integer, text, forecast.forecast_method, boolean) TO app_write;

CREATE FUNCTION forecast.purge_prediction_tries(p_days integer DEFAULT 90) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_removed integer;
BEGIN
    DELETE FROM forecast.prediction_try WHERE tried_at < now() - make_interval(days => greatest(p_days, 90));
    GET DIAGNOSTICS v_removed = ROW_COUNT;
    RETURN v_removed;
END $$;
COMMENT ON FUNCTION forecast.purge_prediction_tries(integer) IS
    'STAGE_8_PLAN 15.36: deletes the records of try-a-series calls older than p_days (never fewer than 90); called by every forecast run.';
REVOKE EXECUTE ON FUNCTION forecast.purge_prediction_tries(integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.purge_prediction_tries(integer) TO app_ml;
