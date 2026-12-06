-- =============================================================================
-- Forecasting 0022 — the forecast run's issues (migration RunIssue, PR 8g2c, STAGE_8_PLAN 15.8).
-- run_issue lists, per run, the series the run skipped because their input was invalid or unknown to Forecasting's copies
-- (NEGATIVE_QUANTITY, MISSING_QUANTITY, EMPTY_SERIES, UNKNOWN_HUB, UNKNOWN_PART, UNKNOWN_KEY_PART) and a fallback from a
-- missing or corrupt model file (MODEL_UNAVAILABLE). Only app_ml writes it: the run executes as a job (ADR 0035). A run
-- computed again after an interruption removes its earlier issues first, as it does its forecasts and plans.
-- =============================================================================

GRANT SELECT ON forecast.run_issue TO app_read, app_write, app_ml;
GRANT INSERT, DELETE ON forecast.run_issue TO app_ml;
