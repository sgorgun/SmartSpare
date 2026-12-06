-- =============================================================================
-- Identity 0033 — the "try a series" permission (PR 8g2d; STAGE_8_PLAN 15.11; ADR 0028).
-- Forecasting.Prediction.Try: forecast a weekly history typed in by the user (POST /api/v1/forecasting/predictions), its own
-- permission as the owner asked, for administrators and planners. The Superadministrator holds every permission. Granted
-- through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Forecasting.Prediction.Try', 'Forecasting', 'Forecast a weekly demand history typed in by the user (try a series).');

SELECT iam.grant_default_permission(r.code, 'Forecasting.Prediction.Try', 'v0.8.0')
FROM (VALUES ('ADMINISTRATOR'), ('INVENTORY_PLANNER'), ('SUPERADMINISTRATOR')) AS r (code);
