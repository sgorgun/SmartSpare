-- =============================================================================
-- Fleet 0025 — the planned-kit share of every completed service order line (migration PlannedKitBackfill; ADR 0034
-- amendment, STAGE_8_PLAN 12.1 and 14.3).
-- PR 8c1 sent the share only on new ServiceOrderCompleted messages; an older message reads as unknown, so the planned kits
-- of orders completed before stayed in Forecasting's statistical series. Fleet now keeps the share on the line
-- (service_order_line.qty_planned, added by the EF migration before this script runs):
--   * fleet.planned_kit_share is the rule of the C# PlannedKitShare, line for line;
--   * a trigger sets it on every line when an order is completed, whatever the path (API, T001, a direct call);
--   * fleet.backfill_planned_kit sets it on the lines of orders completed before, and the migration calls it once;
--   * the manual job fleet.planned-kit-publish sends the shares to Inventory (PlannedKitSharesStated), which records them
--     and republishes the weeks of those issues.
-- =============================================================================

-- The part of a line's open quantity (required - issued) that the plan's kit prescribes: 0 for a repair order, a part the
-- kit does not hold or nothing open; otherwise at most the kit's quantity, with the quantity already issued counted as
-- planned first. Same rule as SmartSpare.Modules.Fleet.Domain.ServiceOrders.PlannedKitShare.OfOpenQuantity.
CREATE FUNCTION fleet.planned_kit_share(p_is_planned boolean, p_required numeric, p_issued numeric, p_kit numeric) RETURNS numeric
LANGUAGE sql IMMUTABLE SET search_path = pg_catalog, pg_temp AS $$
    SELECT CASE WHEN NOT p_is_planned OR coalesce(p_kit, 0) <= 0 OR greatest(0, p_required - p_issued) = 0 THEN 0
                ELSE least(greatest(least(p_required, p_kit) - p_issued, 0), greatest(0, p_required - p_issued)) END
$$;
COMMENT ON FUNCTION fleet.planned_kit_share(boolean, numeric, numeric, numeric) IS
    'ADR 0034 amendment: the part of a service order line''s open quantity the maintenance plan''s kit prescribes; the rule of PlannedKitShare.';

-- At completion, nothing has been issued yet (Inventory issues on ServiceOrderCompleted), so the share is the planned part
-- of the whole line, as ServiceOrderCompleted carries it.
CREATE FUNCTION fleet.trg_service_order_planned_kit() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    UPDATE fleet.service_order_line l
       SET qty_planned = fleet.planned_kit_share(NEW.maintenance_plan_id IS NOT NULL, l.qty_required, l.qty_issued, k.quantity)
      FROM fleet.service_order_line x
      LEFT JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = NEW.maintenance_plan_id AND k.part_id = x.part_id
     WHERE x.id = l.id AND l.service_order_id = NEW.id;
    RETURN NULL;
END $$;
COMMENT ON FUNCTION fleet.trg_service_order_planned_kit() IS
    'ADR 0034 amendment: sets qty_planned on every line of an order when it is completed (fleet.planned_kit_share).';
REVOKE EXECUTE ON FUNCTION fleet.trg_service_order_planned_kit() FROM PUBLIC;
CREATE TRIGGER trg_service_order_planned_kit AFTER UPDATE OF status ON fleet.service_order
    FOR EACH ROW WHEN (NEW.status = 'completed' AND OLD.status IS DISTINCT FROM 'completed')
    EXECUTE FUNCTION fleet.trg_service_order_planned_kit();

-- Orders completed before this script: their kits were issued at completion, so nothing had been issued before it, and the
-- share is the same as the live path's. Owner only (the migration, a repair by the operator).
CREATE FUNCTION fleet.backfill_planned_kit() RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    UPDATE fleet.service_order_line l
       SET qty_planned = fleet.planned_kit_share(o.maintenance_plan_id IS NOT NULL, l.qty_required, 0, k.quantity)
      FROM fleet.service_order o
      JOIN fleet.service_order_line x ON x.service_order_id = o.id
      LEFT JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = o.maintenance_plan_id AND k.part_id = x.part_id
     WHERE x.id = l.id AND o.status = 'completed'
       AND l.qty_planned IS DISTINCT FROM fleet.planned_kit_share(o.maintenance_plan_id IS NOT NULL, l.qty_required, 0, k.quantity);
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION fleet.backfill_planned_kit() IS
    'ADR 0034 amendment: sets qty_planned on the lines of orders completed before PR 8c1; fleet.planned-kit-publish then sends them to Inventory.';
REVOKE EXECUTE ON FUNCTION fleet.backfill_planned_kit() FROM PUBLIC;

SELECT fleet.backfill_planned_kit();
