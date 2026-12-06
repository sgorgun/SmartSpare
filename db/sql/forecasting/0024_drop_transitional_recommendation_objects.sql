-- =============================================================================
-- Forecasting 0024 — the transitional recommendation objects go (migration Recommendations, PR 8h, STAGE_8_PLAN 5.3-5.4).
-- forecast.fn_stock_position read Inventory, Fleet and Procurement (X15) and forecast.v_recommendation_explained read the
-- catalogue, Inventory, Identity and Procurement (X17); both were created by Reporting's transitional migration. The C#
-- recommendation engine replaces the first, and forecasting/0025 a local view the second. Dropped first, because the view
-- reads recommendation.estimated_cost_eur, which this migration changes.
-- =============================================================================

DROP VIEW forecast.v_recommendation_explained;
DROP FUNCTION forecast.fn_stock_position(smallint, bigint, bigint, numeric);
