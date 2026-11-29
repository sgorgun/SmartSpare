-- =============================================================================
-- Fleet 0018 — machines on the shared catalogue mechanism (PR 7l2b; STAGE_7_PLAN 3.5; ADR 0025 amendment of
-- 29 November 2026).
-- Migration MachinesAsCatalogue adds name, fleet_label and the archive columns (EF), runs this script, then adds the
-- CHECKs (archived = decommissioned) and the indexes. This script:
--   * the name is the model and the year ("Lexion 8700 (2022)"): backfilled, then set by a trigger on every insert and
--     every change of model, year or name, and refreshed when a model is renamed; no client sets it;
--   * archived = decommissioned: the backfill archives decommissioned machines, and a trigger sets the status
--     'decommissioned' on archive and 'active' on restore in the same write; ck_machine_archived_decommissioned keeps them
--     together;
--   * an inactive machine behaves as an active one (product owner, 29 November 2026): it takes readings, so the reading
--     trigger refuses only a decommissioned machine (SS102); fn_maintenance_due, so drafting, and the card view cover it;
--   * machines that are not decommissioned keep a customer from being archived (customer_archive_reasons, replaced);
--   * fleet.machine_archive_reasons(id) lists what still uses a machine, in the API's words; the API guard and the trigger
--     both call it (SS501): open service orders;
--   * refuses an archived model or customer on a new machine or a changed reference (SS500; the archived home hub is
--     refused since 7j1 by trg_machine_home_hub_not_archived);
--   * refuses writes without the catalogue permissions (util.trg_require_write_permission, #232); readings change the
--     odometer through fleet.log_engine_hours, which runs as the table owner; no application role may update vin or name.
-- =============================================================================

UPDATE fleet.machine m SET name = mm.model_name || ' (' || m.manufacture_year || ')' FROM fleet.machine_model mm WHERE mm.id = m.model_id;
ALTER TABLE fleet.machine ALTER COLUMN name DROP DEFAULT;
UPDATE fleet.machine SET is_archived = true, archived_at = updated_at WHERE status = 'decommissioned';

INSERT INTO audit.history_table (table_name) VALUES ('fleet.machine') ON CONFLICT DO NOTHING;
REVOKE UPDATE ON fleet.machine FROM app_write;
GRANT UPDATE (model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, status, commissioned_on, fleet_label,
              is_archived, archived_at, archived_by, updated_at) ON fleet.machine TO app_write;
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.machine
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.Machine.Create', 'Fleet.Machine.Edit', 'Fleet.Machine.Archive');

-- ---------------------------------------------------------------------------
-- The name: model and year
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_machine_name() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    NEW.name := (SELECT mm.model_name FROM fleet.machine_model mm WHERE mm.id = NEW.model_id) || ' (' || NEW.manufacture_year || ')';
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_name() IS 'A machine''s name is its model and year, e.g. Lexion 8700 (2022); no client sets it.';
CREATE TRIGGER trg_machine_name BEFORE INSERT OR UPDATE OF model_id, manufacture_year, name ON fleet.machine
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_name();

CREATE FUNCTION fleet.trg_machine_model_renamed() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    UPDATE fleet.machine m SET name = NEW.model_name || ' (' || m.manufacture_year || ')' WHERE m.model_id = NEW.id;
    RETURN NULL;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_model_renamed() IS 'A renamed machine model renames its machines (model and year); runs as the table owner.';
CREATE TRIGGER trg_machine_model_renamed AFTER UPDATE OF model_name ON fleet.machine_model
    FOR EACH ROW WHEN (NEW.model_name IS DISTINCT FROM OLD.model_name) EXECUTE FUNCTION fleet.trg_machine_model_renamed();

-- ---------------------------------------------------------------------------
-- Archived = decommissioned
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_machine_archive_status() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        NEW.status := 'decommissioned';
    ELSIF OLD.is_archived AND NOT NEW.is_archived THEN
        NEW.status := 'active';   -- restore makes it active; inactive is set by the user
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_archive_status() IS
    'Machines: archiving decommissions (status decommissioned), restoring makes active, in the same write (ADR 0025 amendment).';
CREATE TRIGGER trg_machine_archive_status BEFORE UPDATE OF is_archived ON fleet.machine
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_archive_status();

-- ---------------------------------------------------------------------------
-- Archive guard
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.machine_archive_reasons(p_machine_id bigint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM fleet.service_order so
     WHERE so.machine_id = p_machine_id AND so.status IN ('draft', 'parts_reserved', 'in_progress');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open service order(s)', v_count);
    END IF;
    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION fleet.machine_archive_reasons(bigint) IS
    'What still uses a machine, in the API''s words; empty when it may be decommissioned. Used by the API guard and trg_machine_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION fleet.machine_archive_reasons(bigint) TO app_read;

CREATE FUNCTION fleet.trg_machine_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := fleet.machine_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Machine % cannot be decommissioned: %', NEW.vin, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_catalogue_guard() IS
    'Machines: decommissioning (archiving) is refused while fleet.machine_archive_reasons lists anything (SS501 with every reason).';
CREATE TRIGGER trg_machine_catalogue_guard BEFORE UPDATE OF is_archived ON fleet.machine
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_catalogue_guard();

-- ---------------------------------------------------------------------------
-- Archived model or customer (SS500)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_machine_references_not_archived() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.model_id IS DISTINCT FROM OLD.model_id THEN
        SELECT code INTO v_code FROM fleet.machine_model WHERE id = NEW.model_id AND is_archived;
        IF FOUND THEN
            RAISE EXCEPTION 'The machine model % is archived and cannot be chosen', v_code USING ERRCODE = 'SS500';
        END IF;
    END IF;
    IF TG_OP = 'INSERT' OR NEW.customer_id IS DISTINCT FROM OLD.customer_id THEN
        SELECT customer_code INTO v_code FROM fleet.customer WHERE id = NEW.customer_id AND is_archived;
        IF FOUND THEN
            RAISE EXCEPTION 'The customer % is archived and cannot be chosen', v_code USING ERRCODE = 'SS500';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_machine_references_not_archived() IS
    'Machines: an archived model or customer cannot be chosen for a new machine or a changed reference (SS500).';
CREATE TRIGGER trg_machine_references_not_archived BEFORE INSERT OR UPDATE OF model_id, customer_id ON fleet.machine
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_machine_references_not_archived();

-- ---------------------------------------------------------------------------
-- An inactive machine behaves as an active one (product owner, 29 November 2026)
-- ---------------------------------------------------------------------------
-- Otherwise unchanged from fleet/0001: only a decommissioned machine refuses a reading.
CREATE OR REPLACE FUNCTION fleet.trg_engine_hours_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_status     fleet.machine_status;
    v_last       fleet.engine_hours_reading;
    v_elapsed_h  numeric;
BEGIN
    -- Lock the machine: concurrent readings of one machine are serialised.
    SELECT status INTO v_status FROM fleet.machine WHERE id = NEW.machine_id FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Machine % not found', NEW.machine_id USING ERRCODE = 'foreign_key_violation';
    END IF;
    IF v_status = 'decommissioned' THEN
        RAISE EXCEPTION 'Machine % is decommissioned', NEW.machine_id USING ERRCODE = 'SS102';
    END IF;

    SELECT * INTO v_last FROM fleet.engine_hours_reading
    WHERE machine_id = NEW.machine_id ORDER BY read_at DESC LIMIT 1;

    IF FOUND THEN
        IF NEW.read_at <= v_last.read_at THEN
            RAISE EXCEPTION 'Reading time % is not after the last reading (%)', NEW.read_at, v_last.read_at USING ERRCODE = 'SS103';
        END IF;
        IF NEW.reading_hours < v_last.reading_hours THEN
            RAISE EXCEPTION 'Entered hours (%h) cannot be less than previous recorded reading (%h)',
                  NEW.reading_hours, v_last.reading_hours USING ERRCODE = 'SS100';
        END IF;
        -- An engine cannot run more hours than wall-clock time has passed (<= 24 h per day).
        v_elapsed_h := extract(epoch FROM (NEW.read_at - v_last.read_at)) / 3600.0;
        IF NEW.reading_hours - v_last.reading_hours > v_elapsed_h THEN
            RAISE EXCEPTION 'Implausible reading: +%h engine hours within %h elapsed time',
                  NEW.reading_hours - v_last.reading_hours, round(v_elapsed_h, 1) USING ERRCODE = 'SS101';
        END IF;
    END IF;
    RETURN NEW;
END $$;

-- Otherwise unchanged from fleet/0001: every machine in service, active or inactive.
CREATE OR REPLACE FUNCTION fleet.fn_maintenance_due(p_machine_id bigint, p_horizon_hours numeric DEFAULT 50)
RETURNS TABLE (maintenance_plan_id integer, plan_name varchar, interval_hours integer,
               effective_interval numeric, due_engine_hours numeric, current_engine_hours numeric,
               remaining_hours numeric, is_overdue boolean)
LANGUAGE sql STABLE AS $$
    WITH m AS (
        SELECT m.id, m.model_id, m.current_engine_hours, oc.interval_factor,
               (SELECT r.reading_hours FROM fleet.engine_hours_reading r
                WHERE r.machine_id = m.id ORDER BY r.read_at LIMIT 1) AS first_reading
        FROM fleet.machine m
        JOIN ref.operating_condition oc ON oc.id = m.operating_condition_id
        WHERE m.id = p_machine_id AND m.status <> 'decommissioned'
    ), p AS (
        SELECT mp.id, mp.name, mp.interval_hours,
               round(mp.interval_hours * m.interval_factor, 1) AS eff,   -- F5: condition shortens interval
               m.current_engine_hours,
               coalesce(
                   (SELECT max(so.due_engine_hours) FROM fleet.service_order so
                    WHERE so.machine_id = m.id AND so.maintenance_plan_id = mp.id AND so.status <> 'cancelled'),
                   -- thresholds before the first known reading are unknown history: not drafted
                   floor(coalesce(m.first_reading, 0) / round(mp.interval_hours * m.interval_factor, 1))
                       * round(mp.interval_hours * m.interval_factor, 1)) AS last_due
        FROM m JOIN fleet.maintenance_plan mp ON mp.model_id = m.model_id AND mp.is_active
    )
    SELECT p.id, p.name, p.interval_hours, p.eff, d.due, p.current_engine_hours,
           d.due - p.current_engine_hours, p.current_engine_hours >= d.due
    FROM p
    -- next threshold after the last one served; if several were skipped, only the latest crossed one
    CROSS JOIN LATERAL (SELECT greatest((floor(p.last_due / p.eff) + 1) * p.eff,
                                        floor(p.current_engine_hours / p.eff) * p.eff) AS due) d
    WHERE d.due > 0 AND d.due - p.current_engine_hours <= p_horizon_hours
    ORDER BY d.due - p.current_engine_hours, p.interval_hours DESC
$$;

-- Otherwise unchanged from fleet/0011: every machine in service, and its status at the end.
CREATE OR REPLACE VIEW fleet.v_machine_maintenance_status AS
SELECT m.id                      AS machine_id,
       m.vin,
       b.name                    AS brand_name,
       mm.model_name,
       mt.code                   AS machine_type_code,
       c.customer_code,
       m.home_warehouse_id,
       oc.code                   AS operating_condition_code,
       m.current_engine_hours,
       m.engine_hours_read_at,
       nd.plan_name              AS next_service,
       nd.due_engine_hours       AS next_service_due_hours,
       nd.remaining_hours        AS next_service_remaining_hours,
       coalesce(nd.is_overdue, false) AS is_overdue,
       (SELECT count(*) FROM fleet.service_order so
        WHERE so.machine_id = m.id AND so.status IN ('draft', 'parts_reserved', 'in_progress')) AS open_service_orders,
       m.status                  AS machine_status
FROM fleet.machine m
JOIN fleet.machine_model mm      ON mm.id = m.model_id
LEFT JOIN fleet.brand_snapshot b  ON b.brand_id = mm.brand_id
JOIN ref.machine_type mt         ON mt.id = mm.machine_type_id
JOIN fleet.customer c            ON c.id = m.customer_id
JOIN ref.operating_condition oc  ON oc.id = m.operating_condition_id
LEFT JOIN LATERAL (SELECT * FROM fleet.fn_maintenance_due(m.id, 1000000) LIMIT 1) nd ON true
WHERE m.status <> 'decommissioned';

-- Otherwise unchanged from fleet/0016: an inactive machine keeps its customer too.
CREATE OR REPLACE FUNCTION fleet.customer_archive_reasons(p_customer_id bigint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM fleet.machine m WHERE m.customer_id = p_customer_id AND m.status <> 'decommissioned';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s machine(s) in service', v_count);
    END IF;
    RETURN v_reasons;
END $$;
