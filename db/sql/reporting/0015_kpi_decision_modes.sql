-- =============================================================================
-- Reporting 0015 — KPI-04's decisions by how they were made (#657).
-- A batch can only accept, so batches raise the acceptance rate. The KPI card therefore shows the individual decisions next
-- to the overall figure. The definition and the target of KPI-04 do not change: mart.v_kpi_recommendation_acceptance and
-- mart.kpi_dashboard() stay as they are and count every decision. Always one row; the rate is NULL without individual
-- decisions. The column comes from Forecasting's migration BatchAcceptance ([MigrationDependsOn], ADR 0020).
-- =============================================================================

CREATE VIEW mart.v_kpi_decision_modes AS
SELECT count(*) FILTER (WHERE NOT r.decided_in_batch) AS individual_decided,
       round(100.0 * count(*) FILTER (WHERE NOT r.decided_in_batch AND r.status = 'accepted')
             / nullif(count(*) FILTER (WHERE NOT r.decided_in_batch), 0), 1) AS individual_acceptance_rate_pct,
       count(*) FILTER (WHERE r.decided_in_batch) AS batch_accepted
FROM forecast.recommendation r
WHERE r.decided_at IS NOT NULL;
COMMENT ON VIEW mart.v_kpi_decision_modes IS
    'KPI-04 by mode (#657): the individual decisions with their acceptance rate, and the purchases accepted in batches. The KPI itself counts both.';
