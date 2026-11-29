-- =============================================================================
-- Fleet 0019 — customer masking by kind (product owner, 29 November 2026; STAGE_7_PLAN 14.7).
-- A company's name is not personal data and is shown as it is. A private farmer's name is shown, to a session without
-- Fleet.Customer.ViewPersonalData, as the code and the initials of the one masking rule ("CUST-000142 · J. P.";
-- util.mask_name, platform/0011). The API applies the same rule. Otherwise unchanged from fleet/0016: app_read still
-- reads no name column directly, only through this view.
-- =============================================================================

CREATE OR REPLACE VIEW fleet.v_customer WITH (security_barrier) AS
SELECT c.id, c.customer_code,
       CASE WHEN c.kind = 'company' OR fleet.sees_customer_personal_data() THEN c.name::text
            ELSE c.customer_code || ' · ' || util.mask_name(c.name) END AS name,
       (c.kind = 'individual' AND NOT fleet.sees_customer_personal_data()) AS name_masked,
       c.kind, c.region_warehouse_id, c.farm_size_ha, c.anonymised_at, c.is_archived
FROM fleet.customer c;
COMMENT ON VIEW fleet.v_customer IS
    'Customers: a private farmer''s name masked as code and initials (CUST-000142 · J. P.) unless the session holds Fleet.Customer.ViewPersonalData; a company''s name as it is (STAGE_7_PLAN 14.7).';
