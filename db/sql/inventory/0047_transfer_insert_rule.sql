-- =============================================================================
-- Inventory 0047 — a new transfer starts as proposed, by a holder of Inventory.Transfer.Create (migration
-- TransferInsertRule, STAGE_9_PLAN 8 R5).
-- POST /api/v1/inventory/transfers requires Inventory.Transfer.Create and creates a proposed order; approval, dispatch and
-- receipt go through their SECURITY DEFINER functions, which check their permissions. But app_write may INSERT into
-- inventory.transfer_order directly, and the status guard fires only on UPDATE: a session without any permission could
-- insert an order already approved (probe of 8 December 2026), which a keeper could then dispatch. The row trigger below is
-- the twin: a direct insert needs Inventory.Transfer.Create (SS301) and must be a proposal (proposed, no approval,
-- dispatch, receipt or cancellation). The table owner (the functions, a recommendation's fulfil_transfer_request,
-- migrations, T001) is exempt.
-- =============================================================================

CREATE FUNCTION inventory.trg_transfer_order_insert_rule() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    PERFORM util.require_permission('Inventory.Transfer.Create');
    IF NEW.status <> 'proposed' OR NEW.approved_by IS NOT NULL OR NEW.approved_at IS NOT NULL OR NEW.dispatched_by IS NOT NULL
       OR NEW.dispatched_at IS NOT NULL OR NEW.received_by IS NOT NULL OR NEW.received_at IS NOT NULL OR NEW.cancel_reason IS NOT NULL THEN
        RAISE EXCEPTION 'A new transfer starts as proposed; approval, dispatch and receipt go through their functions'
            USING ERRCODE = 'SS301';
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION inventory.trg_transfer_order_insert_rule() IS
    'BEFORE INSERT on transfer_order: a direct insert needs Inventory.Transfer.Create and must be a proposal (SS301, STAGE_9_PLAN 8 R5). The table owner is exempt.';

REVOKE EXECUTE ON FUNCTION inventory.trg_transfer_order_insert_rule() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.trg_transfer_order_insert_rule() TO app_write;

-- Named to fire after the archive checks (BEFORE triggers run in name order), so an archived hub or route is still refused
-- with SS500 naming it, as for the ledger (R4).
CREATE TRIGGER trg_transfer_start_state BEFORE INSERT ON inventory.transfer_order
    FOR EACH ROW EXECUTE FUNCTION inventory.trg_transfer_order_insert_rule();
