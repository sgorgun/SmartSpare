-- =============================================================================
-- Identity 0026 — the machine model catalogue's permissions (PR 7l2a; STAGE_7_PLAN 3.5; ADR 0028).
-- Every role reads machine models (Fleet.MachineModel.View); service engineers and administrators maintain them (the
-- former "ManageFleetData" of section 6). The Superadministrator holds every permission. Granted through
-- iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Fleet.MachineModel.View', 'Fleet', 'See machine models.'),
    ('Fleet.MachineModel.Create', 'Fleet', 'Add machine models.'),
    ('Fleet.MachineModel.Edit', 'Fleet', 'Change machine models.'),
    ('Fleet.MachineModel.Archive', 'Fleet', 'Archive or restore machine models.');

SELECT iam.grant_default_permission(r.code, 'Fleet.MachineModel.View', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('WAREHOUSE_KEEPER'), ('SERVICE_ENGINEER'),
             ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SERVICE_ENGINEER'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Fleet.MachineModel.Create'), ('Fleet.MachineModel.Edit'), ('Fleet.MachineModel.Archive')) AS p (code);
