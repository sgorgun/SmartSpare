-- The seasonal showcase of the demo story (STAGE_8_PLAN section 8, #558): the number of model-served showcase series of
-- the latest succeeded forecast run whose mean forecast inside their seasonal profile is at least 1.5 times the mean
-- outside it, among those with weeks of both inside the horizon. The claim: more than 0.
-- One source for DemoStoryTests.Showcase_series_served_by_the_model_rise_into_their_season (today, 200 SKUs) and
-- tools/demo_dates.sh (2,000 SKUs on today, 3 January and 16 February 2027).
WITH profile (category, first_week, last_week) AS (VALUES
    ('BELTS', 1, 9), ('BEARINGS', 1, 9), ('SEALS', 1, 9), ('TINES', 10, 19), ('COULTERS', 10, 19), ('METERING', 10, 19),
    ('CHOPPER_BLADES', 26, 35), ('KNIVES', 26, 35), ('RASP_BARS', 26, 35), ('SHARES', 36, 44), ('DISCS', 36, 44)),
series AS (
    SELECT p.warehouse_id, p.part_id,
           avg(f.forecast_qty) FILTER (WHERE extract(week FROM f.week_start) BETWEEN pr.first_week AND pr.last_week) AS in_season,
           avg(f.forecast_qty) FILTER (WHERE NOT extract(week FROM f.week_start) BETWEEN pr.first_week AND pr.last_week) AS off_season
    FROM forecast.series_plan p
    JOIN forecast.part_snapshot s ON s.part_id = p.part_id
    JOIN profile pr ON pr.category = s.category_code
    JOIN forecast.demand_forecast f ON f.forecast_run_id = p.forecast_run_id AND f.warehouse_id = p.warehouse_id AND f.part_id = p.part_id
    WHERE p.forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded') AND p.method IN ('fasttree', 'tsb_fasttree') AND p.part_id % 8 = 0
    GROUP BY p.warehouse_id, p.part_id)
SELECT count(*) FROM series WHERE off_season > 0 AND in_season >= 1.5 * off_season;
