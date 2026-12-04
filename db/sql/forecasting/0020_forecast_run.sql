-- =============================================================================
-- Forecasting 0020 — the forecast run's outputs (migration ForecastRun, PR 8g2b1, STAGE_8_PLAN 5.1-5.2, 7).
-- demand_forecast gains the base, maintenance and 80 % interval of each week; series_plan holds each hub x part's plan
-- (served method, sigma, lead time, policy, safety stock, reorder point, NFR08 drivers); forecast_run gains its phase timings,
-- series count and planning snapshot. The training stores what a run reads instead of backtesting again: sigma per series
-- (backtest_series.sigma_choice, sigma_fallback) and the interval's error quantiles (interval_calibration). Only app_ml
-- writes them: the training job and the run, which executes as a job (ADR 0035).
-- =============================================================================

GRANT SELECT ON forecast.series_plan, forecast.interval_calibration TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.series_plan, forecast.interval_calibration TO app_ml;
GRANT UPDATE (timings, series_count, planning_snapshot_id, first_week, model_version_id) ON forecast.forecast_run TO app_ml;
