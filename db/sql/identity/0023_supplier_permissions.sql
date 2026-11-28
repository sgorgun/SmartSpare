-- =============================================================================
-- Identity 0023 — the supplier catalogue's permissions (PR 7k2, ADR 0030 decision 6, ADR 0028).
-- Every role reads suppliers (Procurement.Supplier.View). Creating and archiving suppliers join
-- Procurement.Supplier.Edit (0013) and are held by default by the Administrator only, apart from the
-- Superadministrator: whoever creates purchase orders does not maintain the suppliers they order from (separation
-- of duties). Granted through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Procurement.Supplier.View', 'Procurement', 'See suppliers and their contact persons.'),
    ('Procurement.Supplier.Create', 'Procurement', 'Add suppliers (never together with creating purchase orders).'),
    ('Procurement.Supplier.Archive', 'Procurement', 'Archive or restore suppliers.');

SELECT iam.grant_default_permission(r.code, 'Procurement.Supplier.View', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('WAREHOUSE_KEEPER'), ('SERVICE_ENGINEER'),
             ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Procurement.Supplier.Create'), ('Procurement.Supplier.Archive'), ('Procurement.Supplier.Edit')) AS p (code);
