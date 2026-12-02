-- =============================================================================
-- Forecasting 0009 — trained models in the database (migration ModelArtifacts, PR 8f1a, ADR 0034 amendment 4).
-- forecast.ml_model_artifact holds the ML.NET zip of a model version with its hash over the zip's entries. The training job
-- (app_ml) writes it in the version's transaction and deletes the artefacts the retention rule no longer keeps; the API and
-- the run (app_write, app_ml) read it. ml_model_version gains is_pinned, pinned_by and pinned_at: a pinned model keeps its
-- artefact; no application role may change them directly (the pin function with Forecasting.Model.Manage follows in 8f1b).
-- The reporting role reads neither: a model is not report data.
-- =============================================================================

GRANT SELECT ON forecast.ml_model_artifact TO app_write, app_ml;
GRANT INSERT, DELETE ON forecast.ml_model_artifact TO app_ml;
