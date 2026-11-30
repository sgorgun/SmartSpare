-- =============================================================================
-- Inventory 0037 — RECEIPT_PO from GoodsReceiptPosted (ADR 0031 decisions 6-8; STAGE_7_PLAN 5.3, 14.15; PR 7q2).
-- * inventory.goods_receipt_posting (table in the EF model): one row per posted receipt line, keyed by the receipt line
--   id. Its key makes a second RECEIPT_PO for the same line impossible, whatever the inbox says (ADR 0031 decision 7).
-- * inventory.post_goods_receipt(...) (SECURITY DEFINER), called by Inventory's consumer of GoodsReceiptPosted: locks the
--   balances of the hub's parts in (part_id, warehouse_id) order (the lock rule of #251), records each line once and
--   writes its RECEIPT_PO movement with the order line as lineage and the receipt number as document reference. A line
--   already posted is skipped. Consumers check at most util.require_app_user (ADR 0024); stock only grows, so a receipt
--   never fails here.
-- From now on no Procurement object writes Inventory's schema (MODULE_MAPPING X12, procurement/0020).
-- =============================================================================

GRANT SELECT ON inventory.goods_receipt_posting TO app_read, app_ml;

CREATE FUNCTION inventory.post_goods_receipt(
    p_occurred_at timestamptz, p_receipt_id bigint, p_number text, p_warehouse_id smallint,
    p_line_ids bigint[], p_po_line_ids bigint[], p_part_ids bigint[], p_quantities numeric[], p_costs numeric[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user  uuid := util.require_app_user();
    v_moved integer;
BEGIN
    -- The lock order of every function on stock_balance (#251): balances first, in (part_id, warehouse_id) order.
    PERFORM 1 FROM inventory.stock_balance b
     WHERE b.warehouse_id = p_warehouse_id AND b.part_id = ANY (p_part_ids)
     ORDER BY b.part_id, b.warehouse_id FOR UPDATE;

    WITH posted AS (
        INSERT INTO inventory.goods_receipt_posting
            (goods_receipt_line_id, goods_receipt_id, receipt_number, purchase_order_line_id, warehouse_id, part_id, quantity, unit_cost, movement_occurred_at)
        SELECT x.line_id, p_receipt_id, p_number, x.po_line_id, p_warehouse_id, x.part_id, x.qty, x.cost, p_occurred_at
        FROM unnest(p_line_ids, p_po_line_ids, p_part_ids, p_quantities, p_costs) AS x (line_id, po_line_id, part_id, qty, cost)
        ORDER BY x.part_id, x.line_id
        ON CONFLICT (goods_receipt_line_id) DO NOTHING   -- posted before: never a second movement
        RETURNING purchase_order_line_id, part_id, quantity, unit_cost)
    INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost,
                                          purchase_order_line_id, external_doc_ref, created_by)
    SELECT p_occurred_at, p_warehouse_id, p.part_id, 'RECEIPT_PO', p.quantity, p.unit_cost, p.purchase_order_line_id, p_number, v_user
    FROM posted p ORDER BY p.part_id;
    GET DIAGNOSTICS v_moved = ROW_COUNT;
    RETURN v_moved;
END $$;
COMMENT ON FUNCTION inventory.post_goods_receipt(timestamptz, bigint, text, smallint, bigint[], bigint[], bigint[], numeric[], numeric[]) IS
    'Posts a GoodsReceiptPosted into stock: one RECEIPT_PO per receipt line, guaranteed by inventory.goods_receipt_posting (ADR 0031); balances locked in (part, hub) order. Returns the movements written.';
REVOKE EXECUTE ON FUNCTION inventory.post_goods_receipt(timestamptz, bigint, text, smallint, bigint[], bigint[], bigint[], numeric[], numeric[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.post_goods_receipt(timestamptz, bigint, text, smallint, bigint[], bigint[], bigint[], numeric[], numeric[])
    TO smartspare_api, smartspare_inventory;
