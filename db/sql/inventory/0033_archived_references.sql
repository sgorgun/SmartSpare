-- =============================================================================
-- Inventory 0033 — documents refuse archived references (STAGE_7_PLAN 4.1 and 14.9, PR 7n1a).
-- The API refuses an archived part, warehouse or adjustment reason with SS500 (ActiveReferences over the loaded
-- records); these triggers are its database twin for every writer, with the same sentence through
-- util.raise_archived_reference:
--   * transfer orders: an archived source or destination warehouse (the archived route is refused since 7j2b by
--     trg_transfer_route_not_archived);
--   * transfer order lines: an archived part;
--   * stock adjustments (ADJUSTMENT_IN/OUT movements): an archived warehouse, part or adjustment reason.
-- New writes only (14.9): a trigger checks a reference only when the write inserts it or changes it, so an open
-- document keeps what it has; the archive guards already refuse to archive a record that open documents use.
-- =============================================================================

CREATE FUNCTION inventory.trg_transfer_order_warehouses_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.from_warehouse_id IS DISTINCT FROM OLD.from_warehouse_id THEN
        SELECT w.code INTO v_code FROM inventory.warehouse w WHERE w.id = NEW.from_warehouse_id AND w.is_archived;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('warehouse', v_code);
        END IF;
    END IF;
    IF TG_OP = 'INSERT' OR NEW.to_warehouse_id IS DISTINCT FROM OLD.to_warehouse_id THEN
        SELECT w.code INTO v_code FROM inventory.warehouse w WHERE w.id = NEW.to_warehouse_id AND w.is_archived;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('warehouse', v_code);
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_transfer_order_warehouses_active() IS
    'A new transfer, or a changed hub on one, cannot use an archived source or destination warehouse (SS500, STAGE_7_PLAN 4.1); the API checks the same (TransferReferences).';
REVOKE EXECUTE ON FUNCTION inventory.trg_transfer_order_warehouses_active() FROM PUBLIC;
CREATE TRIGGER trg_transfer_order_warehouses_active BEFORE INSERT OR UPDATE OF from_warehouse_id, to_warehouse_id ON inventory.transfer_order
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_transfer_order_warehouses_active();

CREATE FUNCTION inventory.trg_transfer_line_part_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_number text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id THEN
        SELECT p.oem_part_number INTO v_number FROM catalog.part p WHERE p.id = NEW.part_id AND p.is_archived;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('part', v_number);
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_transfer_line_part_active() IS
    'A new transfer line, or a changed part on one, cannot use an archived part (SS500, STAGE_7_PLAN 4.1); the API checks the same (TransferReferences).';
REVOKE EXECUTE ON FUNCTION inventory.trg_transfer_line_part_active() FROM PUBLIC;
CREATE TRIGGER trg_transfer_line_part_active BEFORE INSERT OR UPDATE OF part_id ON inventory.transfer_order_line
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_transfer_line_part_active();

-- The ledger is immutable (no UPDATE), so an adjustment is checked when it is inserted.
CREATE FUNCTION inventory.trg_stock_adjustment_references_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF NEW.movement_type_code NOT IN ('ADJUSTMENT_IN', 'ADJUSTMENT_OUT') THEN
        RETURN NEW;
    END IF;
    SELECT w.code INTO v_code FROM inventory.warehouse w WHERE w.id = NEW.warehouse_id AND w.is_archived;
    IF FOUND THEN
        PERFORM util.raise_archived_reference('warehouse', v_code);
    END IF;
    SELECT p.oem_part_number INTO v_code FROM catalog.part p WHERE p.id = NEW.part_id AND p.is_archived;
    IF FOUND THEN
        PERFORM util.raise_archived_reference('part', v_code);
    END IF;
    SELECT r.code INTO v_code FROM inventory.adjustment_reason r WHERE r.id = NEW.adjustment_reason_id AND r.is_archived;
    IF FOUND THEN
        PERFORM util.raise_archived_reference('adjustment reason', v_code);
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_stock_adjustment_references_active() IS
    'A new stock adjustment cannot use an archived warehouse, part or adjustment reason (SS500, STAGE_7_PLAN 4.1); the API checks the same (StockMovement.Adjust).';
REVOKE EXECUTE ON FUNCTION inventory.trg_stock_adjustment_references_active() FROM PUBLIC;
CREATE TRIGGER trg_stock_adjustment_references_active BEFORE INSERT ON inventory.stock_movement
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_stock_adjustment_references_active();
