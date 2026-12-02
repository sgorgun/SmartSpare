-- =============================================================================
-- Inventory 0041 — routes for Forecasting's route copy (migration RoutePublication, PR 8c2b, ADR 0034 decision 1,
-- STAGE_8_PLAN 2.1).
-- Routes travel with their origin warehouse in WarehouseCatalogChanged (WarehouseSnapshot.Routes), which saves a
-- subscription. A row trigger on inventory.warehouse_route marks the origin warehouse (old and new, if a write moved it);
-- inventory.demand-publish claims the marked warehouses with inventory.claim_route_warehouses and publishes each with its
-- active routes. The first fill is inventory.warehouse-catalog-publish, which now sends the routes too.
-- =============================================================================

GRANT SELECT ON inventory.route_publication TO app_read;

-- A warehouse already marked keeps its earlier time.
CREATE FUNCTION inventory.trg_warehouse_route_publication() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    INSERT INTO inventory.route_publication AS p (warehouse_id, dirty_since)
    SELECT DISTINCT x.warehouse_id, now()
    FROM (SELECT CASE WHEN TG_OP = 'DELETE' THEN NULL ELSE NEW.from_warehouse_id END
          UNION ALL
          SELECT CASE WHEN TG_OP = 'INSERT' THEN NULL ELSE OLD.from_warehouse_id END) AS x (warehouse_id)
    WHERE x.warehouse_id IS NOT NULL
    ORDER BY 1
    ON CONFLICT (warehouse_id) DO UPDATE SET dirty_since = coalesce(p.dirty_since, EXCLUDED.dirty_since);
    RETURN NULL;
END $$;
COMMENT ON FUNCTION inventory.trg_warehouse_route_publication() IS
    'ADR 0034: marks the origin warehouse of a written route, for inventory.demand-publish.';
REVOKE EXECUTE ON FUNCTION inventory.trg_warehouse_route_publication() FROM PUBLIC;
CREATE TRIGGER trg_warehouse_route_publication AFTER INSERT OR UPDATE OR DELETE ON inventory.warehouse_route
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_warehouse_route_publication();

-- Claims every marked warehouse. The caller publishes them in the same transaction; a rollback leaves them marked.
CREATE FUNCTION inventory.claim_route_warehouses() RETURNS TABLE (warehouse_id smallint)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
#variable_conflict use_column
DECLARE
    v_user uuid := util.require_app_user();
BEGIN
    RETURN QUERY
    WITH claimed AS (
        SELECT p.warehouse_id FROM inventory.route_publication p
        WHERE p.dirty_since IS NOT NULL
        ORDER BY p.warehouse_id
        FOR UPDATE SKIP LOCKED)
    UPDATE inventory.route_publication p
       SET dirty_since = NULL, published_at = now()
      FROM claimed c
     WHERE p.warehouse_id = c.warehouse_id
    RETURNING p.warehouse_id;
END $$;
COMMENT ON FUNCTION inventory.claim_route_warehouses() IS
    'ADR 0034: claims the warehouses whose routes changed, for inventory.demand-publish.';
REVOKE EXECUTE ON FUNCTION inventory.claim_route_warehouses() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.claim_route_warehouses() TO app_write;
