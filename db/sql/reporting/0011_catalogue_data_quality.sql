-- =============================================================================
-- Reporting 0011 — mart.v_data_quality gains the stage 7 catalogue checks (#317, STAGE_7_PLAN section 7 and 14.20).
-- Plan section 7 promised them and they were never built (found by the 7t traceability matrix). Each is zero on an
-- empty database too (ProcurementForecastingReportingMigrationTests), so the checks that need demo data (every
-- catalogue non-empty, the demo users' rights) are T001 guards instead. New rows:
--   * active parts without a primary supplier: an active part needs a preferred offer of an active supplier (ADR 0030);
--   * parts in a supersession cycle: the trigger refuses a cycle (ADR 0027), the check finds one written around it;
--   * analogue links with an archived part: the archive guard refuses to archive a linked part.
-- The existing checks are unchanged from reporting/0008.
-- =============================================================================

CREATE OR REPLACE VIEW mart.v_data_quality AS
WITH ledger AS (
    SELECT m.warehouse_id, m.part_id, sum(t.balance_sign * m.quantity) AS qty
    FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code
    WHERE t.balance_sign <> 0
    GROUP BY m.warehouse_id, m.part_id
), holds AS (
    SELECT warehouse_id, part_id, sum(quantity) AS qty
    FROM inventory.stock_reservation WHERE status IN ('soft', 'firm')
    GROUP BY warehouse_id, part_id
)
SELECT 'stock_balance = SUM(ledger)' AS check_name,
       (SELECT count(*) FROM inventory.stock_balance b FULL JOIN ledger l USING (warehouse_id, part_id)
        WHERE coalesce(b.on_hand_qty, 0) <> coalesce(l.qty, 0)) AS failed_rows
UNION ALL
SELECT 'reserved_qty = SUM(active reservations)',
       (SELECT count(*) FROM inventory.stock_balance b FULL JOIN holds h USING (warehouse_id, part_id)
        WHERE coalesce(b.reserved_qty, 0) <> coalesce(h.qty, 0))
UNION ALL
SELECT 'PO total = SUM(lines)',
       (SELECT count(*) FROM procurement.purchase_order po
        WHERE po.total_amount <> (SELECT coalesce(sum(line_amount), 0) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id))
UNION ALL
SELECT 'machine hours = last reading',
       (SELECT count(*) FROM fleet.machine m
        JOIN LATERAL (SELECT reading_hours FROM fleet.engine_hours_reading r WHERE r.machine_id = m.id ORDER BY read_at DESC LIMIT 1) r ON true
        WHERE m.current_engine_hours <> r.reading_hours)
UNION ALL
SELECT 'active parts without supplier',
       (SELECT count(*) FROM catalog.part p WHERE NOT p.is_archived
        AND NOT EXISTS (SELECT 1 FROM procurement.supplier_part sp WHERE sp.part_id = p.id))
UNION ALL
SELECT 'duplicate demand rows in staging (loaded)',
       (SELECT count(*) FROM (SELECT row_hash FROM staging.demand_history WHERE is_valid AND NOT is_duplicate
                              GROUP BY row_hash HAVING count(*) > 1) d)
UNION ALL
SELECT 'expired soft reservations still active',
       (SELECT count(*) FROM inventory.stock_reservation WHERE status = 'soft' AND expires_at < now() - interval '1 hour')
UNION ALL
SELECT 'integration events parked in an outbox',
       (SELECT count(*) FROM (
            SELECT id FROM iam.outbox_message         WHERE exhausted_at IS NOT NULL AND processed_at IS NULL
            UNION ALL SELECT id FROM inventory.outbox_message   WHERE exhausted_at IS NOT NULL AND processed_at IS NULL
            UNION ALL SELECT id FROM fleet.outbox_message       WHERE exhausted_at IS NOT NULL AND processed_at IS NULL
            UNION ALL SELECT id FROM procurement.outbox_message WHERE exhausted_at IS NOT NULL AND processed_at IS NULL
            UNION ALL SELECT id FROM forecast.outbox_message    WHERE exhausted_at IS NOT NULL AND processed_at IS NULL) parked)
UNION ALL
SELECT 'active parts without a primary supplier',
       (SELECT count(*) FROM catalog.part p WHERE NOT p.is_archived
        AND NOT EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id
                        WHERE sp.part_id = p.id AND sp.is_preferred AND NOT s.is_archived))
UNION ALL
SELECT 'parts in a supersession cycle',
       (SELECT count(DISTINCT c.start_id) FROM (
            WITH RECURSIVE chain (start_id, part_id) AS (
                SELECT a.part_id, a.analogue_part_id FROM catalog.part_analogue a WHERE a.link_type = 'supersedes'
                UNION
                SELECT c.start_id, a.analogue_part_id FROM chain c
                JOIN catalog.part_analogue a ON a.part_id = c.part_id AND a.link_type = 'supersedes')
            SELECT start_id FROM chain WHERE part_id = start_id) c)
UNION ALL
SELECT 'analogue links with an archived part',
       (SELECT count(*) FROM catalog.part_analogue a
        WHERE EXISTS (SELECT 1 FROM catalog.part p WHERE p.id IN (a.part_id, a.analogue_part_id) AND p.is_archived));

COMMENT ON VIEW mart.v_data_quality IS 'Automated reconciliation checks (ledger vs. balance, reservations, PO totals, odometer, duplicates, parked outbox events, primary suppliers, analogue rules). Expected: all failed_rows = 0.';
