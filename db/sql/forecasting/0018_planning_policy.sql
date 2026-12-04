-- =============================================================================
-- Forecasting 0018 — the planning policy (migration PlanningPolicy, PR 8g2a, STAGE_8_PLAN 5.1).
-- One row: the target service level (z follows from it), the review period R and the forecast horizon. Every role reads it;
-- only a holder of Forecasting.Policy.Edit changes it (util.trg_require_write_permission, the DB twin of the API policy),
-- and every change is audited with its history. Rows are neither added nor removed by the application: the seed row is the
-- policy (95 %, one week, twelve weeks).
-- =============================================================================

INSERT INTO forecast.planning_policy (id, service_level, review_weeks, horizon_weeks) VALUES (1, 0.950, 1, 12) ON CONFLICT DO NOTHING;

GRANT SELECT ON forecast.planning_policy TO app_read, app_write, app_ml;
GRANT UPDATE (service_level, review_weeks, horizon_weeks, updated_at) ON forecast.planning_policy TO app_write;

CREATE TRIGGER trg_planning_policy_updated_at BEFORE UPDATE ON forecast.planning_policy
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON forecast.planning_policy
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Forecasting.Policy.Edit', 'Forecasting.Policy.Edit', 'Forecasting.Policy.Edit');
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON forecast.planning_policy
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
INSERT INTO audit.history_table (table_name) VALUES ('forecast.planning_policy') ON CONFLICT DO NOTHING;
