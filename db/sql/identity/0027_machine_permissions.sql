-- =============================================================================
-- Identity 0027 — the machine catalogue's write permissions (PR 7l2b; STAGE_7_PLAN 3.5; ADR 0028).
-- Every role already reads machines (Fleet.Machine.View). Service engineers and administrators register, change and
-- decommission them (the former "ManageFleetData" of section 6). The Superadministrator holds every permission. Granted
-- through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Fleet.Machine.Create', 'Fleet', 'Register customer machines.'),
    ('Fleet.Machine.Edit', 'Fleet', 'Change customer machines and set them active or inactive.'),
    ('Fleet.Machine.Archive', 'Fleet', 'Decommission (archive) or restore customer machines.');

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SERVICE_ENGINEER'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Fleet.Machine.Create'), ('Fleet.Machine.Edit'), ('Fleet.Machine.Archive')) AS p (code);
