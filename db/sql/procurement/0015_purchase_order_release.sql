-- =============================================================================
-- Procurement 0015 — purchase orders are released, not self-approved (PR 7o1b; STAGE_7_PLAN 5.1 and 14.12).
-- Runs between the new columns and the new CHECKs of the PurchaseOrderRelease migration.
-- * Backfill: an order the former rule let its author approve (at or below EUR 5,000) becomes an automatic release
--   (approved_by NULL, release_kind AUTO_BELOW_THRESHOLD); any other approved order an approval by someone else
--   (release_kind APPROVED). Pending orders required approval.
-- * procurement.approval_required(currency, total): above the currency's threshold, or always without one (no FX).
-- * submit_purchase_order decides and stores approval_required (14.12 item 2) and releases an order that needs no
--   approval at once: approved_by stays NULL, released_by is the submitter (14.12 item 8). The EUR 5,000 constant is gone.
-- * approve_purchase_order: only an order that requires approval; the author never approves it, the Superadministrator
--   included (14.12 item 4; SS301 and ck_purchase_order_four_eyes); records the release as APPROVED.
-- * trg_po_line_validate: lines change only in a draft; an inactive part and an archived part supplier are refused with
--   the shared sentence (SS500); the API's words for SS300, SS400, SS401 and SS402.
-- * trg_purchase_order_references_active: a new order, or a changed supplier or hub, refuses an archived supplier or a
--   hub that Procurement's copy marks archived (SS500, plan 4.1); a hub missing from the copy passes, as in Fleet.
-- =============================================================================

-- ---------------------------------------------------------------------------
-- Backfill of the orders written under the former rule
-- ---------------------------------------------------------------------------
UPDATE procurement.purchase_order
   SET approval_required = false, released_by = approved_by, released_at = approved_at,
       release_kind = 'AUTO_BELOW_THRESHOLD', approved_by = NULL, approved_at = NULL
 WHERE approved_by IS NOT NULL AND approved_by = created_by AND total_amount <= 5000;
UPDATE procurement.purchase_order
   SET approval_required = true, released_by = approved_by, released_at = approved_at, release_kind = 'APPROVED'
 WHERE approved_by IS NOT NULL;
UPDATE procurement.purchase_order SET approval_required = true WHERE status = 'pending_approval' AND approval_required IS NULL;

