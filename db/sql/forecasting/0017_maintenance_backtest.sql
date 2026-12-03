-- =============================================================================
-- Forecasting 0017 — the maintenance backtest (migration MaintenanceBacktest, PR 8g1b2, STAGE_8_PLAN 2.3, 14.3, #347).
-- forecast.maintenance_backtest_run and forecast.maintenance_backtest hold the maintenance projection made as of each rolling
-- origin against the planned kits that followed, with and without the attach rate, per origin, hub and variant. Written by
-- the job forecasting.maintenance-backtest (the jobs login in the services topology, the API login in the single host);
-- read by the reporting role and, from 8l, by the evaluation endpoint.
-- =============================================================================

GRANT SELECT ON forecast.maintenance_backtest_run, forecast.maintenance_backtest TO app_read, app_write, app_ml;
GRANT INSERT ON forecast.maintenance_backtest_run, forecast.maintenance_backtest TO app_write, app_ml;
GRANT UPDATE (finished_at) ON forecast.maintenance_backtest_run TO app_write, app_ml;
