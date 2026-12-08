-- =============================================================================
-- Reporting 0012 — the KPI dashboard's figures (PR 9b; STAGE_9_PLAN 1; BA 2.1 KPI-02 to KPI-05).
-- mart.kpi_dashboard() is the database twin of GET /api/v1/reporting/kpis: it checks Reporting.Kpi.View and returns one row
-- per KPI with its figure, target, the time the figure refers to, the sample it rests on, a breakdown and the record the
-- figure comes from (KPI-03: the run's id). The verdict (met, not met, no data, per class) is the domain's (KpiAssessment); KPI-01 needs the inventory simulation, which was not built, so
-- it has no row here and the API reports it as not measured. Reporting reads other modules' data through the marts by
-- design (ARCHITECTURE_DECISIONS section 2), so this function reads forecast.* and the KPI views.
--   KPI-02  the served policy's gate (ADR 0034 amendment 6) of the newest version of each demand class: per class the
--           improvement over the best BA benchmark and whether the gate passed (shown per class, no overall verdict: P2);
--   KPI-03  the newest succeeded forecast run's duration in minutes (training excluded, as NFR02), with its id (P3);
--   KPI-04  mart.v_kpi_recommendation_acceptance, all time, with the last six months as the breakdown;
--   KPI-05  mart.v_kpi_dead_stock, the network's share, with each hub as the breakdown.
-- =============================================================================

-- KPI-04's view without decisions (STAGE_9_PLAN 8, R2): GROUP BY ROLLUP over no rows still gives the grand-total row with
-- count(*) = 0, and the rate divided by it ("division by zero" on any database without a decided recommendation). Same
-- columns, types and grants; the rate is NULL when nothing was decided.
CREATE OR REPLACE VIEW mart.v_kpi_recommendation_acceptance AS
SELECT date_trunc('month', r.decided_at)::date AS month, r.kind,
       count(*)                                  AS decided,
       count(*) FILTER (WHERE r.status = 'accepted')   AS accepted,
       count(*) FILTER (WHERE r.status = 'overridden') AS overridden,
       count(*) FILTER (WHERE r.status = 'rejected')   AS rejected,
       round(100.0 * count(*) FILTER (WHERE r.status = 'accepted') / nullif(count(*), 0), 1) AS acceptance_rate_pct,
       80.0 AS target_pct
FROM forecast.recommendation r
WHERE r.decided_at IS NOT NULL
GROUP BY ROLLUP (date_trunc('month', r.decided_at)::date, r.kind);

CREATE FUNCTION mart.kpi_dashboard()
RETURNS TABLE (kpi_code text, value numeric, target numeric, as_of timestamptz, sample_size bigint, breakdown jsonb, source_id bigint)
LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    PERFORM util.require_permission('Reporting.Kpi.View');

    RETURN QUERY
    WITH latest AS (
        SELECT DISTINCT ON (v.demand_class_code) v.id, v.demand_class_code, coalesce(v.trained_at, v.created_at) AS trained_at
        FROM forecast.ml_model_version v
        WHERE v.demand_class_code IS NOT NULL
          AND EXISTS (SELECT 1 FROM forecast.policy_gate g WHERE g.model_version_id = v.id)
        ORDER BY v.demand_class_code, v.created_at DESC, v.id DESC
    ), gate AS (
        SELECT l.demand_class_code, l.trained_at, g.series_count, g.passed,
               round(100 * (1 - g.policy_rmsse / nullif(g.benchmark_rmsse, 0)), 1) AS improvement_pct
        FROM latest l JOIN forecast.policy_gate g ON g.model_version_id = l.id
    )
    SELECT 'KPI-02'::text, max(improvement_pct), 10.0::numeric, max(trained_at), sum(series_count)::bigint,
           coalesce(jsonb_agg(jsonb_build_object('label', demand_class_code, 'value', improvement_pct, 'passed', passed)
                              ORDER BY demand_class_code), '[]'::jsonb), NULL::bigint
    FROM gate;

    RETURN QUERY
    SELECT 'KPI-03'::text, round((extract(epoch FROM r.finished_at - r.started_at) / 60)::numeric, 2), 15.0::numeric,
           r.finished_at, r.series_count::bigint, '[]'::jsonb, r.id
    FROM (SELECT 1) AS one
    LEFT JOIN LATERAL (SELECT f.id, f.started_at, f.finished_at, f.series_count
                       FROM forecast.forecast_run f
                       WHERE f.status = 'succeeded'
                       ORDER BY f.finished_at DESC, f.id DESC
                       LIMIT 1) AS r ON true;

    RETURN QUERY
    SELECT 'KPI-04'::text, t.acceptance_rate_pct, 80.0::numeric,
           (SELECT max(r.decided_at) FROM forecast.recommendation r), t.decided,
           coalesce((SELECT jsonb_agg(jsonb_build_object('label', to_char(m.month, 'YYYY-MM'), 'value', m.acceptance_rate_pct,
                                                         'count', m.decided) ORDER BY m.month)
                     FROM (SELECT a.month, a.acceptance_rate_pct, a.decided
                           FROM mart.v_kpi_recommendation_acceptance a
                           WHERE a.month IS NOT NULL AND a.kind IS NULL
                           ORDER BY a.month DESC
                           LIMIT 6) AS m), '[]'::jsonb), NULL::bigint
    FROM (SELECT 1) AS one
    LEFT JOIN mart.v_kpi_recommendation_acceptance t ON t.month IS NULL AND t.kind IS NULL;

    RETURN QUERY
    SELECT 'KPI-05'::text, n.dead_stock_ratio_pct, 10.0::numeric, now(),
           (SELECT count(*) FROM mart.v_kpi_dead_stock h WHERE h.warehouse_code <> 'NETWORK'),
           coalesce((SELECT jsonb_agg(jsonb_build_object('label', h.warehouse_code, 'value', h.dead_stock_ratio_pct)
                                      ORDER BY h.warehouse_code)
                     FROM mart.v_kpi_dead_stock h WHERE h.warehouse_code <> 'NETWORK'), '[]'::jsonb), NULL::bigint
    FROM (SELECT 1) AS one
    LEFT JOIN mart.v_kpi_dead_stock n ON n.warehouse_code = 'NETWORK';
END $$;
COMMENT ON FUNCTION mart.kpi_dashboard() IS
    'The KPI dashboard''s figures (STAGE_9_PLAN 1): KPI-02 to KPI-05 with target, as-of time, sample, breakdown and source record (KPI-03: the run); needs Reporting.Kpi.View (SS301).';

REVOKE EXECUTE ON FUNCTION mart.kpi_dashboard() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION mart.kpi_dashboard() TO app_read;
