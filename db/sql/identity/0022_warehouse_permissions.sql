-- =============================================================================
-- Identity 0022 — the warehouse catalogue's permissions (STAGE_7_PLAN 3.1 and 14.3 item 9, PR 7j2, ADR 0028).
-- Creating, changing (routes included) and archiving warehouses are held by default by the roles that maintain
-- catalogues (Administrator, Inventory planner) and the Superadministrator, through iam.grant_default_permission (#211).
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Inventory.Warehouse.Create', 'Inventory', 'Add warehouses to the network.'),
    ('Inventory.Warehouse.Edit', 'Inventory', 'Change warehouses and their transport routes.'),
    ('Inventory.Warehouse.Archive', 'Inventory', 'Archive or restore warehouses.');

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('INVENTORY_PLANNER'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Inventory.Warehouse.Create'), ('Inventory.Warehouse.Edit'), ('Inventory.Warehouse.Archive')) AS p (code);
