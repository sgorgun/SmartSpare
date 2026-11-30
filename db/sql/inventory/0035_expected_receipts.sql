-- =============================================================================
-- Inventory 0035 — expected receipts from Procurement's events (X13; STAGE_7_PLAN 5.3, 14.10 item 3, 14.14; PR 7p2).
-- * inventory.expected_receipt_order / expected_receipt (tables in the EF model): what Inventory expects to arrive, fed by
--   PurchaseOrderReleased, PurchaseOrderReturnedToDraft and PurchaseOrderCancelled. Read-only: the two apply functions
--   (SECURITY DEFINER), which the consumers call, are the only write path, executable only by the logins that host the
--   Inventory module.
-- * Revision gate (14.14 item 5): an event applies only if its order revision is newer than the last one handled for the
--   order; a closed order keeps a tombstone with its revision. So Released -> ReturnedToDraft -> Released arriving in any
--   order ends with the newest state, never with live receipts deleted or dead ones revived.
-- * The real warehouse (14.10 item 3): Procurement's warehouse copy may lag, so a release for a hub that Inventory has
--   archived is refused. The release already happened in Procurement, so the refusal is a recorded fact, not an error
--   (ADR 0029 amendment 4): the order is parked in expected_receipt_order with the API's sentence ("The warehouse X is
--   archived and cannot be chosen."), no receipt is expected, and the message is acknowledged once, never retried in a
--   loop or dead-lettered without a reason. inventory.v_refused_expected_receipt lists the parked orders, and the
--   ArchivedHubMonitor gauge smartspare.inventory.refused_expected_receipts feeds a Grafana alert. A newer event of the
--   order (released again, or returned to draft or cancelled) clears it.
-- * Open expected receipts block archiving the hub: a reason in inventory.warehouse_archive_reasons, which the API
--   guard and trg_warehouse_catalogue_guard both read.
-- * fn_in_transit_qty and v_in_transit read the copy instead of procurement (X13), with the same columns.
-- =============================================================================

GRANT SELECT ON inventory.expected_receipt_order, inventory.expected_receipt TO app_read, app_ml;

CREATE FUNCTION inventory.apply_purchase_order_released(
    p_occurred_at timestamptz, p_po_id bigint, p_number text, p_supplier_id integer, p_warehouse_id smallint,
    p_expected_arrival date, p_revision integer, p_line_ids bigint[], p_part_ids bigint[], p_open_qty numeric[]) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_current  integer;
    v_code     text;
    v_archived boolean;
BEGIN
    SELECT revision INTO v_current FROM inventory.expected_receipt_order WHERE purchase_order_id = p_po_id FOR UPDATE;
    IF FOUND AND v_current >= p_revision THEN
        RETURN false;   -- an older or repeated event: the newer state stays
    END IF;
    SELECT code, is_archived INTO v_code, v_archived FROM inventory.warehouse WHERE id = p_warehouse_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Warehouse % not found', p_warehouse_id USING ERRCODE = 'no_data_found';
    END IF;

    -- 14.10 item 3, ADR 0029 amendment 4: an archived hub parks the order with the API's sentence; nothing is expected.
    INSERT INTO inventory.expected_receipt_order AS o
        (purchase_order_id, number, supplier_id, warehouse_id, expected_arrival_date, is_open, refused_reason, revision, source_occurred_at, updated_at)
    VALUES (p_po_id, p_number, p_supplier_id, p_warehouse_id, p_expected_arrival, NOT v_archived,
            CASE WHEN v_archived THEN format('The warehouse %s is archived and cannot be chosen.', v_code) END,
            p_revision, p_occurred_at, now())
    ON CONFLICT (purchase_order_id) DO UPDATE
       SET number = EXCLUDED.number, supplier_id = EXCLUDED.supplier_id, warehouse_id = EXCLUDED.warehouse_id,
           expected_arrival_date = EXCLUDED.expected_arrival_date, is_open = EXCLUDED.is_open,
           refused_reason = EXCLUDED.refused_reason, revision = EXCLUDED.revision,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE o.revision < EXCLUDED.revision;
    IF NOT FOUND THEN
        RETURN false;   -- a concurrent newer event won the race
    END IF;

    DELETE FROM inventory.expected_receipt WHERE purchase_order_id = p_po_id;
    IF v_archived THEN
        RETURN false;   -- refused and parked
    END IF;
    INSERT INTO inventory.expected_receipt (purchase_order_line_id, purchase_order_id, warehouse_id, part_id, open_qty, expected_arrival_date)
    SELECT x.line_id, p_po_id, p_warehouse_id, x.part_id, x.open_qty, p_expected_arrival
    FROM unnest(p_line_ids, p_part_ids, p_open_qty) AS x (line_id, part_id, open_qty)
    WHERE x.open_qty > 0;
    RETURN true;
