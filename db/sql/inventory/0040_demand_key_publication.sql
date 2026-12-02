-- =============================================================================
-- Inventory 0040 — the catalogue's demand keys for Forecasting's copy (migration DemandKeyPublication, PR 8c2a, ADR 0034
-- decision 1, STAGE_8_PLAN 1 and 2.1, MODULE_MAPPING X21).
-- catalog.v_part_demand_key maps every part to its series (end of the supersession chain, then the interchangeability
-- group; ADR 0027 decision 5). Forecasting copies its non-trivial rows (a part without a row maps to itself) from
-- PartDemandKeysChanged, the whole set with a revision. A statement trigger on catalog.part_analogue, the only input of the
-- key besides the parts themselves, marks the set dirty; inventory.demand-publish claims it with
-- inventory.claim_demand_keys (next revision) and reads it with inventory.demand_keys. A new part maps to itself, so no
-- part write changes the set.
-- =============================================================================

GRANT SELECT ON inventory.demand_key_publication TO app_read;

-- Marked dirty by every analogue write: one row, so a CSV import of many links marks it once. Upserted, so the row exists
-- again after the demo refresh truncates the table.
CREATE FUNCTION inventory.trg_part_analogue_demand_keys() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    INSERT INTO inventory.demand_key_publication AS p (id, dirty_since) VALUES (1, now())
    ON CONFLICT (id) DO UPDATE SET dirty_since = coalesce(p.dirty_since, EXCLUDED.dirty_since);
    RETURN NULL;
END $$;
COMMENT ON FUNCTION inventory.trg_part_analogue_demand_keys() IS
    'ADR 0034: marks the demand keys changed after an analogue write, for inventory.demand-publish.';
REVOKE EXECUTE ON FUNCTION inventory.trg_part_analogue_demand_keys() FROM PUBLIC;
CREATE TRIGGER trg_part_analogue_demand_keys AFTER INSERT OR UPDATE OR DELETE ON catalog.part_analogue
    FOR EACH STATEMENT EXECUTE FUNCTION inventory.trg_part_analogue_demand_keys();

-- Claims the set if it is dirty and gives it its next revision; NULL when nothing changed. The caller publishes it in the
-- same transaction; a rollback leaves it dirty. An analogue write that races the claim waits for the row lock and marks it
-- dirty again after the claim commits, so no change is lost.
CREATE FUNCTION inventory.claim_demand_keys() RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user     uuid := util.require_app_user();
    v_revision bigint;
BEGIN
    UPDATE inventory.demand_key_publication
       SET revision = revision + 1, dirty_since = NULL, published_at = now()
     WHERE id = 1 AND dirty_since IS NOT NULL
    RETURNING revision INTO v_revision;
    RETURN v_revision;
END $$;
COMMENT ON FUNCTION inventory.claim_demand_keys() IS
    'ADR 0034: claims the changed demand keys for inventory.demand-publish with their next revision; NULL if unchanged.';
REVOKE EXECUTE ON FUNCTION inventory.claim_demand_keys() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.claim_demand_keys() TO app_write;

-- The non-trivial demand keys (Q1b of STAGE_8_PLAN section 1), the state PartDemandKeysChanged carries.
CREATE FUNCTION inventory.demand_keys()
RETURNS TABLE (part_id bigint, current_part_id bigint, group_id bigint, factor numeric)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT k.part_id, k.current_part_id, k.group_id, k.factor
    FROM catalog.v_part_demand_key k
    WHERE k.current_part_id <> k.part_id OR k.group_id <> k.part_id OR k.factor <> 1
    ORDER BY k.part_id
$$;
COMMENT ON FUNCTION inventory.demand_keys() IS
    'ADR 0034: the non-trivial rows of catalog.v_part_demand_key (a part without a row maps to itself); the state PartDemandKeysChanged carries.';
REVOKE EXECUTE ON FUNCTION inventory.demand_keys() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.demand_keys() TO app_read, app_write;

-- Dirty from the start where links exist: the first run of inventory.demand-publish fills Forecasting's copy on an existing
-- database. An empty database gets its row from the first analogue write (the seed snapshot stays unchanged).
INSERT INTO inventory.demand_key_publication (id, dirty_since)
SELECT 1, now() WHERE EXISTS (SELECT 1 FROM catalog.part_analogue);
