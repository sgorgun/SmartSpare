-- =============================================================================
-- Inventory 0046 — the counter sale (PR 9e; STAGE_9_PLAN 4; #479, the owner's 15.43 item 3).
-- inventory.record_counter_sale(hub, part, quantity, document reference) posts one ISSUE_SALE through the stock ledger:
--   * the database twin of POST /api/v1/inventory/sales: Inventory.Sale.Record (SS301) and write access to the hub (SS302);
--   * an archived hub or part is refused (SS500), as for an adjustment;
--   * the hub's balance row is locked first (the one stock_balance row, the lock order of #251), and the ledger trigger
--     refuses a sale larger than the available stock (SS200);
--   * the POS or invoice reference is required (ck_stock_movement_source_document);
--   * the demand-week trigger marks the week dirty, so the sale reaches Forecasting's weekly demand copy like any demand.
-- A direct INSERT of ISSUE_SALE by an application role is refused by trg_stock_movement_write_permission (R4); this
-- function runs as the owner. Returns the movement id.
-- =============================================================================

CREATE FUNCTION inventory.record_counter_sale(p_warehouse_id smallint, p_part_id bigint, p_quantity numeric, p_document_ref text)
RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid;
    v_code text;
    v_id   bigint;
BEGIN
    PERFORM util.require_permission('Inventory.Sale.Record');
    v_user := util.require_hub(p_warehouse_id);
    SELECT w.code INTO v_code FROM inventory.warehouse w WHERE w.id = p_warehouse_id AND w.is_archived;
    IF FOUND THEN
        PERFORM util.raise_archived_reference('warehouse', v_code);
    END IF;
    SELECT p.oem_part_number INTO v_code FROM catalog.part p WHERE p.id = p_part_id AND p.is_archived;
    IF FOUND THEN
        PERFORM util.raise_archived_reference('part', v_code);
    END IF;
    PERFORM 1 FROM inventory.stock_balance b WHERE b.warehouse_id = p_warehouse_id AND b.part_id = p_part_id FOR UPDATE;

    INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost,
                                          external_doc_ref, created_by)
    SELECT now(), p_warehouse_id, p_part_id, 'ISSUE_SALE', p_quantity, p.unit_cost, btrim(p_document_ref), v_user
    FROM catalog.part p WHERE p.id = p_part_id
    RETURNING id INTO v_id;
    RETURN v_id;
END $$;
COMMENT ON FUNCTION inventory.record_counter_sale(smallint, bigint, numeric, text) IS
    'A counter sale through the stock ledger (9e, #479): Inventory.Sale.Record (SS301), the hub (SS302), no archived hub or part (SS500), no negative stock (SS200); the sale feeds the weekly demand copy.';

REVOKE EXECUTE ON FUNCTION inventory.record_counter_sale(smallint, bigint, numeric, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.record_counter_sale(smallint, bigint, numeric, text) TO app_write;
