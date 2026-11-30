-- =============================================================================
-- Inventory 0036 — the adjustment reason for a wrong goods receipt (ADR 0031 decision 5; STAGE_7_PLAN 14.15; PR 7q1).
-- A posted goods receipt is final. A wrong receipt is corrected with a stock adjustment, in either direction, with this
-- reason and a note naming the receipt; the purchase order's open quantity is not restored (no reversal document, #282).
-- Reference data of every database, not only the demo; idempotent.
-- =============================================================================

INSERT INTO inventory.adjustment_reason (code, name, direction, requires_note)
VALUES ('GOODS_RECEIPT_ERROR', 'Goods receipt error', 'BOTH', true)
ON CONFLICT (code) DO NOTHING;