END $$;
COMMENT ON FUNCTION inventory.apply_purchase_order_released(timestamptz, bigint, text, integer, smallint, date, integer, bigint[], bigint[], numeric[]) IS
    'Applies PurchaseOrderReleased if its revision is newer than the last handled for the order (14.14); a release for an archived hub is parked with its reason, not raised (14.10 item 3, ADR 0029 amendment 4). A write path of inventory.expected_receipt.';

CREATE FUNCTION inventory.apply_purchase_order_closed(p_occurred_at timestamptz, p_po_id bigint, p_number text, p_revision integer) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    -- A tombstone with the revision, even when the release has not arrived yet, so it is ignored when it does.
    INSERT INTO inventory.expected_receipt_order AS o (purchase_order_id, number, is_open, revision, source_occurred_at, updated_at)
    VALUES (p_po_id, p_number, false, p_revision, p_occurred_at, now())
    ON CONFLICT (purchase_order_id) DO UPDATE
       SET is_open = false, refused_reason = NULL, revision = EXCLUDED.revision, source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE o.revision < EXCLUDED.revision;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    DELETE FROM inventory.expected_receipt WHERE purchase_order_id = p_po_id;
    RETURN true;
END $$;
COMMENT ON FUNCTION inventory.apply_purchase_order_closed(timestamptz, bigint, text, integer) IS
    'Applies PurchaseOrderReturnedToDraft or PurchaseOrderCancelled if its revision is newer than the last handled (14.14): the open receipts go, a tombstone keeps the revision.';

-- ADR 0029 amendment 4: the parked releases, counted by ArchivedHubMonitor (gauge smartspare.inventory.refused_expected_receipts).
CREATE VIEW inventory.v_refused_expected_receipt AS
SELECT o.purchase_order_id, o.number, o.warehouse_id, w.code AS warehouse_code, o.revision, o.refused_reason, o.updated_at AS refused_at
FROM inventory.expected_receipt_order o
JOIN inventory.warehouse w ON w.id = o.warehouse_id
WHERE o.refused_reason IS NOT NULL;
COMMENT ON VIEW inventory.v_refused_expected_receipt IS
    'Released purchase orders whose expected receipts Inventory refused (an archived hub), parked for an operator: restore the hub, or return the order to draft or cancel it (ADR 0029 amendment 4).';
GRANT SELECT ON inventory.v_refused_expected_receipt TO app_read, app_ml;

