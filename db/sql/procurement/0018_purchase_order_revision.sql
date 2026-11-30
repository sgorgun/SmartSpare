-- =============================================================================
-- Procurement 0018 — the order revision and received goods (PR 7p1; STAGE_7_PLAN 14.14).
-- * procurement.purchase_order.revision: raised by every status change, whoever writes it. Every purchase-order event
--   carries it, and Inventory applies an event only if it is newer than the last one handled for the order, so events
--   that arrive out of order never undo a newer state (14.14 item 5). A write never sets it directly.
-- * Received goods are never undone (14.14 item 4): return_purchase_order_to_draft refuses an order with any receipt;
--   cancel_purchase_order accepts a partially received order and closes its remaining quantities (what was received
--   stays received and in stock); a received or cancelled order is not cancelled. The status guard allows
--   partially_received -> cancelled.
-- =============================================================================

-- The column itself is in the EF model (PurchaseOrderConfiguration); this script adds the trigger.
CREATE FUNCTION procurement.trg_po_revision() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    -- Only a status change raises the revision; a direct write to the column never sticks.
    NEW.revision := OLD.revision + CASE WHEN NEW.status IS DISTINCT FROM OLD.status THEN 1 ELSE 0 END;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_po_revision() IS
    'Raises procurement.purchase_order.revision on every status change and keeps it otherwise (STAGE_7_PLAN 14.14 item 5).';
CREATE TRIGGER trg_po_revision BEFORE UPDATE ON procurement.purchase_order
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_po_revision();

CREATE OR REPLACE FUNCTION procurement.trg_po_status_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
          (OLD.status = 'draft'              AND NEW.status IN ('pending_approval', 'cancelled'))
       OR (OLD.status = 'pending_approval'   AND NEW.status IN ('approved', 'draft', 'cancelled'))
       OR (OLD.status = 'approved'           AND NEW.status IN ('draft', 'exported', 'partially_received', 'received', 'cancelled'))
       OR (OLD.status = 'exported'           AND NEW.status IN ('partially_received', 'received', 'cancelled'))
       OR (OLD.status = 'partially_received' AND NEW.status IN ('received', 'cancelled'))) THEN
        RAISE EXCEPTION 'Invalid purchase order transition % -> % (order %)', OLD.status, NEW.status, OLD.number USING ERRCODE = 'SS300';
    END IF;
    IF OLD.status NOT IN ('draft', 'pending_approval') AND NEW.supplier_id IS DISTINCT FROM OLD.supplier_id THEN
        RAISE EXCEPTION 'Supplier of an approved purchase order cannot change' USING ERRCODE = 'SS300';
    END IF;
    RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION procurement.return_purchase_order_to_draft(p_po_id bigint, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Procurement.PurchaseOrder.Approve');
    v_po   procurement.purchase_order;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    PERFORM util.require_brand_scope('Procurement.PurchaseOrder.ApproveAnyBrand', procurement.purchase_order_brand_ids(p_po_id), 'purchase order');
    -- 14.14 item 4: received goods are never undone, whatever the status says.
    IF EXISTS (SELECT 1 FROM procurement.purchase_order_line WHERE purchase_order_id = p_po_id AND received_qty > 0) THEN
        RAISE EXCEPTION 'A purchase order with received goods cannot be returned to draft.' USING ERRCODE = 'SS300';
    END IF;
    IF v_po.status NOT IN ('pending_approval', 'approved') THEN
        RAISE EXCEPTION 'A purchase order that is % cannot be returned to draft.', replace(v_po.status::text, '_', ' ') USING ERRCODE = 'SS300';
    END IF;
    PERFORM set_config('app.reason', p_reason, true);
    UPDATE procurement.purchase_order
       SET status = 'draft', approval_required = NULL, submitted_at = NULL,
           approved_by = NULL, approved_at = NULL, released_by = NULL, released_at = NULL, release_kind = NULL,
           expected_arrival_date = NULL
     WHERE id = p_po_id;
END $$;

CREATE OR REPLACE FUNCTION procurement.cancel_purchase_order(p_po_id bigint, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user   uuid := util.require_permission('Procurement.PurchaseOrder.Cancel');
    v_status procurement.po_status;
BEGIN
    -- #53: the brand scope of the API, in the database too.
    PERFORM util.require_brand_scope('Procurement.PurchaseOrder.CancelAnyBrand', procurement.purchase_order_brand_ids(p_po_id), 'purchase order');
    SELECT status INTO v_status FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    -- 14.14 item 4: a partially received order is cancelled for its remaining quantities; what was received stays.
    IF v_status IN ('received', 'cancelled') THEN
        RAISE EXCEPTION 'A purchase order that is % cannot be cancelled.', v_status USING ERRCODE = 'SS300';
    END IF;
    PERFORM set_config('app.reason', p_reason, true);
    UPDATE procurement.purchase_order SET status = 'cancelled', cancel_reason = p_reason WHERE id = p_po_id;
END $$;
