-- Fills Forecasting's demand and key copies from the ledger with the functions the consumers call
-- (inventory.demand_week_lines -> forecast.apply_demand_week, inventory.demand_keys -> forecast.apply_demand_keys):
-- tools/ml_backtest.sh on the demo data and tools/eval_dataset.sh before an export (ADR 0034 amendment 5).
DO $$
DECLARE
    r record;
BEGIN
    FOR r IN SELECT DISTINCT m.warehouse_id, inventory.demand_week_of(m.occurred_at) AS week_start
             FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code AND t.is_demand
             ORDER BY 1, 2 LOOP
        PERFORM forecast.apply_demand_week(r.warehouse_id, r.week_start, 1,
            coalesce(array_agg(l.part_id ORDER BY l.part_id), '{}'), coalesce(array_agg(l.sale_qty ORDER BY l.part_id), '{}'),
            coalesce(array_agg(l.repair_qty ORDER BY l.part_id), '{}'), coalesce(array_agg(l.planned_kit_qty ORDER BY l.part_id), '{}'))
        FROM inventory.demand_week_lines(r.warehouse_id, r.week_start) l;
    END LOOP;
END $$;
SELECT forecast.apply_demand_keys(1, coalesce(array_agg(part_id ORDER BY part_id), '{}'), coalesce(array_agg(current_part_id ORDER BY part_id), '{}'),
                                  coalesce(array_agg(group_id ORDER BY part_id), '{}'), coalesce(array_agg(factor ORDER BY part_id), '{}'))
FROM inventory.demand_keys();
