-- =============================================================================
-- Procurement 0020 — no Procurement object writes Inventory's schema (ADR 0031 decision 8; MODULE_MAPPING X12; PR 7q2).
-- procurement.post_goods_receipt no longer writes the RECEIPT_PO movement: Inventory posts it from GoodsReceiptPosted
-- (inventory.post_goods_receipt, one movement per receipt line). Everything else is unchanged from procurement/0019.
-- =============================================================================

CREATE OR REPLACE FUNCTION procurement.post_goods_receipt(
    p_supplier_id integer, p_warehouse_id smallint, p_delivery_note text, p_po_line_ids bigint[], p_quantities numeric[]) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user    uuid := util.require_permission('Procurement.PurchaseOrder.Receive');
    v_receipt bigint;
    v_line    record;
BEGIN
    PERFORM util.require_hub(p_warehouse_id);
    IF coalesce(cardinality(p_po_line_ids), 0) = 0 OR cardinality(p_po_line_ids) <> cardinality(p_quantities) THEN
        RAISE EXCEPTION 'A goods receipt needs at least one line.' USING ERRCODE = 'invalid_parameter_value';
    END IF;
    IF (SELECT count(DISTINCT x) FROM unnest(p_po_line_ids) x) <> cardinality(p_po_line_ids) THEN
        RAISE EXCEPTION 'Each purchase-order line appears only once on a goods receipt.' USING ERRCODE = 'invalid_parameter_value';
    END IF;

    -- Lock order: the orders, then the lines, each in id order.
    PERFORM 1 FROM procurement.purchase_order po
     WHERE po.id IN (SELECT l.purchase_order_id FROM procurement.purchase_order_line l WHERE l.id = ANY (p_po_line_ids))
     ORDER BY po.id FOR UPDATE;
    PERFORM 1 FROM procurement.purchase_order_line l WHERE l.id = ANY (p_po_line_ids) ORDER BY l.id FOR UPDATE;

    FOR v_line IN
        SELECT x.line_id, x.qty, l.id, l.part_id, l.quantity, l.received_qty, l.unit_price,
               po.number, po.status, po.supplier_id, po.warehouse_id, p.oem_part_number
        FROM unnest(p_po_line_ids, p_quantities) AS x (line_id, qty)
        LEFT JOIN procurement.purchase_order_line l ON l.id = x.line_id
        LEFT JOIN procurement.purchase_order po ON po.id = l.purchase_order_id
        LEFT JOIN procurement.part_snapshot p ON p.part_id = l.part_id
        ORDER BY x.line_id
    LOOP
        IF v_line.id IS NULL THEN
            RAISE EXCEPTION 'Purchase-order line % does not exist.', v_line.line_id USING ERRCODE = 'no_data_found';
        END IF;
        IF v_line.supplier_id <> p_supplier_id OR v_line.warehouse_id <> p_warehouse_id THEN
            RAISE EXCEPTION 'Purchase order % is for another supplier or warehouse than this receipt.', v_line.number
                  USING ERRCODE = 'invalid_parameter_value';
        END IF;
        IF v_line.status NOT IN ('approved', 'exported', 'partially_received') THEN
            RAISE EXCEPTION 'Purchase order % is % and cannot be received.', v_line.number, replace(v_line.status::text, '_', ' ')
                  USING ERRCODE = 'SS300';
        END IF;
        IF v_line.qty IS NULL OR v_line.qty <= 0 OR round(v_line.qty, 3) <> v_line.qty THEN
            RAISE EXCEPTION 'Part %: a received quantity is greater than zero and has at most three decimals.',
                  coalesce(v_line.oem_part_number, v_line.part_id::text) USING ERRCODE = 'invalid_parameter_value';
        END IF;
        IF v_line.qty > v_line.quantity - v_line.received_qty THEN
            RAISE EXCEPTION 'Part %: % exceeds the open quantity % of purchase order %; an over-receipt is refused.',
                  coalesce(v_line.oem_part_number, v_line.part_id::text), trim_scale(v_line.qty),
                  trim_scale(v_line.quantity - v_line.received_qty), v_line.number USING ERRCODE = 'SS403';
        END IF;
    END LOOP;

    INSERT INTO procurement.goods_receipt (supplier_id, warehouse_id, delivery_note, received_at, posted_by)
    VALUES (p_supplier_id, p_warehouse_id, nullif(trim(p_delivery_note), ''), now(), v_user)
    RETURNING id INTO v_receipt;
    INSERT INTO procurement.goods_receipt_line (goods_receipt_id, purchase_order_line_id, purchase_order_id, part_id, quantity, unit_cost)
    SELECT v_receipt, l.id, l.purchase_order_id, l.part_id, x.qty, l.unit_price
    FROM unnest(p_po_line_ids, p_quantities) AS x (line_id, qty)
    JOIN procurement.purchase_order_line l ON l.id = x.line_id
    ORDER BY l.id;

    UPDATE procurement.purchase_order_line l SET received_qty = l.received_qty + x.qty
      FROM unnest(p_po_line_ids, p_quantities) AS x (line_id, qty)
     WHERE l.id = x.line_id;

    -- Every receipt raises the revision of its orders, whether the status changes or not.
    UPDATE procurement.purchase_order po
       SET status = CASE WHEN EXISTS (SELECT 1 FROM procurement.purchase_order_line l
                                      WHERE l.purchase_order_id = po.id AND l.received_qty < l.quantity)
                         THEN 'partially_received'::procurement.po_status
                         ELSE 'received'::procurement.po_status END,
           revision = po.revision + 1
     WHERE po.id IN (SELECT r.purchase_order_id FROM procurement.goods_receipt_line r WHERE r.goods_receipt_id = v_receipt);
    RETURN v_receipt;
END $$;
