-- =============================================================================
-- Inventory 0027 — warehouses on the shared catalogue mechanism (STAGE_7_PLAN 3.1 and 12.2, PR 7j2; ADR 0025, 0029).
-- Migration WarehousesAsCatalogue adds the archive columns (EF), runs this script and then drops is_active, which no
-- SQL object reads. This script:
--   * backfills the archive columns from is_active (a deactivated warehouse is archived as of its creation);
--   * adds the audit and updated_at triggers and registers the table for record history;
--   * grants INSERT and UPDATE of every column but code: the warehouse code is fixed for everyone, administrators
--     included (product owner, 28 November 2026; plan 14.3 item 9), and the database refuses a changed code (42501);
--   * inventory.warehouse_archive_reasons(id) lists what still uses a warehouse, in the API's words; the API guard and
--     the trigger both call it, so they refuse for the same reasons (SS501):
--       the central hub, stock on hand or reserved, open transfers from or to it, kit holds, open service orders and
--       active machines based there (from Fleet's hub references, ADR 0029), responsible employees;
--   * inventory.v_archived_hub_in_use shows archived warehouses that still have open Fleet references, the visible
--     trace of the accepted event-lag window (ADR 0029 decision 5).
-- =============================================================================

UPDATE inventory.warehouse SET is_archived = true, archived_at = created_at WHERE NOT is_active;

COMMENT ON COLUMN inventory.warehouse.id IS 'Surrogate primary key.';
COMMENT ON COLUMN inventory.warehouse.name IS 'Display name.';
COMMENT ON COLUMN inventory.warehouse.is_archived IS 'Archived instead of deleted: kept on history, cannot be chosen (SS500).';
COMMENT ON COLUMN inventory.warehouse.archived_by IS 'User who archived the record (iam.app_user).';

CREATE TRIGGER trg_warehouse_updated_at BEFORE UPDATE ON inventory.warehouse
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON inventory.warehouse
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();

INSERT INTO audit.history_table (table_name) VALUES ('inventory.warehouse') ON CONFLICT DO NOTHING;

-- app_admin had UPDATE on the whole table since 0004: replaced by the same column list, so no application role
-- can change a code.
REVOKE UPDATE ON inventory.warehouse FROM app_admin;
GRANT SELECT ON inventory.warehouse TO app_read;
GRANT INSERT ON inventory.warehouse TO app_write;
GRANT UPDATE (name, city, address, is_central_hub, latitude, longitude, is_archived, archived_at, archived_by, updated_at)
    ON inventory.warehouse TO app_write, app_admin;

CREATE FUNCTION inventory.warehouse_archive_reasons(p_warehouse_id smallint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    IF EXISTS (SELECT 1 FROM inventory.warehouse w WHERE w.id = p_warehouse_id AND w.is_central_hub) THEN
        v_reasons := v_reasons || 'the central hub; make another warehouse central first'::text;
    END IF;

    SELECT count(*) INTO v_count FROM inventory.stock_balance s
     WHERE s.warehouse_id = p_warehouse_id AND (s.on_hand_qty > 0 OR s.reserved_qty > 0);
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s part(s) with stock on hand or reserved', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.transfer_order t
     WHERE (t.from_warehouse_id = p_warehouse_id OR t.to_warehouse_id = p_warehouse_id) AND t.status IN ('proposed', 'approved', 'dispatched');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open transfer(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.stock_reservation r
     WHERE r.warehouse_id = p_warehouse_id AND r.service_order_line_id IS NOT NULL AND r.status IN ('soft', 'firm');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s kit hold(s) for service orders', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.fleet_hub_reference f
     WHERE f.warehouse_id = p_warehouse_id AND f.is_open AND f.record_kind = 'service_order';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open service order(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.fleet_hub_reference f
     WHERE f.warehouse_id = p_warehouse_id AND f.is_open AND f.record_kind = 'machine';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active machine(s) based here', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.warehouse_responsible r WHERE r.warehouse_id = p_warehouse_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s responsible employee(s); remove them first', v_count);
    END IF;

    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION inventory.warehouse_archive_reasons(smallint) IS
    'What still uses a warehouse, in the API''s words; empty when it may be archived. Used by the API guard and trg_warehouse_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION inventory.warehouse_archive_reasons(smallint) TO app_read;

CREATE FUNCTION inventory.trg_warehouse_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := inventory.warehouse_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Warehouse % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_warehouse_catalogue_guard() IS
    'Warehouses: archiving is refused while inventory.warehouse_archive_reasons lists anything (SS501 with every reason).';

CREATE TRIGGER trg_warehouse_catalogue_guard BEFORE UPDATE OF is_archived ON inventory.warehouse
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_warehouse_catalogue_guard();

CREATE VIEW inventory.v_archived_hub_in_use AS
SELECT w.id AS warehouse_id, w.code, w.archived_at,
       count(*) FILTER (WHERE f.record_kind = 'service_order') AS open_service_orders,
       count(*) FILTER (WHERE f.record_kind = 'machine')       AS active_machines
FROM inventory.warehouse w
JOIN inventory.fleet_hub_reference f ON f.warehouse_id = w.id AND f.is_open
WHERE w.is_archived
GROUP BY w.id, w.code, w.archived_at;
COMMENT ON VIEW inventory.v_archived_hub_in_use IS
    'Archived warehouses that still have open Fleet service orders or active machines: the visible trace of the event-lag window (ADR 0029 decision 5); expected to be empty.';
GRANT SELECT ON inventory.v_archived_hub_in_use TO app_read;