-- ---------------------------------------------------------------------------
-- The approval rule (the C# twin is ApprovalThreshold.Requires)
-- ---------------------------------------------------------------------------
CREATE FUNCTION procurement.approval_required(p_currency_code text, p_total numeric) RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT NOT EXISTS (SELECT 1 FROM procurement.approval_threshold t WHERE t.currency_code = p_currency_code AND p_total <= t.amount)
$$;
COMMENT ON FUNCTION procurement.approval_required(text, numeric) IS
    'Whether an order of this total needs approval: above its currency''s threshold, or always without one (no FX; STAGE_7_PLAN 14.12).';
GRANT EXECUTE ON FUNCTION procurement.approval_required(text, numeric) TO app_read;

-- The expected arrival of a released order: today plus the longest supplier lead time of its lines.
CREATE FUNCTION procurement.expected_arrival(p_po_id bigint) RETURNS date
LANGUAGE sql STABLE SET search_path = pg_catalog, pg_temp AS $$
    SELECT current_date + coalesce(max(sp.lead_time_days), 0)
    FROM procurement.purchase_order po
    JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
    JOIN procurement.supplier_part sp ON sp.part_id = l.part_id AND sp.supplier_id = po.supplier_id
    WHERE po.id = p_po_id
$$;
COMMENT ON FUNCTION procurement.expected_arrival(bigint) IS 'Today plus the longest supplier lead time of the order''s lines.';
REVOKE EXECUTE ON FUNCTION procurement.expected_arrival(bigint) FROM PUBLIC;

-- ---------------------------------------------------------------------------
-- Submit: decide, store and release
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION procurement.submit_purchase_order(p_po_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user     uuid := util.require_permission('Procurement.PurchaseOrder.Create');
    v_po       procurement.purchase_order;
    v_required boolean;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order WHERE id = p_po_id FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Purchase order % not found', p_po_id USING ERRCODE = 'no_data_found'; END IF;
    IF v_po.status <> 'draft' THEN
        RAISE EXCEPTION 'A purchase order that is % cannot be changed; only a draft can.', replace(v_po.status::text, '_', ' ') USING ERRCODE = 'SS300';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM procurement.purchase_order_line WHERE purchase_order_id = p_po_id) THEN
        RAISE EXCEPTION 'A purchase order needs at least one line.' USING ERRCODE = 'SS300';
    END IF;

    v_required := procurement.approval_required(v_po.currency_code, v_po.total_amount);
    UPDATE procurement.purchase_order
       SET status = 'pending_approval', submitted_at = now(), approval_required = v_required
     WHERE id = p_po_id;
    IF NOT v_required THEN   -- released at once; a release is not an approval (14.12 item 8)
        UPDATE procurement.purchase_order
           SET status = 'approved', released_by = v_user, released_at = now(), release_kind = 'AUTO_BELOW_THRESHOLD',
               expected_arrival_date = procurement.expected_arrival(p_po_id)
         WHERE id = p_po_id;
    END IF;
END $$;
COMMENT ON FUNCTION procurement.submit_purchase_order(bigint) IS
    'Submits a draft: stores whether approval is required (STAGE_7_PLAN 14.12) and releases an order that needs none at once, without an approver.';

-- ---------------------------------------------------------------------------
-- Approve: four-eyes for everyone
-- ---------------------------------------------------------------------------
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
    IF v_po.created_by = v_user THEN
        RAISE EXCEPTION 'Four-eyes rule: purchase order % must be approved by someone other than its author.', v_po.number USING ERRCODE = 'SS301';
    END IF;

    UPDATE procurement.purchase_order
       SET status = 'approved', approved_by = v_user, approved_at = now(),
           released_by = v_user, released_at = now(), release_kind = 'APPROVED',
           expected_arrival_date = procurement.expected_arrival(p_po_id)
     WHERE id = p_po_id;
END $$;
COMMENT ON FUNCTION procurement.approve_purchase_order(bigint) IS
    'Approves an order that requires approval: never by its author, the Superadministrator included (STAGE_7_PLAN 14.12; SS301 and ck_purchase_order_four_eyes).';

-- ---------------------------------------------------------------------------
-- Lines: draft only, the API's words
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION procurement.trg_po_line_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_po     procurement.purchase_order;
    v_sp     procurement.supplier_part;
    v_price  procurement.supplier_price;
    v_number text;
    v_active boolean;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order
    WHERE id = coalesce(NEW.purchase_order_id, OLD.purchase_order_id);

    IF v_po.status <> 'draft' THEN
        RAISE EXCEPTION 'A purchase order that is % cannot be changed; only a draft can.', replace(v_po.status::text, '_', ' ') USING ERRCODE = 'SS300';
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;

    SELECT s.oem_part_number, s.is_active INTO v_number, v_active FROM procurement.part_snapshot s WHERE s.part_id = NEW.part_id;
    v_number := coalesce(v_number, NEW.part_id::text);
    IF TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id THEN
        IF v_active IS FALSE THEN
            PERFORM util.raise_archived_reference('part', v_number);
        END IF;
    END IF;

    SELECT * INTO v_sp FROM procurement.supplier_part WHERE supplier_id = v_po.supplier_id AND part_id = NEW.part_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'The supplier does not offer part %.', v_number USING ERRCODE = 'SS401';
    END IF;
    IF v_sp.is_archived AND (TG_OP = 'INSERT' OR NEW.part_id IS DISTINCT FROM OLD.part_id) THEN
        PERFORM util.raise_archived_reference('part supplier of part', v_number);
    END IF;
    IF NEW.quantity < v_sp.moq OR mod(NEW.quantity, v_sp.pack_size) <> 0 THEN
        RAISE EXCEPTION 'Part %: % violates the supplier''s terms (minimum %, pack size %). Nearest valid quantity: %.',
              v_number, trim_scale(NEW.quantity), trim_scale(v_sp.moq), trim_scale(v_sp.pack_size),
              trim_scale(ceil(greatest(NEW.quantity, v_sp.moq) / v_sp.pack_size) * v_sp.pack_size)
              USING ERRCODE = 'SS400';
    END IF;
    IF NEW.unit_price IS NULL THEN   -- default price: the price in effect today, in the order's currency (ADR 0030)
        v_price := procurement.price_at(v_sp.id, current_date);
        IF v_price.id IS NULL OR v_price.currency_code <> v_po.currency_code THEN
            RAISE EXCEPTION 'Part % has no price in % on % from this supplier.', v_number, v_po.currency_code, to_char(current_date, 'YYYY-MM-DD')
                USING ERRCODE = 'SS402';
        END IF;
        NEW.unit_price := v_price.unit_price;
    END IF;
    RETURN NEW;
END $$;

-- ---------------------------------------------------------------------------
-- The order's supplier and hub are active (plan 4.1)
-- ---------------------------------------------------------------------------
CREATE FUNCTION procurement.trg_purchase_order_references_active() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_code text;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.supplier_id IS DISTINCT FROM OLD.supplier_id THEN
        SELECT s.code INTO v_code FROM procurement.supplier s WHERE s.id = NEW.supplier_id AND s.is_archived;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('supplier', v_code);
        END IF;
    END IF;
    IF TG_OP = 'INSERT' OR NEW.warehouse_id IS DISTINCT FROM OLD.warehouse_id THEN
        SELECT w.code INTO v_code FROM procurement.warehouse_snapshot w WHERE w.warehouse_id = NEW.warehouse_id AND w.is_archived;
        IF FOUND THEN
            PERFORM util.raise_archived_reference('warehouse', v_code);
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_purchase_order_references_active() IS
    'A new purchase order, or a changed supplier or hub, cannot use an archived supplier or a hub that Procurement''s copy marks archived (SS500, STAGE_7_PLAN 4.1).';
REVOKE EXECUTE ON FUNCTION procurement.trg_purchase_order_references_active() FROM PUBLIC;
CREATE TRIGGER trg_purchase_order_references_active BEFORE INSERT OR UPDATE OF supplier_id, warehouse_id ON procurement.purchase_order
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_purchase_order_references_active();
