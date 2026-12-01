-- Fleet 0024: a drafted service order numbers its works and kit lines in a fixed order (STAGE_7_PLAN 12.1, 14.18).
-- fleet.create_service_order_draft (last defined in fleet/0021) inserted them in whatever order the planner read the
-- plan, so the same plan could give its lines different ids, and a different order on screen, depending on the table
-- statistics. The demo refresh found it: a truncated database keeps the statistics of the previous load. The body is
-- unchanged apart from the two ORDER BY clauses.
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
    WHERE pw.maintenance_plan_id = p_plan_id
    ORDER BY pw.service_work_id;

    INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required)
    SELECT v_so, k.part_id, k.quantity
    FROM fleet.maintenance_plan_part k WHERE k.maintenance_plan_id = p_plan_id
    ORDER BY k.part_id;

    RETURN v_so;
END $$;
