-- =============================================================================
-- Procurement 0016 — the brand copy and the brand scope of purchase orders (#53; STAGE_7_PLAN 12.1).
-- * procurement.brand_snapshot: Procurement's read-only copy of Inventory's brands with the same ids, fed by
--   BrandCatalogChanged (ADR 0029), written only by procurement.apply_brands; inventory.brand-catalog-publish fills it.
-- * procurement.purchase_order_brand_ids: the brands of an order's lines by id (part copy -> brand copy). A line whose
--   brand is not copied yet gets -1, a brand no one manages, so only "any brand" passes it.
-- * approve_purchase_order (as in procurement/0015) and cancel_purchase_order (as in procurement/0005) call
--   util.require_brand_scope after the action's permission, as the API's BrandScopedActionHandler does.
-- =============================================================================

GRANT SELECT ON procurement.brand_snapshot TO app_read, app_ml;

CREATE FUNCTION procurement.apply_brands(
    p_occurred_at timestamptz, p_ids smallint[], p_codes text[], p_names text[], p_archived boolean[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO procurement.brand_snapshot AS s (brand_id, code, name, is_archived, source_occurred_at, updated_at)
    SELECT b.brand_id, b.code, b.name, b.is_archived, p_occurred_at, now()
    FROM unnest(p_ids, p_codes, p_names, p_archived) AS b (brand_id, code, name, is_archived)
    ON CONFLICT (brand_id) DO UPDATE
       SET code = EXCLUDED.code, name = EXCLUDED.name, is_archived = EXCLUDED.is_archived,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION procurement.apply_brands(timestamptz, smallint[], text[], text[], boolean[]) IS
    'Applies one BrandCatalogChanged to the brand copy, newest event wins; the only write path of procurement.brand_snapshot.';
REVOKE EXECUTE ON FUNCTION procurement.apply_brands(timestamptz, smallint[], text[], text[], boolean[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.apply_brands(timestamptz, smallint[], text[], text[], boolean[]) TO smartspare_api, smartspare_procurement;

CREATE FUNCTION procurement.purchase_order_brand_ids(p_po_id bigint) RETURNS smallint[]
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT coalesce(array_agg(DISTINCT coalesce(b.brand_id, -1::smallint)), '{}')
    FROM procurement.purchase_order_line l
    LEFT JOIN procurement.part_snapshot p ON p.part_id = l.part_id
    LEFT JOIN procurement.brand_snapshot b ON b.code = p.brand_code
    WHERE l.purchase_order_id = p_po_id
$$;
COMMENT ON FUNCTION procurement.purchase_order_brand_ids(bigint) IS
    'The brands of an order''s lines by id (part copy, brand copy); -1 for a brand not copied yet, which no one manages (#53).';
REVOKE EXECUTE ON FUNCTION procurement.purchase_order_brand_ids(bigint) FROM PUBLIC;

CREATE OR REPLACE FUNCTION procurement.approve_purchase_order(p_po_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Procurement.PurchaseOrder.Approve');
    v_po   procurement.purchase_order;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    IF v_po.status <> 'pending_approval' OR NOT coalesce(v_po.approval_required, true) THEN
        RAISE EXCEPTION 'Purchase order % is %, expected pending approval', v_po.number, replace(v_po.status::text, '_', ' ') USING ERRCODE = 'SS300';
    END IF;
    -- #53: the brand scope of the API, in the database too.
    PERFORM util.require_brand_scope('Procurement.PurchaseOrder.ApproveAnyBrand', procurement.purchase_order_brand_ids(p_po_id), 'purchase order');
    IF v_po.created_by = v_user THEN
        RAISE EXCEPTION 'Four-eyes rule: purchase order % must be approved by someone other than its author.', v_po.number USING ERRCODE = 'SS301';
    END IF;

    UPDATE procurement.purchase_order
       SET status = 'approved', approved_by = v_user, approved_at = now(),
           released_by = v_user, released_at = now(), release_kind = 'APPROVED',
           expected_arrival_date = procurement.expected_arrival(p_po_id)
     WHERE id = p_po_id;
END $$;

CREATE OR REPLACE FUNCTION procurement.cancel_purchase_order(p_po_id bigint, p_reason text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Procurement.PurchaseOrder.Cancel');
BEGIN
    -- #53: the brand scope of the API, in the database too.
    PERFORM util.require_brand_scope('Procurement.PurchaseOrder.CancelAnyBrand', procurement.purchase_order_brand_ids(p_po_id), 'purchase order');
    IF EXISTS (SELECT 1 FROM procurement.purchase_order_line WHERE purchase_order_id = p_po_id AND received_qty > 0) THEN
        RAISE EXCEPTION 'Purchase order % already has receipts and cannot be cancelled', p_po_id USING ERRCODE = 'SS300';
    END IF;
    PERFORM set_config('app.reason', p_reason, true);
    UPDATE procurement.purchase_order SET status = 'cancelled', cancel_reason = p_reason WHERE id = p_po_id;
END $$;
