-- =============================================================================
-- Identity 0031 — forecasting model permissions (PR 8f1c; ADR 0034 amendment 4; ADR 0028).
-- Seeing the models with their backtest results: administrators, brand managers, planners and the sponsor. Pinning and
-- unpinning a model (a pinned model keeps its file whatever the retention rule) and training on demand: administrators
-- and planners; audited. The Superadministrator holds every permission. Granted through iam.grant_default_permission
-- (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Forecasting.Model.View', 'Forecasting', 'See the forecasting models with their backtest results.'),
    ('Forecasting.Model.Manage', 'Forecasting', 'Pin and unpin forecasting models, and train them on demand (audited).');

SELECT iam.grant_default_permission(r.code, 'Forecasting.Model.View', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, 'Forecasting.Model.Manage', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('INVENTORY_PLANNER'), ('SUPERADMINISTRATOR')) AS r (code);
