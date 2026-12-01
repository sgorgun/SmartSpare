-- =============================================================================
-- Inventory 0039 — weekly demand for Forecasting's copy (migration DemandWeekPublication, PR 8c1, ADR 0034 decision 1
-- and its amendment, STAGE_8_PLAN 2.1 and 14.2).
-- The demand of each hub x ISO week (Europe/Vilnius, as mart.mv_weekly_demand) reaches Forecasting as DemandWeekChanged,
-- the week's full state with a revision. Triggers mark a week dirty when it changes; inventory.demand-publish claims the
-- dirty weeks with inventory.claim_demand_weeks (next revision) and reads each with inventory.demand_week_lines.
-- Per part and week the state splits the demand three ways:
--   sale_qty        every demand movement other than ISSUE_SERVICE (ISSUE_SALE, HISTORICAL_DEMAND);
--   planned_kit_qty the part of an ISSUE_SERVICE that the maintenance plan's kit prescribes (inventory.service_line_plan);
--   repair_qty      the rest of ISSUE_SERVICE: repair orders and parts added beyond the kit.
-- Forecasting's statistical series is sale + repair; planned kits come from the maintenance projection instead, so nothing
-- is counted twice. Flagged exceptional demand (US08) is left out, as in the mart.
-- =============================================================================

GRANT SELECT ON inventory.demand_week_publication, inventory.service_line_plan TO app_read;

-- The Monday of a movement's ISO week in Europe/Vilnius.
CREATE FUNCTION inventory.demand_week_of(p_occurred_at timestamptz) RETURNS date
LANGUAGE sql STABLE SET search_path = pg_catalog, pg_temp AS $$
    SELECT (date_trunc('week', p_occurred_at AT TIME ZONE 'Europe/Vilnius'))::date
$$;
COMMENT ON FUNCTION inventory.demand_week_of(timestamptz) IS
    'ADR 0034: the Monday of the ISO week (Europe/Vilnius) a demand movement belongs to, as mart.mv_weekly_demand counts it.';

-- Marks weeks dirty; a week already dirty keeps its earlier time (the publisher takes the oldest first).
CREATE FUNCTION inventory.mark_demand_weeks_dirty(p_warehouse_ids smallint[], p_weeks date[]) RETURNS void
LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    INSERT INTO inventory.demand_week_publication AS p (warehouse_id, week_start, dirty_since)
    SELECT DISTINCT x.warehouse_id, x.week_start, now()
    FROM unnest(p_warehouse_ids, p_weeks) AS x (warehouse_id, week_start)
    ORDER BY 1, 2
    ON CONFLICT (warehouse_id, week_start) DO UPDATE SET dirty_since = coalesce(p.dirty_since, EXCLUDED.dirty_since)
$$;
COMMENT ON FUNCTION inventory.mark_demand_weeks_dirty(smallint[], date[]) IS
    'ADR 0034: marks hub x weeks as changed, for inventory.demand-publish; called by the demand triggers only.';
REVOKE EXECUTE ON FUNCTION inventory.mark_demand_weeks_dirty(smallint[], date[]) FROM PUBLIC;

-- New demand movements: one statement-level trigger with the inserted rows, so an import of 100,000 rows costs one insert
-- of its distinct weeks, not one per row.
CREATE FUNCTION inventory.trg_stock_movement_demand_week() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_warehouses smallint[];
    v_weeks      date[];
BEGIN
    SELECT array_agg(w.warehouse_id ORDER BY w.warehouse_id, w.week_start), array_agg(w.week_start ORDER BY w.warehouse_id, w.week_start)
      INTO v_warehouses, v_weeks
    FROM (SELECT DISTINCT n.warehouse_id, inventory.demand_week_of(n.occurred_at) AS week_start
          FROM new_movements n
          JOIN ref.movement_type t ON t.code = n.movement_type_code AND t.is_demand) w;
    IF v_warehouses IS NOT NULL THEN
        PERFORM inventory.mark_demand_weeks_dirty(v_warehouses, v_weeks);
    END IF;
    RETURN NULL;
END $$;
CREATE TRIGGER trg_stock_movement_demand_week AFTER INSERT ON inventory.stock_movement
    REFERENCING NEW TABLE AS new_movements
    FOR EACH STATEMENT EXECUTE FUNCTION inventory.trg_stock_movement_demand_week();

-- Flagging or unflagging exceptional demand (US08) changes the week the movement belongs to.
CREATE FUNCTION inventory.trg_demand_exception_demand_week() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_row inventory.demand_exception;
BEGIN
    v_row := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
    PERFORM inventory.mark_demand_weeks_dirty(ARRAY[m.warehouse_id], ARRAY[inventory.demand_week_of(m.occurred_at)])
    FROM inventory.stock_movement m
    WHERE m.id = v_row.movement_id AND m.occurred_at = v_row.movement_occurred_at;
    RETURN NULL;
END $$;
CREATE TRIGGER trg_demand_exception_demand_week AFTER INSERT OR DELETE ON inventory.demand_exception
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_demand_exception_demand_week();

-- A planned-kit share recorded after its line was issued (not the normal order, but possible) changes that week too.
CREATE FUNCTION inventory.trg_service_line_plan_demand_week() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    PERFORM inventory.mark_demand_weeks_dirty(ARRAY[m.warehouse_id], ARRAY[inventory.demand_week_of(m.occurred_at)])
    FROM inventory.stock_movement m
    WHERE m.service_order_line_id = NEW.service_order_line_id AND m.movement_type_code = 'ISSUE_SERVICE';
    RETURN NULL;
