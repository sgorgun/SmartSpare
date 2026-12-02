-- =============================================================================
-- Forecasting 0013 — the hyperparameter search (migration HyperparameterSearch, PR 8f2b1, STAGE_8_PLAN 15.1).
-- forecast.hyperparameter_search, forecast.hyperparameter_trial and forecast.learning_curve keep every trial of the seeded
-- random search, scored on the validation origins only (15.15), and the learning curve of the chosen set. Written by the
-- forecasting.tune job (app_ml); read by the API and reporting.
-- =============================================================================

GRANT SELECT ON forecast.hyperparameter_search, forecast.hyperparameter_trial, forecast.learning_curve TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.hyperparameter_search, forecast.hyperparameter_trial, forecast.learning_curve TO app_ml;
GRANT UPDATE (chosen_trial, finished_at) ON forecast.hyperparameter_search TO app_ml;
