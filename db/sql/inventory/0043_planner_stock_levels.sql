-- =============================================================================
-- Inventory 0043 — stock levels "set by planner" and the database twin of their permission (migration PlannerStockLevels,
-- PR 8g1a1, STAGE_8_PLAN 14.2, #335).
-- A planner's save marks the levels of a part in a hub (levels_set_by, levels_set_at): Forecasting then uses the planner's
-- safety stock instead of its computed one; "Revert to computed" clears the mark. Until now app_write could change the
-- levels directly although the API requires Inventory.Stock.EditLevels (finding in STAGE_8_PLAN 12.1). The row trigger
-- below is the twin: changing the levels or the mark needs the permission, and the mark is stamped from the session (the
-- account and the time of the database), so it cannot be forged. Setting the levels always marks them; clearing the mark
-- without changing the levels is the revert. The table owner (migrations, T001, test setup) is exempt and writes the mark
-- as given. Every change is audited by trg_audit (0002).
-- =============================================================================

GRANT UPDATE (levels_set_by, levels_set_at) ON inventory.warehouse_part TO app_write;

CREATE FUNCTION inventory.trg_warehouse_part_levels() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid;
    v_levels_changed boolean := NEW.safety_stock_qty IS DISTINCT FROM OLD.safety_stock_qty
                                OR NEW.max_stock_qty IS DISTINCT FROM OLD.max_stock_qty;
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    IF v_levels_changed OR NEW.levels_set_by IS DISTINCT FROM OLD.levels_set_by
       OR NEW.levels_set_at IS DISTINCT FROM OLD.levels_set_at THEN
        v_user := util.require_permission('Inventory.Stock.EditLevels');
        IF NEW.levels_set_by IS NULL AND NOT v_levels_changed THEN
            NEW.levels_set_at := NULL;
        ELSE
            NEW.levels_set_by := v_user;
            NEW.levels_set_at := now();
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_warehouse_part_levels() IS
    'BEFORE UPDATE on warehouse_part: changing the levels or the "set by planner" mark needs Inventory.Stock.EditLevels (SS301); a level change marks them with the session user and now(), clearing the mark alone reverts to computed (STAGE_8_PLAN 14.2). The table owner is exempt.';

REVOKE EXECUTE ON FUNCTION inventory.trg_warehouse_part_levels() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.trg_warehouse_part_levels() TO app_write;

CREATE TRIGGER trg_warehouse_part_levels BEFORE UPDATE ON inventory.warehouse_part
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_warehouse_part_levels();
