-- =============================================================================
-- Procurement 0022 — purchases requested by Forecasting (migration PurchaseRequests, PR 8i, #14, STAGE_8_PLAN 6).
-- A planner's accepted or overridden purchase recommendation arrives as PurchaseRequested. Its consumer acts as the deciding
-- user for attribution only (ADR 0024), so it does not need Procurement.PurchaseOrder.Create: the decision's permission and
-- brand scope were checked in Forecasting when it was made. fulfil_purchase_request adds the line to the oldest non-urgent
-- draft order of the supplier and hub, or to a new draft (US13: one consolidated order per supplier and hub), and records the
-- request in purchase_request, so a redelivery returns the same order. The line's own rules apply (trg_po_line_validate: the
-- supplier offers the part, MOQ and pack, a price in the order's currency) and the order's (an active supplier and hub); a
-- refusal (an SS code) comes back as a row, so the consumer answers PurchaseRequestAnswered with it.
-- =============================================================================

GRANT SELECT ON procurement.purchase_request TO app_read, app_write;

CREATE FUNCTION procurement.fulfil_purchase_request(
    p_recommendation_id bigint, p_supplier_id integer, p_warehouse_id smallint, p_part_id bigint,
    p_quantity numeric, p_proposed_qty numeric, p_override_reason text)
RETURNS TABLE (purchase_order_id bigint, purchase_order_number text, error_code text, message text)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
#variable_conflict use_column
DECLARE
    v_user uuid := util.require_app_user();
    v_po   bigint;
BEGIN
    SELECT r.purchase_order_id INTO v_po FROM procurement.purchase_request r WHERE r.recommendation_id = p_recommendation_id;
    IF FOUND THEN
        RETURN QUERY SELECT o.id, o.number::text, NULL::text, NULL::text FROM procurement.purchase_order o WHERE o.id = v_po;
        RETURN;
    END IF;
    BEGIN
        SELECT o.id INTO v_po FROM procurement.purchase_order o
         WHERE o.supplier_id = p_supplier_id AND o.warehouse_id = p_warehouse_id AND o.status = 'draft' AND NOT o.is_urgent
         ORDER BY o.created_at, o.id LIMIT 1 FOR UPDATE;
        IF v_po IS NULL THEN
            INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
            VALUES (p_supplier_id, p_warehouse_id, v_user) RETURNING id INTO v_po;
        END IF;
        INSERT INTO procurement.purchase_order_line AS l (purchase_order_id, part_id, quantity, proposed_qty, override_reason)
        VALUES (v_po, p_part_id, p_quantity, p_proposed_qty, p_override_reason)
        ON CONFLICT (purchase_order_id, part_id) DO UPDATE
            SET quantity        = l.quantity + EXCLUDED.quantity,
                proposed_qty    = coalesce(l.proposed_qty, 0) + EXCLUDED.proposed_qty,
                override_reason = coalesce(EXCLUDED.override_reason, l.override_reason);
        INSERT INTO procurement.purchase_request (recommendation_id, purchase_order_id) VALUES (p_recommendation_id, v_po);
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE LIKE 'SS%' THEN
            RETURN QUERY SELECT NULL::bigint, NULL::text, SQLSTATE::text, SQLERRM::text;
            RETURN;
        END IF;
        RAISE;
    END;
    RETURN QUERY SELECT o.id, o.number::text, NULL::text, NULL::text FROM procurement.purchase_order o WHERE o.id = v_po;
END $$;
COMMENT ON FUNCTION procurement.fulfil_purchase_request(bigint, integer, smallint, bigint, numeric, numeric, text) IS
    '#14: the PurchaseRequested consumer adds a recommendation''s line to the consolidated draft order of the supplier and hub as the deciding user (attribution only, ADR 0024); a refusal (SS code) comes back as a row; idempotent per recommendation.';
REVOKE EXECUTE ON FUNCTION procurement.fulfil_purchase_request(bigint, integer, smallint, bigint, numeric, numeric, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.fulfil_purchase_request(bigint, integer, smallint, bigint, numeric, numeric, text) TO app_write;