END $$;
CREATE TRIGGER trg_service_line_plan_demand_week AFTER INSERT OR UPDATE ON inventory.service_line_plan
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_service_line_plan_demand_week();

-- Records the planned-kit share of a completed order's lines (from ServiceOrderCompleted), before its kit is issued.
-- Session user required (SS301), no role check: it runs in the consumer as the engineer who completed the order (ADR 0024).
CREATE FUNCTION inventory.record_planned_kit(p_line_ids bigint[], p_planned_qty numeric[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_app_user();
    v_rows integer;
BEGIN
    IF cardinality(p_line_ids) IS DISTINCT FROM cardinality(p_planned_qty) THEN
        RAISE EXCEPTION 'Planned-kit arrays differ in length' USING ERRCODE = 'invalid_parameter_value';
    END IF;
    INSERT INTO inventory.service_line_plan AS s (service_order_line_id, planned_qty)
    SELECT x.line_id, x.planned_qty
    FROM unnest(p_line_ids, p_planned_qty) AS x (line_id, planned_qty)
    ORDER BY x.line_id
    ON CONFLICT (service_order_line_id) DO UPDATE SET planned_qty = EXCLUDED.planned_qty, recorded_at = now()
     WHERE s.planned_qty IS DISTINCT FROM EXCLUDED.planned_qty;
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION inventory.record_planned_kit(bigint[], numeric[]) IS
    'ADR 0034 amendment: records the part of each service order line the plan''s kit prescribes; the only write path of inventory.service_line_plan.';
REVOKE EXECUTE ON FUNCTION inventory.record_planned_kit(bigint[], numeric[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.record_planned_kit(bigint[], numeric[]) TO app_write;

-- Claims up to p_limit dirty weeks, oldest first, and gives each its next revision. The caller publishes them in the same
-- transaction; a rollback leaves them dirty. A demand insert that races the claim waits for the row lock and marks the
-- week dirty again after the claim commits, so no change is lost.
CREATE FUNCTION inventory.claim_demand_weeks(p_limit integer)
RETURNS TABLE (warehouse_id smallint, week_start date, revision bigint)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
#variable_conflict use_column
DECLARE
    v_user uuid := util.require_app_user();
BEGIN
    RETURN QUERY
    WITH claimed AS (
        SELECT p.warehouse_id, p.week_start
        FROM inventory.demand_week_publication p
        WHERE p.dirty_since IS NOT NULL
        ORDER BY p.dirty_since, p.warehouse_id, p.week_start
        LIMIT p_limit
        FOR UPDATE SKIP LOCKED)
    UPDATE inventory.demand_week_publication p
       SET revision = p.revision + 1, dirty_since = NULL, published_at = now()
      FROM claimed c
     WHERE p.warehouse_id = c.warehouse_id AND p.week_start = c.week_start
    RETURNING p.warehouse_id, p.week_start, p.revision;
END $$;
COMMENT ON FUNCTION inventory.claim_demand_weeks(integer) IS
    'ADR 0034: claims dirty hub x weeks for inventory.demand-publish, oldest first, each with its next revision.';
REVOKE EXECUTE ON FUNCTION inventory.claim_demand_weeks(integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.claim_demand_weeks(integer) TO app_write;

-- The full demand state of one hub x week, per part, split into sale, repair and planned kit; exceptional demand left out.
-- A week without demand returns no rows (the event then clears the week in the copy).
CREATE FUNCTION inventory.demand_week_lines(p_warehouse_id smallint, p_week_start date)
RETURNS TABLE (part_id bigint, sale_qty numeric, repair_qty numeric, planned_kit_qty numeric)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT m.part_id,
           coalesce(sum(m.quantity) FILTER (WHERE m.movement_type_code <> 'ISSUE_SERVICE'), 0),
           coalesce(sum(m.quantity - least(m.quantity, coalesce(s.planned_qty, 0))) FILTER (WHERE m.movement_type_code = 'ISSUE_SERVICE'), 0),
           coalesce(sum(least(m.quantity, coalesce(s.planned_qty, 0))) FILTER (WHERE m.movement_type_code = 'ISSUE_SERVICE'), 0)
    FROM inventory.stock_movement m
    JOIN ref.movement_type t ON t.code = m.movement_type_code AND t.is_demand
    LEFT JOIN inventory.service_line_plan s ON s.service_order_line_id = m.service_order_line_id
    WHERE m.warehouse_id = p_warehouse_id
      AND m.occurred_at >= (p_week_start::timestamp AT TIME ZONE 'Europe/Vilnius')
      AND m.occurred_at <  ((p_week_start + 7)::timestamp AT TIME ZONE 'Europe/Vilnius')
      AND NOT EXISTS (SELECT 1 FROM inventory.demand_exception e
                      WHERE e.movement_id = m.id AND e.movement_occurred_at = m.occurred_at)
    GROUP BY m.part_id
    ORDER BY m.part_id
$$;
COMMENT ON FUNCTION inventory.demand_week_lines(smallint, date) IS
    'ADR 0034: one hub x week of demand per part, split into sale, repair and planned kit (exceptional demand left out); the state DemandWeekChanged carries.';
REVOKE EXECUTE ON FUNCTION inventory.demand_week_lines(smallint, date) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.demand_week_lines(smallint, date) TO app_read, app_write;

-- Every week that already has demand is published once: the initial fill of Forecasting's copy on an existing database.
INSERT INTO inventory.demand_week_publication (warehouse_id, week_start, dirty_since)
SELECT DISTINCT m.warehouse_id, inventory.demand_week_of(m.occurred_at), now()
FROM inventory.stock_movement m
JOIN ref.movement_type t ON t.code = m.movement_type_code AND t.is_demand
ORDER BY 1, 2;
