-- =============================================================================
-- Inventory 0034 — transfers check the brand scope in the database too (#53; STAGE_7_PLAN 12.1).
-- approve_transfer and cancel_transfer, as last defined in inventory/0015_require_permission.sql, now also call
-- util.require_brand_scope with the brands of the order's lines, after the action's permission, as the API's
-- BrandScopedActionHandler does: "any brand" passes every order, otherwise every line's brand must be the user's.
-- =============================================================================

CREATE OR REPLACE FUNCTION inventory.approve_transfer(p_transfer_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user   uuid := util.require_permission('Inventory.Transfer.Approve');
    v_order  inventory.transfer_order;
    v_line   record;
    v_avail  numeric;
    v_safety numeric;
BEGIN
    SELECT * INTO v_order FROM inventory.transfer_order WHERE id = p_transfer_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Transfer order % not found', p_transfer_id USING ERRCODE = 'no_data_found'; END IF;
    IF v_order.status <> 'proposed' THEN
        RAISE EXCEPTION 'Transfer order % is %, only proposed orders can be approved', v_order.number, v_order.status USING ERRCODE = 'SS300';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM inventory.transfer_order_line WHERE transfer_order_id = p_transfer_id) THEN
        RAISE EXCEPTION 'Transfer order % has no lines', v_order.number USING ERRCODE = 'SS300';
    END IF;
    -- #53: the brand scope of the API (TransferAccess), in the database too.
    PERFORM util.require_brand_scope('Inventory.Transfer.ApproveAnyBrand',
        ARRAY(SELECT DISTINCT p.brand_id FROM inventory.transfer_order_line l JOIN catalog.part p ON p.id = l.part_id
              WHERE l.transfer_order_id = p_transfer_id), 'transfer');

    -- Lock balances in a deterministic order (part_id) to avoid deadlocks.
    FOR v_line IN
        SELECT l.id, l.part_id, l.quantity
        FROM inventory.transfer_order_line l
        WHERE l.transfer_order_id = p_transfer_id
        ORDER BY l.part_id
    LOOP
        SELECT b.available_qty, wp.safety_stock_qty INTO v_avail, v_safety
        FROM inventory.stock_balance b
        JOIN inventory.warehouse_part wp USING (warehouse_id, part_id)
        WHERE b.warehouse_id = v_order.from_warehouse_id AND b.part_id = v_line.part_id
        FOR UPDATE OF b;

        -- US10: a donor only gives stock above its safety buffer (urgent orders may use the buffer).
        IF NOT v_order.is_urgent AND coalesce(v_avail, 0) - v_line.quantity < coalesce(v_safety, 0) THEN
            RAISE EXCEPTION 'Donor warehouse % would fall below its safety stock for part % (available %, safety %, transfer %)',
                  v_order.from_warehouse_id, v_line.part_id, coalesce(v_avail, 0), coalesce(v_safety, 0), v_line.quantity
                  USING ERRCODE = 'SS201';
        END IF;

        INSERT INTO inventory.stock_reservation (warehouse_id, part_id, quantity, status, transfer_order_line_id, created_by)
        VALUES (v_order.from_warehouse_id, v_line.part_id, v_line.quantity, 'firm', v_line.id, v_user);
    END LOOP;

    UPDATE inventory.transfer_order
       SET status = 'approved', approved_by = v_user, approved_at = now()
     WHERE id = p_transfer_id;
END $$;

CREATE OR REPLACE FUNCTION inventory.cancel_transfer(p_transfer_id bigint, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user   uuid := util.require_permission('Inventory.Transfer.Cancel');
    v_status inventory.transfer_status;
BEGIN
    SELECT status INTO v_status FROM inventory.transfer_order WHERE id = p_transfer_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Transfer order % not found', p_transfer_id USING ERRCODE = 'no_data_found'; END IF;
    IF v_status NOT IN ('proposed', 'approved') THEN
        RAISE EXCEPTION 'A % transfer order cannot be cancelled', v_status USING ERRCODE = 'SS300';
    END IF;
    -- #53: the brand scope of the API (TransferAccess), in the database too.
    PERFORM util.require_brand_scope('Inventory.Transfer.CancelAnyBrand',
        ARRAY(SELECT DISTINCT p.brand_id FROM inventory.transfer_order_line l JOIN catalog.part p ON p.id = l.part_id
              WHERE l.transfer_order_id = p_transfer_id), 'transfer');
    UPDATE inventory.stock_reservation r SET status = 'released'
      FROM inventory.transfer_order_line l
     WHERE l.transfer_order_id = p_transfer_id AND r.transfer_order_line_id = l.id AND r.status = 'firm';
    UPDATE inventory.transfer_order SET status = 'cancelled', cancel_reason = p_reason WHERE id = p_transfer_id;
END $$;
