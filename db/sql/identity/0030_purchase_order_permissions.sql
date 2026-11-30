-- =============================================================================
-- Identity 0030 — purchase-order reads and the approval threshold (PR 7o1a; STAGE_7_PLAN 14.12; ADR 0028).
-- Every role sees purchase orders and the thresholds (Procurement.PurchaseOrder.View). Setting the approval threshold of
-- a currency is its own permission (owner decision of 30 November 2026), administrators by default, and is audited.
-- The Superadministrator holds every permission. Granted through iam.grant_default_permission (#211), so the golden
-- access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Procurement.PurchaseOrder.View', 'Procurement', 'See purchase orders and the approval thresholds.'),
    ('Procurement.ApprovalThreshold.Edit', 'Procurement', 'Set the approval threshold of a currency (audited).');

SELECT iam.grant_default_permission(r.code, 'Procurement.PurchaseOrder.View', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('WAREHOUSE_KEEPER'), ('SERVICE_ENGINEER'),
             ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, 'Procurement.ApprovalThreshold.Edit', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SUPERADMINISTRATOR')) AS r (code);
