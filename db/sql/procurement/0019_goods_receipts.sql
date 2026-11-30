-- =============================================================================
-- Procurement 0019 — goods receipts as a final document (ADR 0031; STAGE_7_PLAN 5.2, 14.15; PR 7q1).
-- * procurement.goods_receipt / goods_receipt_line (tables in the EF model): GR-YYYY-NNNNNN, final once posted. The
--   application roles may only read them; procurement.post_goods_receipt is the one write path.
-- * post_goods_receipt creates and posts a receipt in one step: Procurement.PurchaseOrder.Receive and the hub
--   (util.require_hub, SS302); every line of a released, exported or partially received order of the receipt's supplier
--   and hub (SS300 otherwise, also for a cancelled order or one returned to draft); a quantity above zero that never
--   exceeds the open quantity (SS403, no tolerance). It raises received_qty and sets each order partially received or
--   received. Locks: the orders, then the lines, each in id order.
-- * TRANSITIONAL until 7q2: the function still writes the RECEIPT_PO movement itself, as the removed
--   receive_purchase_order_line did, so stock keeps arriving; 7q2 moves it to Inventory's consumer of GoodsReceiptPosted.
-- * A posted receipt is final (SS503). A wrong receipt is corrected with a stock adjustment, reason GOODS_RECEIPT_ERROR.
-- * Every receipt raises the order revision, also one that leaves the status partially received, so Inventory can order
--   the receipts of an order like its other events (STAGE_7_PLAN 14.14 item 5). trg_po_revision now accepts an explicit
--   raise and makes it exactly one; the application roles hold no grant on the column, so only definer functions ask.
-- * procurement.receive_purchase_order_line is dropped.
-- =============================================================================

CREATE OR REPLACE FUNCTION procurement.trg_po_revision() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    -- A status change or an explicit raise (a receipt) adds exactly one; any other write keeps the revision.
    NEW.revision := OLD.revision + CASE WHEN NEW.status IS DISTINCT FROM OLD.status OR NEW.revision > OLD.revision THEN 1 ELSE 0 END;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_po_revision() IS
    'Raises procurement.purchase_order.revision by one on a status change or an explicit raise (a receipt), keeps it otherwise (STAGE_7_PLAN 14.14 item 5, ADR 0031).';

CREATE TRIGGER trg_goods_receipt_number BEFORE INSERT ON procurement.goods_receipt
    FOR EACH ROW EXECUTE FUNCTION util.trg_assign_document_number('GR');

CREATE FUNCTION procurement.trg_goods_receipt_final() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'A posted goods receipt is final: correct a wrong receipt with a stock adjustment (reason GOODS_RECEIPT_ERROR).'
          USING ERRCODE = 'SS503';
END $$;
COMMENT ON FUNCTION procurement.trg_goods_receipt_final() IS
    'Refuses any change or removal of a posted goods receipt or its lines (ADR 0031 decision 5); corrections are stock adjustments.';
CREATE TRIGGER trg_goods_receipt_final BEFORE UPDATE OR DELETE ON procurement.goods_receipt
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_goods_receipt_final();
CREATE TRIGGER trg_goods_receipt_line_final BEFORE UPDATE OR DELETE ON procurement.goods_receipt_line
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_goods_receipt_final();

CREATE TRIGGER trg_audit AFTER INSERT ON procurement.goods_receipt
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();

CREATE FUNCTION procurement.post_goods_receipt(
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

    -- TRANSITIONAL until 7q2 (ADR 0031 decision 8): the movement, as receive_purchase_order_line wrote it.
    INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity,
                                          unit_cost, purchase_order_line_id, created_by)
    SELECT now(), p_warehouse_id, r.part_id, 'RECEIPT_PO', r.quantity, r.unit_cost, r.purchase_order_line_id, v_user
    FROM procurement.goods_receipt_line r WHERE r.goods_receipt_id = v_receipt ORDER BY r.part_id;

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
COMMENT ON FUNCTION procurement.post_goods_receipt(integer, smallint, text, bigint[], numeric[]) IS
    'Creates and posts a goods receipt (ADR 0031): Receive permission and the hub; lines of released orders of the supplier and hub; no over-receipt (SS403); raises received_qty and the order status. The only write path of procurement.goods_receipt.';
REVOKE EXECUTE ON FUNCTION procurement.post_goods_receipt(integer, smallint, text, bigint[], numeric[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.post_goods_receipt(integer, smallint, text, bigint[], numeric[]) TO app_write;

DROP FUNCTION procurement.receive_purchase_order_line(bigint, numeric);
