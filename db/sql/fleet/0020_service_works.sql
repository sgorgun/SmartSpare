-- =============================================================================
-- Fleet 0020 — service works with their standard kits (PR 7m1; STAGE_7_PLAN 3.5 and 4.3; ADR 0025).
-- Migration ServiceWorks creates fleet.service_work and fleet.service_work_part (EF), then runs this script:
--   * the updated_at and audit triggers; fleet.service_work is registered for record history;
--   * app_write writes both tables; every write needs the catalogue permissions (util.trg_require_write_permission,
--     #232): the kit is written under Create for a new work and under Edit afterwards;
--   * an archived machine model or brand cannot be chosen (SS500; a brand missing from Fleet's copy is allowed, as
--     for machine models);
--   * only active parts join a kit (SS500 from Fleet's part copy);
--   * fleet.service_work_archive_reasons(id) lists what still uses a work, in the API's words; the API guard and the
--     trigger both call it (SS501). In 7m1 nothing uses a work yet; 7m2 adds the maintenance plans;
--   * fleet.machine_model_archive_reasons gains the active service works of the model (announced in 0017).
-- =============================================================================

CREATE TRIGGER trg_service_work_updated_at BEFORE UPDATE ON fleet.service_work
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON fleet.service_work
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON fleet.service_work_part
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
INSERT INTO audit.history_table (table_name) VALUES ('fleet.service_work') ON CONFLICT DO NOTHING;

GRANT INSERT ON fleet.service_work TO app_write;
GRANT UPDATE (code, name, norm_hours, model_id, brand_id, is_archived, archived_at, archived_by, updated_at) ON fleet.service_work TO app_write;
GRANT INSERT, DELETE ON fleet.service_work_part TO app_write;
GRANT UPDATE (quantity) ON fleet.service_work_part TO app_write;

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.service_work
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.ServiceWork.Create', 'Fleet.ServiceWork.Edit', 'Fleet.ServiceWork.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.service_work_part
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.ServiceWork.Create|Fleet.ServiceWork.Edit', 'Fleet.ServiceWork.Edit', 'Fleet.ServiceWork.Edit');

-- ---------------------------------------------------------------------------
-- Archived model or brand (ADR 0029)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_service_work_references_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF NEW.model_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.model_id IS DISTINCT FROM OLD.model_id) THEN
        SELECT m.code INTO v_code FROM fleet.machine_model m WHERE m.id = NEW.model_id AND m.is_archived;
        IF FOUND THEN
            RAISE EXCEPTION 'The machine model % is archived and cannot be chosen', v_code USING ERRCODE = 'SS500';
        END IF;
    END IF;
    IF NEW.brand_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.brand_id IS DISTINCT FROM OLD.brand_id) THEN
        SELECT b.code INTO v_code FROM fleet.brand_snapshot b WHERE b.brand_id = NEW.brand_id AND b.is_archived;
        IF FOUND THEN
            RAISE EXCEPTION 'The brand % is archived and cannot be chosen', v_code USING ERRCODE = 'SS500';
        END IF;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_service_work_references_active BEFORE INSERT OR UPDATE OF model_id, brand_id ON fleet.service_work
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_work_references_active();
COMMENT ON TRIGGER trg_service_work_references_active ON fleet.service_work IS
    'A service work cannot be created with, or moved to, an archived machine model or a brand that Fleet''s brand copy marks archived (SS500).';

-- ---------------------------------------------------------------------------
-- Active parts only (STAGE_7_PLAN 3.5)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_service_work_part_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_number text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id THEN
        SELECT s.oem_part_number INTO v_number FROM fleet.part_snapshot s WHERE s.part_id = NEW.part_id AND NOT s.is_active;
        IF FOUND THEN
            RAISE EXCEPTION 'The part % is not active and cannot join a standard kit', v_number USING ERRCODE = 'SS500';
        END IF;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_service_work_part_active BEFORE INSERT OR UPDATE OF part_id ON fleet.service_work_part
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_work_part_active();
COMMENT ON TRIGGER trg_service_work_part_active ON fleet.service_work_part IS
    'Only parts that Fleet''s part copy marks active join a standard kit (SS500); kits keep a part that becomes inactive later.';

-- ---------------------------------------------------------------------------
-- Archive guard
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.service_work_archive_reasons(p_service_work_id integer) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    -- Maintenance plans join in 7m2 (fleet.maintenance_plan_work, STAGE_7_PLAN 4.3).
    PERFORM p_service_work_id;
    RETURN '{}'::text[];
END $$;
COMMENT ON FUNCTION fleet.service_work_archive_reasons(integer) IS
    'What still uses a service work, in the API''s words; empty when it may be archived. Used by the API guard and trg_service_work_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION fleet.service_work_archive_reasons(integer) TO app_read;

CREATE FUNCTION fleet.trg_service_work_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := fleet.service_work_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Service work % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_service_work_catalogue_guard() IS
    'Service works: archiving is refused while fleet.service_work_archive_reasons lists anything (SS501 with every reason).';
CREATE TRIGGER trg_service_work_catalogue_guard BEFORE UPDATE OF is_archived ON fleet.service_work
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_service_work_catalogue_guard();

-- ---------------------------------------------------------------------------
-- A machine model with active service works is not archived (STAGE_7_PLAN 3.5)
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fleet.machine_model_archive_reasons(p_model_id integer) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM fleet.machine m WHERE m.model_id = p_model_id AND m.status <> 'decommissioned';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s machine(s) in use', v_count);
    END IF;
    SELECT count(*) INTO v_count FROM fleet.service_work w WHERE w.model_id = p_model_id AND NOT w.is_archived;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active service work(s)', v_count);
    END IF;
    RETURN v_reasons;
END $$;
