-- =============================================================================
-- Identity 0029 — the service work catalogue's permissions (PR 7m1; STAGE_7_PLAN 3.5; ADR 0028).
-- Every role reads service works (Fleet.ServiceWork.View); service engineers and administrators maintain them and
-- their standard kits (the former "ManageFleetData" of section 6). The Superadministrator holds every permission.
-- Granted through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Fleet.ServiceWork.View', 'Fleet', 'See service works and their standard kits.'),
    ('Fleet.ServiceWork.Create', 'Fleet', 'Add service works.'),
    ('Fleet.ServiceWork.Edit', 'Fleet', 'Change service works and their standard kits.'),
    ('Fleet.ServiceWork.Archive', 'Fleet', 'Archive or restore service works.');

SELECT iam.grant_default_permission(r.code, 'Fleet.ServiceWork.View', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('WAREHOUSE_KEEPER'), ('SERVICE_ENGINEER'),
             ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SERVICE_ENGINEER'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Fleet.ServiceWork.Create'), ('Fleet.ServiceWork.Edit'), ('Fleet.ServiceWork.Archive')) AS p (code);
