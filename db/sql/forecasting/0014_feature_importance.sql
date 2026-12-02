-- =============================================================================
-- Forecasting 0014 — feature importance and the reproducibility record (migration FeatureImportance, PR 8f2b2,
-- STAGE_8_PLAN 15.3 and 15.7).
-- forecast.feature_importance keeps the permutation importance of each model version on the validation rows of its class;
-- ml_model_version gains git_commit, data_sha256 and seed, written with the version (INSERT), never updated.
-- =============================================================================

GRANT SELECT ON forecast.feature_importance TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.feature_importance TO app_ml;
