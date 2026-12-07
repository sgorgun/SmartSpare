-- =============================================================================
-- Inventory 0044 — transfers requested by Forecasting (migration TransferRequests, PR 8i, #14, STAGE_8_PLAN 6).
-- A planner's accepted or overridden transfer recommendation arrives as TransferRequested. Its consumer acts as the deciding
-- user for attribution only (ADR 0024): the decision's permission and brand scope were checked in Forecasting when it was
-- made, so the consumer cannot call approve_transfer, which checks this user's permissions again. Instead:
-- * reserve_transfer: the reservation core of approve_transfer (locks the donor's balances in part order, the US10 safety
--   rule SS201, firm reservations, status approved), for the owner's functions only;
-- * approve_transfer: as last defined in inventory/0034, with its core in reserve_transfer (behaviour unchanged);
-- * fulfil_transfer_request: creates the order with recommendation_id and its line and reserves it; a business refusal
--   (an SS code: the donor's stock or safety buffer, an archived hub, route or part) comes back as a row, so the consumer
--   answers TransferRejected in the same transaction; a second request for the same recommendation returns the order.
-- =============================================================================

CREATE FUNCTION inventory.reserve_transfer(p_transfer_id bigint, p_user uuid) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_order  inventory.transfer_order;
    v_line   record;
    v_avail  numeric;
    v_safety numeric;
BEGIN
    SELECT * INTO v_order FROM inventory.transfer_order WHERE id = p_transfer_id FOR UPDATE;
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
        VALUES (v_order.from_warehouse_id, v_line.part_id, v_line.quantity, 'firm', v_line.id, p_user);
    END LOOP;

    UPDATE inventory.transfer_order
       SET status = 'approved', approved_by = p_user, approved_at = now()
     WHERE id = p_transfer_id;
END $$;
COMMENT ON FUNCTION inventory.reserve_transfer(bigint, uuid) IS
    'The reservation core of a transfer approval (US10 safety rule, firm reservations in part order, status approved); called by approve_transfer and fulfil_transfer_request only (#14).';
REVOKE EXECUTE ON FUNCTION inventory.reserve_transfer(bigint, uuid) FROM PUBLIC;

CREATE OR REPLACE FUNCTION inventory.approve_transfer(p_transfer_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user   uuid := util.require_permission('Inventory.Transfer.Approve');
    v_order  inventory.transfer_order;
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
    PERFORM inventory.reserve_transfer(p_transfer_id, v_user);
END $$;

CREATE FUNCTION inventory.fulfil_transfer_request(
    p_recommendation_id bigint, p_from_warehouse_id smallint, p_to_warehouse_id smallint, p_part_id bigint,
    p_quantity numeric, p_proposed_qty numeric, p_override_reason text)
RETURNS TABLE (transfer_order_id bigint, error_code text, message text)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
#variable_conflict use_column
DECLARE
    v_user uuid := util.require_app_user();
    v_id   bigint;
BEGIN
    SELECT o.id INTO v_id FROM inventory.transfer_order o WHERE o.recommendation_id = p_recommendation_id;
    IF FOUND THEN
        RETURN QUERY SELECT v_id, NULL::text, NULL::text;
        RETURN;
    END IF;
    BEGIN
        INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by, recommendation_id)
        VALUES (p_from_warehouse_id, p_to_warehouse_id, v_user, p_recommendation_id) RETURNING id INTO v_id;
        INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity, proposed_qty, override_reason)
        VALUES (v_id, p_part_id, p_quantity, p_proposed_qty, p_override_reason);
        PERFORM inventory.reserve_transfer(v_id, v_user);
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE LIKE 'SS%' THEN
            RETURN QUERY SELECT NULL::bigint, SQLSTATE::text, SQLERRM::text;
            RETURN;
        END IF;
        RAISE;
    END;
    RETURN QUERY SELECT v_id, NULL::text, NULL::text;
END $$;
COMMENT ON FUNCTION inventory.fulfil_transfer_request(bigint, smallint, smallint, bigint, numeric, numeric, text) IS
    '#14: the TransferRequested consumer creates and approves the transfer of a recommendation as the deciding user (attribution only, ADR 0024); a business refusal (SS code) comes back as a row for TransferRejected; idempotent per recommendation.';
REVOKE EXECUTE ON FUNCTION inventory.fulfil_transfer_request(bigint, smallint, smallint, bigint, numeric, numeric, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.fulfil_transfer_request(bigint, smallint, smallint, bigint, numeric, numeric, text) TO app_write;
