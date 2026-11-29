-- =============================================================================
-- Identity 0028 — the permission to see supplier contact persons unmasked (PR 7l1c; STAGE_7_PLAN 14.7; ADR 0028).
-- Administrators, brand managers and inventory planners (whoever creates purchase orders contacts suppliers) hold it by
-- default; the Superadministrator holds every permission. Editing contacts needs it with Procurement.Supplier.Edit.
-- Granted through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Procurement.Supplier.ViewPersonalData', 'Procurement', 'See supplier contact persons unmasked (personal data).');

SELECT iam.grant_default_permission(r.code, 'Procurement.Supplier.ViewPersonalData', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('SUPERADMINISTRATOR')) AS r (code);
