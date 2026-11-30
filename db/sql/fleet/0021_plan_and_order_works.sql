-- =============================================================================
-- Fleet 0021 — maintenance plans and service orders carry service works (PR 7m2; STAGE_7_PLAN 4.3; ADR 0025 amendment).
-- Migration PlanAndOrderWorks adds fleet.service_work.norm_hours_review, fleet.maintenance_plan_work and
-- fleet.service_order_work and drops the FK from kits to the part copy (EF), then runs this script:
--   * fleet.plan_service_work(plan) finds or creates the plan's own service work (code PLAN-<id>, named after the plan,
--     for the plan's model). Norm hours: the values the demo data uses for its two plan kinds; any other plan gets a
--     placeholder and the "norm hours need review" mark, which the next save of the work clears (product owner,
--     30 November 2026);
--   * every plan's kit moves into its work, then the table fleet.maintenance_plan_part is replaced by a view with the same
--     name and columns that sums the kits of the plan's works; an INSTEAD OF INSERT trigger keeps SQL writers (the demo
--     data, test setups) working by adding the row to the plan's own work;
--   * existing orders of a plan get the plan's works; fleet.create_service_order_draft writes them for every new draft,
--     with the norm hours of that moment, and the kit lines from the view as before;
--   * a work that active plans use cannot be archived (fleet.service_work_archive_reasons);
--   * the active-part check of kits exempts the table owner, as the permission check does: migrations and the demo data
--     carry existing kits as they are, the API is checked.
-- =============================================================================

-- Saving a work clears its review mark, so the API writes the new column (column grants, as fleet/0020).
GRANT UPDATE (norm_hours_review) ON fleet.service_work TO app_write;

CREATE FUNCTION fleet.plan_service_work(p_plan_id integer) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_work integer;
    v_plan record;
BEGIN
    SELECT w.id INTO v_work
    FROM fleet.maintenance_plan_work pw JOIN fleet.service_work w ON w.id = pw.service_work_id
    WHERE pw.maintenance_plan_id = p_plan_id AND w.code = 'PLAN-' || p_plan_id;
    IF FOUND THEN
        RETURN v_work;
    END IF;

    SELECT p.id, p.name, p.model_id, m.is_archived AS model_archived INTO v_plan
    FROM fleet.maintenance_plan p JOIN fleet.machine_model m ON m.id = p.model_id WHERE p.id = p_plan_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Maintenance plan % does not exist', p_plan_id USING ERRCODE = 'SS404';
    END IF;

    INSERT INTO fleet.service_work (code, name, norm_hours, norm_hours_review, model_id)
    VALUES ('PLAN-' || p_plan_id, left(v_plan.name, 120),
            CASE v_plan.name WHEN 'Engine service' THEN 2.50 WHEN 'Transmission & hydraulic service' THEN 4.00 ELSE 1.00 END,
            v_plan.name NOT IN ('Engine service', 'Transmission & hydraulic service'),
            CASE WHEN v_plan.model_archived THEN NULL ELSE v_plan.model_id END)
    RETURNING id INTO v_work;
    INSERT INTO fleet.maintenance_plan_work (maintenance_plan_id, service_work_id) VALUES (p_plan_id, v_work);
    RETURN v_work;
END $$;
COMMENT ON FUNCTION fleet.plan_service_work(integer) IS
    'The plan''s own service work (code PLAN-<id>), created on first use: norm hours of the two known plan kinds, otherwise a placeholder marked for review (ADR 0025 amendment, PR 7m2).';
REVOKE EXECUTE ON FUNCTION fleet.plan_service_work(integer) FROM PUBLIC;

-- Kits keep parts that became inactive; only writers that are not the table owner are checked (as the permission trigger,
-- util.trg_require_write_permission). SECURITY INVOKER now, so current_user is the writer: the API login is checked, the
-- migrations, the demo data and the plan kit view's SECURITY DEFINER trigger run as the owner.
CREATE OR REPLACE FUNCTION fleet.trg_service_work_part_active() RETURNS trigger
LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_number text;
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;   -- migrations, the demo data and the plan kit view carry existing kits as they are
    END IF;
    IF TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id THEN
        SELECT s.oem_part_number INTO v_number FROM fleet.part_snapshot s WHERE s.part_id = NEW.part_id AND NOT s.is_active;
        IF FOUND THEN
            RAISE EXCEPTION 'The part % is not active and cannot join a standard kit', v_number USING ERRCODE = 'SS500';
        END IF;
    END IF;
    RETURN NEW;
