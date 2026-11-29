-- =============================================================================
-- Fleet 0017 — machine models on the shared catalogue mechanism (PR 7l2a; STAGE_7_PLAN 3.5; ADR 0025).
-- Migration MachineModelsAsCatalogue adds code and the archive columns (EF), runs this script, then adds the CHECKs and
-- the unique index on code. This script:
--   * fleet.machine_model_default_code(brand, name, id) derives a code from the brand code and the model name
--     ("CLAAS" + "Lexion 8700" -> CLAAS-LEXION-8700), with the id appended when it would repeat; the backfill uses it,
--     and so does a BEFORE INSERT trigger when a SQL writer gives no code, so existing writers (the demo data, test
--     setups) keep working; the API always sends one;
--   * adds the updated_at and audit triggers and registers the table for record history;
--   * refuses writes without the catalogue permissions (util.trg_require_write_permission, #232);
--   * refuses an archived brand on a new model or a changed brand (SS500, from Fleet's brand copy; a brand missing from
--     the copy is allowed, as for hubs);
--   * fleet.machine_model_archive_reasons(id) lists what still uses a model, in the API's words; the API guard and the
--     trigger both call it (SS501): machines that are not decommissioned (service works follow in 7m).
-- =============================================================================

CREATE FUNCTION fleet.machine_model_default_code(p_brand_id smallint, p_model_name text, p_id integer) RETURNS text
LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    v_code := left(btrim(upper(regexp_replace(
                  coalesce((SELECT b.code FROM fleet.brand_snapshot b WHERE b.brand_id = p_brand_id), 'MODEL') || '-' || p_model_name,
                  '[^A-Za-z0-9]+', '-', 'g')), '-'), 20);
    IF length(v_code) < 2 OR EXISTS (SELECT 1 FROM fleet.machine_model m WHERE m.code = v_code AND m.id <> p_id) THEN
        v_code := left(v_code, 19 - length(p_id::text)) || '-' || p_id;
    END IF;
    RETURN v_code;
END $$;
COMMENT ON FUNCTION fleet.machine_model_default_code(smallint, text, integer) IS
    'A machine model code from the brand code and the model name (CLAAS-LEXION-8700), with the id appended when it would repeat; for the backfill and SQL writers that give no code.';
REVOKE EXECUTE ON FUNCTION fleet.machine_model_default_code(smallint, text, integer) FROM PUBLIC;

-- One statement per row, so each code sees the codes given before it.
DO $$
DECLARE
    r record;
BEGIN
    FOR r IN SELECT id, brand_id, model_name FROM fleet.machine_model WHERE code = '' ORDER BY id LOOP
        UPDATE fleet.machine_model SET code = fleet.machine_model_default_code(r.brand_id, r.model_name, r.id) WHERE id = r.id;
    END LOOP;
END $$;
ALTER TABLE fleet.machine_model ALTER COLUMN code DROP DEFAULT;

CREATE FUNCTION fleet.trg_machine_model_default_code() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF NEW.code IS NULL OR NEW.code = '' THEN
        NEW.code := fleet.machine_model_default_code(NEW.brand_id, NEW.model_name, NEW.id);
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_machine_model_default_code BEFORE INSERT ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_model_default_code();

CREATE TRIGGER trg_machine_model_updated_at BEFORE UPDATE ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
INSERT INTO audit.history_table (table_name) VALUES ('fleet.machine_model') ON CONFLICT DO NOTHING;

GRANT UPDATE (code, model_name, brand_id, machine_type_id, is_archived, archived_at, archived_by, updated_at) ON fleet.machine_model TO app_write;
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.MachineModel.Create', 'Fleet.MachineModel.Edit', 'Fleet.MachineModel.Archive');

-- ---------------------------------------------------------------------------
-- Archived brand (ADR 0029)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_machine_model_brand_not_archived() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.brand_id IS DISTINCT FROM OLD.brand_id THEN
        SELECT b.code INTO v_code FROM fleet.brand_snapshot b WHERE b.brand_id = NEW.brand_id AND b.is_archived;
        IF FOUND THEN
            RAISE EXCEPTION 'The brand % is archived and cannot be chosen', v_code USING ERRCODE = 'SS500';
        END IF;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_machine_model_brand_not_archived BEFORE INSERT OR UPDATE OF brand_id ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_model_brand_not_archived();
COMMENT ON TRIGGER trg_machine_model_brand_not_archived ON fleet.machine_model IS
    'A machine model cannot be created with, or moved to, a brand that Fleet''s brand copy marks archived (SS500).';

-- ---------------------------------------------------------------------------
-- Archive guard
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.machine_model_archive_reasons(p_model_id integer) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM fleet.machine m WHERE m.model_id = p_model_id AND m.status <> 'decommissioned';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s machine(s) in use', v_count);
    END IF;
    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION fleet.machine_model_archive_reasons(integer) IS
    'What still uses a machine model, in the API''s words; empty when it may be archived. Used by the API guard and trg_machine_model_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION fleet.machine_model_archive_reasons(integer) TO app_read;

CREATE FUNCTION fleet.trg_machine_model_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := fleet.machine_model_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Machine model % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_model_catalogue_guard() IS
    'Machine models: archiving is refused while fleet.machine_model_archive_reasons lists anything (SS501 with every reason).';
CREATE TRIGGER trg_machine_model_catalogue_guard BEFORE UPDATE OF is_archived ON fleet.machine_model
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_model_catalogue_guard();
