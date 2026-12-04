-- =============================================================================
-- Forecasting 0021 — the forecast run's lifecycle (migration ForecastRunLifecycle, PR 8g2b2, ADR 0035).
-- A run is requested (pending), claimed by one worker with a lease (running), and ends as succeeded or failed. At most one
-- run per scope is pending or running (uq_forecast_run_active). Every transition goes through these functions:
-- * start_forecast_run: the API's request, the DB twin of Forecasting.Run.Start; a second request while a run is active
--   returns that run;
-- * schedule_forecast_run: the weekly job's request (jobs act as the system user, ADR 0024), the same rule;
-- * claim_forecast_run: one statement that only one worker can win (FOR UPDATE SKIP LOCKED) takes the oldest pending run,
--   or a running run whose lease expired; a run interrupted too often is failed first, so no run stays running forever;
-- * renew_forecast_lease and finish_forecast_run: only the lease's owner renews or finishes the run.
-- =============================================================================

GRANT SELECT ON forecast.forecast_run TO app_write;
GRANT DELETE ON forecast.series_plan TO app_ml;   -- a claimed run that was interrupted is computed again from scratch

CREATE FUNCTION forecast.enqueue_forecast_run(p_scope text, p_trigger text, p_user uuid) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_id bigint;
BEGIN
    INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, requested_by, started_at, scope)
    SELECT 'pending', p.horizon_weeks, date_trunc('week', now())::date, p_trigger, p_user, NULL, p_scope
    FROM forecast.planning_policy p
    ON CONFLICT (scope) WHERE status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status]) DO NOTHING
    RETURNING id INTO v_id;
    IF v_id IS NULL THEN
        SELECT id INTO v_id FROM forecast.forecast_run
         WHERE scope = p_scope AND status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status]);
    END IF;
    RETURN v_id;
END $$;
COMMENT ON FUNCTION forecast.enqueue_forecast_run(text, text, uuid) IS
    'ADR 0035: stores a pending run of the scope, or returns the scope''s active run (one per scope); called by start_forecast_run and schedule_forecast_run only.';
REVOKE EXECUTE ON FUNCTION forecast.enqueue_forecast_run(text, text, uuid) FROM PUBLIC;

CREATE FUNCTION forecast.start_forecast_run(p_scope text DEFAULT 'all') RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Forecasting.Run.Start');
BEGIN
    RETURN forecast.enqueue_forecast_run(p_scope, 'user', v_user);
END $$;
COMMENT ON FUNCTION forecast.start_forecast_run(text) IS
    'ADR 0035: a user''s request for a forecast run; needs Forecasting.Run.Start (the DB twin of POST /runs); returns the scope''s active run if there is one.';
REVOKE EXECUTE ON FUNCTION forecast.start_forecast_run(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.start_forecast_run(text) TO app_write;

CREATE FUNCTION forecast.schedule_forecast_run(p_scope text DEFAULT 'all') RETURNS bigint
LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT forecast.enqueue_forecast_run(p_scope, 'scheduler', NULL);
$$;
COMMENT ON FUNCTION forecast.schedule_forecast_run(text) IS
    'ADR 0035: the weekly job''s request for a forecast run (no user); returns the scope''s active run if there is one.';
REVOKE EXECUTE ON FUNCTION forecast.schedule_forecast_run(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.schedule_forecast_run(text) TO app_ml;

CREATE FUNCTION forecast.claim_forecast_run(p_owner text, p_lease_seconds integer, p_max_attempts integer DEFAULT 3) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_id bigint;
BEGIN
    UPDATE forecast.forecast_run
       SET status = 'failed', finished_at = now(), lease_owner = NULL, lease_expires_at = NULL,
           error_message = format('The run was interrupted %s times before it finished (its worker stopped); start a new run.', attempts)
     WHERE status = 'running' AND lease_expires_at < now() AND attempts >= p_max_attempts;

    UPDATE forecast.forecast_run r
       SET status = 'running', lease_owner = p_owner, lease_expires_at = now() + make_interval(secs => p_lease_seconds),
           attempts = r.attempts + 1, started_at = coalesce(r.started_at, now())
     WHERE r.id = (SELECT c.id FROM forecast.forecast_run c
                    WHERE c.status = 'pending' OR (c.status = 'running' AND c.lease_expires_at < now())
                    ORDER BY c.id LIMIT 1 FOR UPDATE SKIP LOCKED)
    RETURNING r.id INTO v_id;
    RETURN v_id;
END $$;
COMMENT ON FUNCTION forecast.claim_forecast_run(text, integer, integer) IS
    'ADR 0035: claims the oldest pending run, or a running run whose lease expired, for one worker (FOR UPDATE SKIP LOCKED); fails a run interrupted p_max_attempts times; NULL when nothing is left.';
REVOKE EXECUTE ON FUNCTION forecast.claim_forecast_run(text, integer, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.claim_forecast_run(text, integer, integer) TO app_ml;

CREATE FUNCTION forecast.renew_forecast_lease(p_run_id bigint, p_owner text, p_lease_seconds integer) RETURNS boolean
LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    WITH renewed AS (
        UPDATE forecast.forecast_run SET lease_expires_at = now() + make_interval(secs => p_lease_seconds)
         WHERE id = p_run_id AND status = 'running' AND lease_owner = p_owner
        RETURNING 1)
    SELECT EXISTS (SELECT 1 FROM renewed);
$$;
COMMENT ON FUNCTION forecast.renew_forecast_lease(bigint, text, integer) IS
    'ADR 0035: the heartbeat; renews the lease only for its owner while the run is running; FALSE when the lease was lost.';
REVOKE EXECUTE ON FUNCTION forecast.renew_forecast_lease(bigint, text, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.renew_forecast_lease(bigint, text, integer) TO app_ml;

CREATE FUNCTION forecast.finish_forecast_run(p_run_id bigint, p_owner text, p_error text DEFAULT NULL) RETURNS boolean
LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    WITH finished AS (
        UPDATE forecast.forecast_run
           SET status = CASE WHEN p_error IS NULL THEN 'succeeded' ELSE 'failed' END::forecast.run_status,
               finished_at = now(), error_message = p_error, lease_owner = NULL, lease_expires_at = NULL
         WHERE id = p_run_id AND status = 'running' AND lease_owner = p_owner
        RETURNING 1)
    SELECT EXISTS (SELECT 1 FROM finished);
$$;
COMMENT ON FUNCTION forecast.finish_forecast_run(bigint, text, text) IS
    'ADR 0035: ends a running run as succeeded, or failed with p_error; only the lease''s owner can; FALSE when the lease was lost.';
REVOKE EXECUTE ON FUNCTION forecast.finish_forecast_run(bigint, text, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION forecast.finish_forecast_run(bigint, text, text) TO app_ml;
