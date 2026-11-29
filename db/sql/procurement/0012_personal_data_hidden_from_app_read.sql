-- =============================================================================
-- Procurement 0012 — personal data hidden from app_read (security fix, STAGE_7_PLAN 12.1).
-- procurement/0007 granted app_read (reporting) and app_ml the whole employee copy and the whole contact table, so the
-- reporting login could read every employee's name and every supplier contact's name, job title, e-mail, phone and
-- note. The rule since stage 1 is "app_read: business data yes, personal data only masked" (iam.v_employee_masked):
--   * the employee copy: app_read reads every column but display_name;
--   * supplier contacts: app_read reads no personal column, and procurement.v_supplier_contact_masked shows the name,
--     e-mail and phone masked as util.mask_* does for employees (the job title and the free note stay out);
--   * the logins that host Procurement read both whole tables through app_write, which the API needs.
-- =============================================================================

REVOKE SELECT ON procurement.employee_snapshot FROM app_read, app_ml;
GRANT SELECT (employee_id, code, is_active, account_id, source_occurred_at, updated_at) ON procurement.employee_snapshot TO app_read;
GRANT SELECT ON procurement.employee_snapshot TO app_write;

REVOKE SELECT ON procurement.supplier_contact FROM app_read;
GRANT SELECT (id, supplier_id, anonymised_at, created_at, updated_at) ON procurement.supplier_contact TO app_read;
GRANT SELECT ON procurement.supplier_contact TO app_write;

CREATE VIEW procurement.v_supplier_contact_masked AS
SELECT c.id, c.supplier_id,
       util.mask_name(c.full_name) AS full_name_masked,
       util.mask_email(c.email)    AS email_masked,
       util.mask_phone(c.phone)    AS phone_masked,
       c.anonymised_at IS NOT NULL AS is_anonymised,
       c.created_at, c.updated_at
FROM procurement.supplier_contact c;
COMMENT ON VIEW procurement.v_supplier_contact_masked IS
    'Supplier contacts with masked personal data (name -> initials, e-mail and phone partially hidden) for app_read.';
GRANT SELECT ON procurement.v_supplier_contact_masked TO app_read;
