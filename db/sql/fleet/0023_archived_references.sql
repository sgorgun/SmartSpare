-- =============================================================================
-- Fleet 0023 — service orders refuse archived references (STAGE_7_PLAN 4.1, 14.9 and 14.10, PR 7n1b).
-- The database twin of the API's OrderReferences and RepairWorks, with the same words (util.raise_archived_reference):
--   * service orders: a decommissioned machine (SS102, the API's FleetErrors.MachineNotActive, which only the API refused
--     before; 12.1) and a machine whose customer is archived (SS500). The customer archive guard keeps an archived
--     customer to decommissioned machines only, so the first rule usually answers (14.10 item 1);
--   * service-order lines: a part that Fleet's part copy marks inactive (SS500). A part missing from the copy passes, as
--     for standard kits: Inventory's kit reservation and issue read the real part, so an archived part is never reserved
--     or issued (14.10 item 3);
--   * service-order works: the archived-work sentence of 7m3a becomes the shared one.
-- Orders and lines check only writers that are not the table owner (SECURITY INVOKER, current_user), so the drafting
-- function from a maintenance plan and the demo data stay as they are: drafts are already refused for a decommissioned
-- machine by the due calculation. Every check runs only when the write inserts or changes the reference (new writes only).
-- =============================================================================

CREATE FUNCTION fleet.trg_service_order_machine_active() RETURNS trigger
LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_machine record;
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;   -- the drafting function and the demo data run as the owner
    END IF;
    IF TG_OP = 'INSERT' OR NEW.machine_id IS DISTINCT FROM OLD.machine_id THEN
        SELECT m.status, c.customer_code, c.is_archived AS customer_archived INTO v_machine
        FROM fleet.machine m JOIN fleet.customer c ON c.id = m.customer_id WHERE m.id = NEW.machine_id;
        IF NOT FOUND THEN
            RETURN NEW;   -- the FK reports a missing machine
        END IF;
        IF v_machine.status = 'decommissioned' THEN
            RAISE EXCEPTION 'The machine is decommissioned: it takes no readings or service orders. Restore it first.' USING ERRCODE = 'SS102';
        END IF;
        IF v_machine.customer_archived THEN
            PERFORM util.raise_archived_reference('customer', v_machine.customer_code);
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_service_order_machine_active() IS
    'A new service order, or one moved to another machine, needs a machine that is not decommissioned (SS102) and an active customer (SS500); the API checks the same (OrderReferences). The table owner is exempt.';
REVOKE EXECUTE ON FUNCTION fleet.trg_service_order_machine_active() FROM PUBLIC;
CREATE TRIGGER trg_service_order_machine_active BEFORE INSERT OR UPDATE OF machine_id ON fleet.service_order
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_order_machine_active();

CREATE FUNCTION fleet.trg_service_order_line_part_active() RETURNS trigger
LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_number text;
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;   -- the drafting function carries the plan kit as it is
    END IF;
    IF TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id THEN
        SELECT s.oem_part_number INTO v_number FROM fleet.part_snapshot s WHERE s.part_id = NEW.part_id AND NOT s.is_active;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('part', v_number);
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_service_order_line_part_active() IS
    'A new service-order line, or a changed part on one, cannot use a part that Fleet''s copy marks inactive (SS500); a part missing from the copy passes (Inventory checks the real part). The table owner is exempt.';
REVOKE EXECUTE ON FUNCTION fleet.trg_service_order_line_part_active() FROM PUBLIC;
CREATE TRIGGER trg_service_order_line_part_active BEFORE INSERT OR UPDATE OF part_id ON fleet.service_order_line
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_order_line_part_active();

CREATE OR REPLACE FUNCTION fleet.trg_service_order_work_valid() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_work  record;
    v_model integer;
    v_brand smallint;
BEGIN
    SELECT w.code, w.is_archived, w.model_id, w.brand_id INTO v_work FROM fleet.service_work w WHERE w.id = NEW.service_work_id;
    IF NOT FOUND THEN
        RETURN NEW;   -- the FK reports a missing work
    END IF;
    IF v_work.is_archived THEN
        PERFORM util.raise_archived_reference('service work', v_work.code);
    END IF;
    SELECT m.model_id, mm.brand_id INTO v_model, v_brand
    FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id JOIN fleet.machine_model mm ON mm.id = m.model_id
    WHERE so.id = NEW.service_order_id;
    IF (v_work.model_id IS NOT NULL AND v_work.model_id IS DISTINCT FROM v_model)
       OR (v_work.brand_id IS NOT NULL AND v_work.brand_id IS DISTINCT FROM v_brand) THEN
        RAISE EXCEPTION 'The service work % is for another model or brand than the machine''s', v_work.code USING ERRCODE = 'SS500';
    END IF;
    RETURN NEW;
END $$;
