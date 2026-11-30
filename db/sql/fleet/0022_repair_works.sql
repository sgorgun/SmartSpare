-- =============================================================================
-- Fleet 0022 — repairs made of service works (PR 7m3a; STAGE_7_PLAN 4.3 item 4).
-- The API records a repair's works in fleet.service_order_work (fleet.create_service_order_draft already writes a
-- planned order's works as the owner). The database repeats the API's rules for every writer that is not the owner:
--   * app_write inserts order works, under Fleet.ServiceOrder.Create (util.trg_require_write_permission);
--   * an archived work, or one for another model or brand than the machine's, is refused (SS500), the same rules as
--     RepairWorks.Check in the API.
-- =============================================================================

GRANT INSERT ON fleet.service_order_work TO app_write;

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.service_order_work
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.ServiceOrder.Create', 'Fleet.ServiceOrder.Edit', 'Fleet.ServiceOrder.Edit');

CREATE FUNCTION fleet.trg_service_order_work_valid() RETURNS trigger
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
        RAISE EXCEPTION 'The service work % is archived and cannot be chosen', v_work.code USING ERRCODE = 'SS500';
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
COMMENT ON FUNCTION fleet.trg_service_order_work_valid() IS
    'An order''s service work is active and applies to the machine''s model or brand, or to any machine (SS500); the API checks the same (RepairWorks).';
REVOKE EXECUTE ON FUNCTION fleet.trg_service_order_work_valid() FROM PUBLIC;
CREATE TRIGGER trg_service_order_work_valid BEFORE INSERT OR UPDATE OF service_work_id ON fleet.service_order_work
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_order_work_valid();
