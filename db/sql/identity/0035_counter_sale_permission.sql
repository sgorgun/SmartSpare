-- =============================================================================
-- Identity 0035 — the counter sale permission (PR 9e; STAGE_9_PLAN 4; #479; ADR 0028).
-- Inventory.Sale.Record: record one spare-part sale at a hub (POST /api/v1/inventory/sales and its database twin
-- inventory.record_counter_sale). Warehouse keepers, who sell over the counter at their hub, and administrators; the
-- Superadministrator holds every permission. Granted through iam.grant_default_permission (#211), so the golden access
-- matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Inventory.Sale.Record', 'Inventory', 'Record a counter sale of a spare part: stock leaves the hub and the sale counts as demand.');

SELECT iam.grant_default_permission(r.code, 'Inventory.Sale.Record', 'v0.9.0')
FROM (VALUES ('ADMINISTRATOR'), ('WAREHOUSE_KEEPER'), ('SUPERADMINISTRATOR')) AS r (code);
