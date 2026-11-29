-- =============================================================================
-- Inventory 0031 — kit-hold functions lock stock balances first (integrity fix, STAGE_7_PLAN 12.1).
-- The stage 6 rule: a function that touches several stock rows locks every stock_balance row it needs in one
-- statement, in (part_id, warehouse_id) order, before any write. reserve_service_kit and issue_service_kit do. But
-- expire_soft_reservations and release_service_kit locked the reservation rows first, and trg_stock_reservation_sync
-- then updated the balances, so they took reservation -> balance while a completion (issue_service_kit) took
-- balance -> reservation. The expiry job racing completions could deadlock (40P01, seen intermittently in
-- KitExpiryTests.Expiry_racing_a_completion_expires_or_consumes_each_hold_never_both).
-- Both functions now lock the balances of the holds they will change first, in the same order, and change only holds
-- whose balance they locked; otherwise unchanged from inventory/0008 and inventory/0010.
-- =============================================================================

CREATE OR REPLACE FUNCTION inventory.expire_soft_reservations(p_now timestamptz)
RETURNS TABLE (service_order_line_id bigint, quantity numeric)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
#variable_conflict use_column
DECLARE
    v_parts      bigint[];
    v_warehouses smallint[];
BEGIN
    IF p_now IS NULL THEN
        RAISE EXCEPTION 'The expiry job needs its clock time' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- 1. The balances of the overdue holds, locked in (part_id, warehouse_id) order: the order of every kit function.
    SELECT array_agg(b.part_id ORDER BY b.part_id, b.warehouse_id), array_agg(b.warehouse_id ORDER BY b.part_id, b.warehouse_id)
      INTO v_parts, v_warehouses
      FROM (SELECT s.part_id, s.warehouse_id FROM inventory.stock_balance s
            WHERE EXISTS (SELECT 1 FROM inventory.stock_reservation o
                          WHERE o.part_id = s.part_id AND o.warehouse_id = s.warehouse_id AND o.status = 'soft' AND o.expires_at < p_now)
            ORDER BY s.part_id, s.warehouse_id
            FOR UPDATE) b;

    -- 2. The holds, as before; a completion that consumed one meanwhile has changed its status, so it is skipped.
    RETURN QUERY
    UPDATE inventory.stock_reservation r
       SET status = 'expired'
     WHERE r.id IN (SELECT o.id FROM inventory.stock_reservation o
                    JOIN unnest(v_parts, v_warehouses) AS l (part_id, warehouse_id)
                      ON l.part_id = o.part_id AND l.warehouse_id = o.warehouse_id
                    WHERE o.status = 'soft' AND o.expires_at < p_now
                    ORDER BY o.part_id, o.warehouse_id, o.id
                    FOR UPDATE OF o)
       AND r.status = 'soft'
    RETURNING r.service_order_line_id, r.quantity;
END $$;

CREATE OR REPLACE FUNCTION inventory.release_service_kit(p_line_ids bigint[])
RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user       uuid := util.require_app_user();
    v_parts      bigint[];
    v_warehouses smallint[];
    v_released   integer;
BEGIN
    -- 1. The balances of the open holds of these lines, locked in (part_id, warehouse_id) order.
    SELECT array_agg(b.part_id ORDER BY b.part_id, b.warehouse_id), array_agg(b.warehouse_id ORDER BY b.part_id, b.warehouse_id)
      INTO v_parts, v_warehouses
      FROM (SELECT s.part_id, s.warehouse_id FROM inventory.stock_balance s
            WHERE EXISTS (SELECT 1 FROM inventory.stock_reservation o
                          WHERE o.part_id = s.part_id AND o.warehouse_id = s.warehouse_id
                            AND o.service_order_line_id = ANY (p_line_ids) AND o.status IN ('soft', 'firm'))
            ORDER BY s.part_id, s.warehouse_id
            FOR UPDATE) b;

    -- 2. The holds, as before.
    WITH released AS (
        UPDATE inventory.stock_reservation r
           SET status = 'released'
         WHERE r.id IN (SELECT o.id FROM inventory.stock_reservation o
                        JOIN unnest(v_parts, v_warehouses) AS l (part_id, warehouse_id)
                          ON l.part_id = o.part_id AND l.warehouse_id = o.warehouse_id
                        WHERE o.service_order_line_id = ANY (p_line_ids) AND o.status IN ('soft', 'firm')
                        ORDER BY o.part_id, o.warehouse_id, o.id
                        FOR UPDATE OF o)
           AND r.status IN ('soft', 'firm')
        RETURNING 1)
    SELECT count(*) INTO v_released FROM released;
    RETURN v_released;
END $$;