END $$;

-- ---------------------------------------------------------------------------
-- Every plan's kit becomes its own service work (4.3 item 2)
-- ---------------------------------------------------------------------------
DO $$
DECLARE
    r record;
BEGIN
    FOR r IN SELECT id FROM fleet.maintenance_plan ORDER BY id LOOP
        INSERT INTO fleet.service_work_part (service_work_id, part_id, quantity)
        SELECT fleet.plan_service_work(r.id), k.part_id, k.quantity
        FROM fleet.maintenance_plan_part k WHERE k.maintenance_plan_id = r.id;
        PERFORM fleet.plan_service_work(r.id);   -- a plan without a kit still gets its work and norm hours
    END LOOP;
END $$;

DROP TABLE fleet.maintenance_plan_part;

CREATE VIEW fleet.maintenance_plan_part AS
SELECT pw.maintenance_plan_id, k.part_id, sum(k.quantity)::numeric(12,3) AS quantity
FROM fleet.maintenance_plan_work pw
JOIN fleet.service_work_part k ON k.service_work_id = pw.service_work_id
GROUP BY pw.maintenance_plan_id, k.part_id;
COMMENT ON VIEW fleet.maintenance_plan_part IS
    'Service kit of a maintenance plan: the sum of the standard kits of its service works (a table until PR 7m2; same name and columns).';
GRANT SELECT ON fleet.maintenance_plan_part TO app_read;

CREATE FUNCTION fleet.trg_maintenance_plan_part_insert() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    INSERT INTO fleet.service_work_part (service_work_id, part_id, quantity)
    VALUES (fleet.plan_service_work(NEW.maintenance_plan_id), NEW.part_id, NEW.quantity);
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_maintenance_plan_part_insert() IS
    'SQL writers that insert into the plan kit view (the demo data, test setups) add the row to the plan''s own service work.';
REVOKE EXECUTE ON FUNCTION fleet.trg_maintenance_plan_part_insert() FROM PUBLIC;
CREATE TRIGGER trg_maintenance_plan_part_insert INSTEAD OF INSERT ON fleet.maintenance_plan_part
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_maintenance_plan_part_insert();

-- ---------------------------------------------------------------------------
-- Orders carry their works (4.3 item 3)
-- ---------------------------------------------------------------------------
INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
SELECT so.id, pw.service_work_id, w.norm_hours
FROM fleet.service_order so
JOIN fleet.maintenance_plan_work pw ON pw.maintenance_plan_id = so.maintenance_plan_id
JOIN fleet.service_work w ON w.id = pw.service_work_id;

-- fleet.create_service_order_draft, as last defined in fleet/0010_require_permission.sql, also writes the plan's works.
CREATE OR REPLACE FUNCTION fleet.create_service_order_draft(p_machine_id bigint, p_plan_id integer, p_due_engine_hours numeric)
RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user    uuid := util.require_permission('Fleet.ServiceOrder.Create');
    v_wh      smallint;
    v_hours   numeric;
    v_so      bigint;
BEGIN
    SELECT home_warehouse_id, current_engine_hours INTO v_wh, v_hours
    FROM fleet.machine WHERE id = p_machine_id;

    INSERT INTO fleet.service_order (machine_id, maintenance_plan_id, warehouse_id, due_engine_hours, trigger_engine_hours, created_by)
    VALUES (p_machine_id, p_plan_id, v_wh, p_due_engine_hours, v_hours, v_user)
    RETURNING id INTO v_so;

    INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
    SELECT v_so, pw.service_work_id, w.norm_hours
    FROM fleet.maintenance_plan_work pw JOIN fleet.service_work w ON w.id = pw.service_work_id
    WHERE pw.maintenance_plan_id = p_plan_id;

    INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required)
    SELECT v_so, k.part_id, k.quantity
    FROM fleet.maintenance_plan_part k WHERE k.maintenance_plan_id = p_plan_id;

    RETURN v_so;
END $$;

-- ---------------------------------------------------------------------------
-- A work that active plans use is not archived (STAGE_7_PLAN 3.5)
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fleet.service_work_archive_reasons(p_service_work_id integer) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count
    FROM fleet.maintenance_plan_work pw JOIN fleet.maintenance_plan p ON p.id = pw.maintenance_plan_id
    WHERE pw.service_work_id = p_service_work_id AND p.is_active;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active maintenance plan(s)', v_count);
    END IF;
    RETURN v_reasons;
END $$;
