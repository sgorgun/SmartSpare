-- =============================================================================
-- Procurement 0021 — the change history of a purchase order (PR 7r1; STAGE_7_PLAN 14.16).
-- procurement.purchase_order joins the allow-list of audit.record_history, so the order screen shows who submitted,
-- approved, returned to draft or cancelled it and why, and who refreshed its prices (the line trigger rewrites
-- total_amount on the order row under the same app.reason). The table holds no personal data.
-- =============================================================================

INSERT INTO audit.history_table (table_name) VALUES ('procurement.purchase_order') ON CONFLICT DO NOTHING;
