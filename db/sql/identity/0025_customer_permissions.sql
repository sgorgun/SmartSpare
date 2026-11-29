-- =============================================================================
-- Identity 0025 — the customer catalogue's permissions (PR 7l1b; STAGE_7_PLAN 3.5 and 14.5; ADR 0028).
-- Every role reads customers (Fleet.Customer.View), with the names masked. Service engineers and administrators
-- maintain them and see the names (Create, Edit, Archive, ViewPersonalData; the former "ManageFleetData" of section
-- 6); only the Administrator anonymises (Anonymise). The Superadministrator holds every permission. Granted through
-- iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Fleet.Customer.View', 'Fleet', 'See customers (names masked without the personal-data permission).'),
    ('Fleet.Customer.Create', 'Fleet', 'Add customers (with the personal-data permission).'),
    ('Fleet.Customer.Edit', 'Fleet', 'Change customers (with the personal-data permission).'),
    ('Fleet.Customer.Archive', 'Fleet', 'Archive or restore customers.'),
    ('Fleet.Customer.ViewPersonalData', 'Fleet', 'See customers'' names unmasked (personal data).'),
    ('Fleet.Customer.Anonymise', 'Fleet', 'Erase a customer''s personal data (GDPR).');

SELECT iam.grant_default_permission(r.code, 'Fleet.Customer.View', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('WAREHOUSE_KEEPER'), ('SERVICE_ENGINEER'),
             ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);

SELECT iam.grant_default_permission(r.code, p.code, 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SERVICE_ENGINEER'), ('SUPERADMINISTRATOR')) AS r (code)
CROSS JOIN (VALUES ('Fleet.Customer.Create'), ('Fleet.Customer.Edit'), ('Fleet.Customer.Archive'),
                   ('Fleet.Customer.ViewPersonalData')) AS p (code);

SELECT iam.grant_default_permission(r.code, 'Fleet.Customer.Anonymise', 'v0.7.0')
FROM (VALUES ('ADMINISTRATOR'), ('SUPERADMINISTRATOR')) AS r (code);
