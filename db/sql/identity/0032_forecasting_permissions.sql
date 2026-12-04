-- =============================================================================
-- Identity 0032 — the forecast permissions (PR 8g2a; STAGE_8_PLAN 9, 10; ADR 0028).
-- Seeing forecast runs, forecasts and the planning policy: every planning role (administrators, brand managers, planners and
-- the sponsor). Starting a forecast run: administrators and planners. Changing the planning policy: administrators; audited.
-- The Superadministrator holds every permission. Granted through iam.grant_default_permission (#211), so the golden access
-- matrix only gains rows. Training on demand stays with Forecasting.Model.Manage (8f1c), so no Forecasting.Model.Train.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Forecasting.Forecast.View', 'Forecasting', 'See forecast runs, forecasts and the planning policy.'),
    ('Forecasting.Run.Start', 'Forecasting', 'Start a forecast run.'),
    ('Forecasting.Policy.Edit', 'Forecasting', 'Change the planning policy: service level, review period and horizon (audited).');

SELECT iam.grant_default_permission(r.code, 'Forecasting.Forecast.View', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, 'Forecasting.Run.Start', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('INVENTORY_PLANNER'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, 'Forecasting.Policy.Edit', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('SUPERADMINISTRATOR')) AS r (code);
