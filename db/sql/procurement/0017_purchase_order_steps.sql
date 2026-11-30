-- =============================================================================
-- Procurement 0017 — the steps after submit (PR 7o2; STAGE_7_PLAN 5.1 and 14.12).
-- * trg_po_status_guard: a released order may return to draft before it is exported (14.12 item 5).
-- * procurement.return_purchase_order_to_draft(id, reason): an approver within the brand scope (#53) returns a pending
--   or released order to draft. Any approval and release is cleared and the decision of submit too, so resubmission
--   re-evaluates the threshold. The reason goes to the audit trail (app.reason).
-- * export_purchase_order: only a released order is exported, in the API's words (SS300).
-- Approve and cancel keep their definitions of procurement/0016 (four-eyes, brand scope).
-- =============================================================================

CREATE OR REPLACE FUNCTION procurement.trg_po_status_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
          (OLD.status = 'draft'              AND NEW.status IN ('pending_approval', 'cancelled'))
       OR (OLD.status = 'pending_approval'   AND NEW.status IN ('approved', 'draft', 'cancelled'))
       OR (OLD.status = 'approved'           AND NEW.status IN ('draft', 'exported', 'partially_received', 'received', 'cancelled'))
       OR (OLD.status = 'exported'           AND NEW.status IN ('partially_received', 'received', 'cancelled'))
       OR (OLD.status = 'partially_received' AND NEW.status = 'received')) THEN
        RAISE EXCEPTION 'Invalid purchase order transition % -> % (order %)', OLD.status, NEW.status, OLD.number USING ERRCODE = 'SS300';
    END IF;
    IF OLD.status NOT IN ('draft', 'pending_approval') AND NEW.supplier_id IS DISTINCT FROM OLD.supplier_id THEN
        RAISE EXCEPTION 'Supplier of an approved purchase order cannot change' USING ERRCODE = 'SS300';
    END IF;
    RETURN NEW;
END $$;

CREATE FUNCTION procurement.return_purchase_order_to_draft(p_po_id bigint, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Procurement.PurchaseOrder.Approve');
    v_po   procurement.purchase_order;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    PERFORM util.require_brand_scope('Procurement.PurchaseOrder.ApproveAnyBrand', procurement.purchase_order_brand_ids(p_po_id), 'purchase order');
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
COMMENT ON FUNCTION procurement.return_purchase_order_to_draft(bigint, text) IS
    'Returns a pending or released order to draft, clearing any approval and the decision of submit (STAGE_7_PLAN 14.12 item 5); brand-scoped (#53), the reason audited.';
REVOKE EXECUTE ON FUNCTION procurement.return_purchase_order_to_draft(bigint, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.return_purchase_order_to_draft(bigint, text) TO app_write;

CREATE OR REPLACE FUNCTION procurement.export_purchase_order(p_po_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user   uuid := util.require_permission('Procurement.PurchaseOrder.Create');
    v_status procurement.po_status;
BEGIN
    SELECT status INTO v_status FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    IF v_status <> 'approved' THEN
        RAISE EXCEPTION 'A purchase order that is % cannot be exported; only a released one can.', replace(v_status::text, '_', ' ') USING ERRCODE = 'SS300';
    END IF;
    UPDATE procurement.purchase_order SET status = 'exported', exported_at = now() WHERE id = p_po_id;
END $$;

-- ---------------------------------------------------------------------------
-- The overview becomes module-local (MODULE_MAPPING X14, STAGE_7_PLAN 5.1)
-- ---------------------------------------------------------------------------
-- The transitional view of the Reporting migration read inventory.warehouse and iam.app_user and flagged orders above a
-- constant EUR 5,000. It now reads Procurement's own tables only and returns ids (the API resolves codes and names), with
-- the decision stored at submit and the release instead of the constant.
DROP VIEW IF EXISTS procurement.v_purchase_order_overview;
CREATE VIEW procurement.v_purchase_order_overview AS
SELECT po.id, po.number, po.supplier_id, s.code AS supplier_code, s.name AS supplier_name, po.warehouse_id,
       po.status, po.is_urgent, po.total_amount, po.currency_code,
       count(l.id)                      AS line_count,
       coalesce(sum(l.received_qty), 0) AS received_qty,
       coalesce(sum(l.quantity), 0)     AS ordered_qty,
       po.created_by, po.approval_required, po.approved_by, po.release_kind, po.released_by, po.released_at,
       po.created_at, po.approved_at, po.expected_arrival_date
FROM procurement.purchase_order po
JOIN procurement.supplier s ON s.id = po.supplier_id
LEFT JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
GROUP BY po.id, s.code, s.name;
COMMENT ON VIEW procurement.v_purchase_order_overview IS
    'WF04: purchase orders with totals, the approval decision stored at submit and the release (module-local, X14; STAGE_7_PLAN 14.12).';
GRANT SELECT ON procurement.v_purchase_order_overview TO app_read;