REVOKE EXECUTE ON FUNCTION inventory.apply_purchase_order_released(timestamptz, bigint, text, integer, smallint, date, integer, bigint[], bigint[], numeric[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION inventory.apply_purchase_order_closed(timestamptz, bigint, text, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION inventory.apply_purchase_order_released(timestamptz, bigint, text, integer, smallint, date, integer, bigint[], bigint[], numeric[]) TO smartspare_api, smartspare_inventory;
GRANT EXECUTE ON FUNCTION inventory.apply_purchase_order_closed(timestamptz, bigint, text, integer) TO smartspare_api, smartspare_inventory;

-- Open expected receipts block archiving the hub (product owner, 28 November 2026; plan 12, 7p row).
CREATE OR REPLACE FUNCTION inventory.warehouse_archive_reasons(p_warehouse_id smallint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    IF EXISTS (SELECT 1 FROM inventory.warehouse w WHERE w.id = p_warehouse_id AND w.is_central_hub) THEN
        v_reasons := v_reasons || 'the central hub; make another warehouse central first'::text;
    END IF;

    SELECT count(*) INTO v_count FROM inventory.stock_balance s
     WHERE s.warehouse_id = p_warehouse_id AND (s.on_hand_qty > 0 OR s.reserved_qty > 0);
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s part(s) with stock on hand or reserved', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.transfer_order t
     WHERE (t.from_warehouse_id = p_warehouse_id OR t.to_warehouse_id = p_warehouse_id) AND t.status IN ('proposed', 'approved', 'dispatched');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open transfer(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.stock_reservation r
     WHERE r.warehouse_id = p_warehouse_id AND r.service_order_line_id IS NOT NULL AND r.status IN ('soft', 'firm');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s kit hold(s) for service orders', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.fleet_hub_reference f
     WHERE f.warehouse_id = p_warehouse_id AND f.is_open AND f.record_kind = 'service_order';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open service order(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.fleet_hub_reference f
     WHERE f.warehouse_id = p_warehouse_id AND f.is_open AND f.record_kind = 'machine';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active machine(s) based here', v_count);
    END IF;

    SELECT count(DISTINCT e.purchase_order_id) INTO v_count FROM inventory.expected_receipt e WHERE e.warehouse_id = p_warehouse_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open purchase order(s) expected here', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM inventory.warehouse_responsible r WHERE r.warehouse_id = p_warehouse_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s responsible employee(s); remove them first', v_count);
    END IF;

    RETURN v_reasons;
END $$;

-- X13: the in-transit objects read Inventory's copy instead of procurement (same names, columns and grants).
CREATE OR REPLACE FUNCTION inventory.fn_in_transit_qty(p_warehouse_id smallint, p_part_id bigint) RETURNS numeric
LANGUAGE sql STABLE AS $$
    SELECT coalesce((SELECT sum(l.quantity)
                     FROM inventory.transfer_order_line l
                     JOIN inventory.transfer_order o ON o.id = l.transfer_order_id
                     WHERE o.to_warehouse_id = p_warehouse_id AND l.part_id = p_part_id
                       AND o.status = 'dispatched'), 0)
         + coalesce((SELECT sum(e.open_qty) FROM inventory.expected_receipt e
                     WHERE e.warehouse_id = p_warehouse_id AND e.part_id = p_part_id), 0)
$$;
COMMENT ON FUNCTION inventory.fn_in_transit_qty(smallint, bigint) IS
    'Inbound quantity: dispatched transfers + expected receipts of released purchase orders (inventory.expected_receipt, X13).';

CREATE OR REPLACE VIEW inventory.v_in_transit AS
SELECT warehouse_id, part_id,
       sum(qty)                                    AS in_transit_qty,
       coalesce(sum(qty) FILTER (WHERE src = 'transfer'), 0) AS transfer_qty,
       coalesce(sum(qty) FILTER (WHERE src = 'purchase'), 0) AS purchase_qty
FROM (
    SELECT o.to_warehouse_id AS warehouse_id, l.part_id, l.quantity AS qty, 'transfer' AS src
    FROM inventory.transfer_order o
    JOIN inventory.transfer_order_line l ON l.transfer_order_id = o.id
    WHERE o.status = 'dispatched'
    UNION ALL
    SELECT e.warehouse_id, e.part_id, e.open_qty, 'purchase'
    FROM inventory.expected_receipt e
) x
GROUP BY warehouse_id, part_id;
COMMENT ON VIEW inventory.v_in_transit IS
    'Inbound quantity per hub and part: dispatched transfers + expected receipts of released purchase orders (X13).';
