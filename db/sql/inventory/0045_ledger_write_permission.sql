-- =============================================================================
-- Inventory 0045 — the database twin of a stock adjustment's permission and hub (migration LedgerWritePermission,
-- STAGE_9_PLAN 8 R4).
-- POST /api/v1/inventory/stock-adjustments requires Inventory.Stock.Adjust and, for a keeper, the own hub (SS302), but the
-- application role inserts the ADJUSTMENT_IN / ADJUSTMENT_OUT row itself, and the database checked neither: app_write could
-- post any movement type for any hub directly. The row trigger below is the twin:
--   * an adjustment needs Inventory.Stock.Adjust (SS301) and write access to the hub (util.require_hub, SS302);
--   * every other movement type is posted only by its SECURITY DEFINER function (transfers, service kits, goods receipts,
--     the import), which runs as the owner, so a direct insert of one by an application role is refused (SS301).
-- The table owner (those functions, migrations, T001, test setup) is exempt, as in inventory.trg_warehouse_part_levels.
-- =============================================================================

CREATE FUNCTION inventory.trg_stock_movement_write_permission() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    IF NEW.movement_type_code IN ('ADJUSTMENT_IN', 'ADJUSTMENT_OUT') THEN
        PERFORM util.require_permission('Inventory.Stock.Adjust');
        PERFORM util.require_hub(NEW.warehouse_id);
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'A % movement is posted through its function, not inserted directly', NEW.movement_type_code
        USING ERRCODE = 'SS301';
END $$;
COMMENT ON FUNCTION inventory.trg_stock_movement_write_permission() IS
    'BEFORE INSERT on stock_movement: an adjustment needs Inventory.Stock.Adjust (SS301) and the hub (SS302); any other type only through its SECURITY DEFINER function (STAGE_9_PLAN 8 R4). The table owner is exempt.';

REVOKE EXECUTE ON FUNCTION inventory.trg_stock_movement_write_permission() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.trg_stock_movement_write_permission() TO app_write;

CREATE TRIGGER trg_stock_movement_write_permission BEFORE INSERT ON inventory.stock_movement
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_stock_movement_write_permission();
