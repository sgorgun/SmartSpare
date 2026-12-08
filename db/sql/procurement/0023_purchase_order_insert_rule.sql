-- =============================================================================
-- Procurement 0023 — a new purchase order starts as a draft of the session's own user, by a holder of
-- Procurement.PurchaseOrder.Create (migration PurchaseOrderInsertRule, STAGE_9_PLAN 8 R5).
-- The API creates a draft (Procurement.PurchaseOrder.Create); submission, the four-eyes approval and the export go through
-- their SECURITY DEFINER functions. But app_write may INSERT into procurement.purchase_order directly and the status guard
-- fires only on UPDATE, so a session could insert an order already approved, with a forged creator or approver, around
-- the four-eyes rule. The row trigger below is the twin: a direct insert needs Procurement.PurchaseOrder.Create (SS301), is
-- a draft (not submitted, approved, exported or cancelled), and its creator is the session's user. The table owner (the
-- functions, a recommendation's fulfil_purchase_request, migrations, T001) is exempt.
-- =============================================================================

CREATE FUNCTION procurement.trg_purchase_order_insert_rule() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid;
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    v_user := util.require_permission('Procurement.PurchaseOrder.Create');
    IF NEW.status <> 'draft' OR NEW.submitted_at IS NOT NULL OR NEW.approved_by IS NOT NULL OR NEW.approved_at IS NOT NULL
       OR NEW.exported_at IS NOT NULL OR NEW.cancel_reason IS NOT NULL OR NEW.created_by IS DISTINCT FROM v_user THEN
        RAISE EXCEPTION 'A new purchase order is a draft of the session''s user; submission, approval and export go through their functions'
            USING ERRCODE = 'SS301';
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_purchase_order_insert_rule() IS
    'BEFORE INSERT on purchase_order: a direct insert needs Procurement.PurchaseOrder.Create, is a draft and is created by the session user (SS301, STAGE_9_PLAN 8 R5). The table owner is exempt.';

REVOKE EXECUTE ON FUNCTION procurement.trg_purchase_order_insert_rule() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.trg_purchase_order_insert_rule() TO app_write;

-- Named to fire after the archive check (BEFORE triggers run in name order), so an archived supplier or hub is still refused
-- with SS500 naming it, as for the ledger (R4).
CREATE TRIGGER trg_purchase_order_start_state BEFORE INSERT ON procurement.purchase_order
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_purchase_order_insert_rule();
