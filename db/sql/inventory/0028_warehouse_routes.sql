-- =============================================================================
-- Inventory 0028 — transport routes as maintained data (STAGE_7_PLAN 3.1 and 12.2, PR 7j2b). Migration WarehouseRoutes
-- adds the archive columns (EF); this script:
--   * adds the audit and updated_at triggers;
--   * grants INSERT and UPDATE of every column but the pair (from_warehouse_id, to_warehouse_id), which never changes;
--     app_admin's table-wide UPDATE of inventory/0004 is replaced by the same column list;
--   * trg_warehouse_route_guard repeats the API's rules: a route needs two active warehouses (SS500); while an open
--     transfer (proposed, approved, dispatched) runs between the same pair in the route's direction, the route can be
--     neither changed nor archived (SS501, product owner, 28 November 2026; plan 14.3 item 9);
--   * trg_transfer_route_not_archived refuses a new transfer on an archived route (SS500).
-- =============================================================================

CREATE TRIGGER trg_warehouse_route_updated_at BEFORE UPDATE ON inventory.warehouse_route
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON inventory.warehouse_route
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();

REVOKE UPDATE ON inventory.warehouse_route FROM app_admin;
GRANT SELECT ON inventory.warehouse_route TO app_read;
GRANT INSERT ON inventory.warehouse_route TO app_write, app_admin;
GRANT UPDATE (distance_km, transit_hours, transport_cost_eur, is_archived, archived_at, archived_by, updated_at)
    ON inventory.warehouse_route TO app_write, app_admin;

CREATE FUNCTION inventory.trg_warehouse_route_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_open bigint;
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF EXISTS (SELECT 1 FROM inventory.warehouse w WHERE w.id IN (NEW.from_warehouse_id, NEW.to_warehouse_id) AND w.is_archived) THEN
            RAISE EXCEPTION 'A route between archived warehouses cannot be created' USING ERRCODE = 'SS500';
        END IF;
        RETURN NEW;
    END IF;

    IF (NEW.distance_km, NEW.transit_hours, NEW.transport_cost_eur) IS DISTINCT FROM (OLD.distance_km, OLD.transit_hours, OLD.transport_cost_eur)
       OR (NEW.is_archived AND NOT OLD.is_archived) THEN
        SELECT count(*) INTO v_open FROM inventory.transfer_order t
         WHERE t.from_warehouse_id = NEW.from_warehouse_id AND t.to_warehouse_id = NEW.to_warehouse_id
           AND t.status IN ('proposed', 'approved', 'dispatched');
        IF v_open > 0 THEN
            RAISE EXCEPTION 'The route cannot be changed while it is in use: % open transfer(s) between these warehouses in this direction', v_open
                USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_warehouse_route_guard() IS
    'Routes: no route between archived warehouses (SS500); no change or archiving while open transfers run between the pair in this direction (SS501).';

CREATE TRIGGER trg_warehouse_route_guard BEFORE INSERT OR UPDATE ON inventory.warehouse_route
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_warehouse_route_guard();

CREATE FUNCTION inventory.trg_transfer_route_not_archived() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM inventory.warehouse_route r
               WHERE r.from_warehouse_id = NEW.from_warehouse_id AND r.to_warehouse_id = NEW.to_warehouse_id AND r.is_archived) THEN
        RAISE EXCEPTION 'The transport route is archived and cannot be chosen' USING ERRCODE = 'SS500';
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_transfer_route_not_archived() IS 'A new transfer cannot use an archived route (SS500, PR 7j2b).';

CREATE TRIGGER trg_transfer_route_not_archived BEFORE INSERT ON inventory.transfer_order
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_transfer_route_not_archived();
