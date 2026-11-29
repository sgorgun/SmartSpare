-- =============================================================================
-- Platform 0011 — one masking rule for the whole system (product owner, 29 November 2026; STAGE_7_PLAN 14.7).
-- A person's name is shown masked as initials, every word one letter and a full stop ("Jonas Petraitis" -> "J. P."),
-- never the full first name; e-mail and phone are fully hidden. The same rule holds in API responses, CSV exports,
-- database views and record history; the C# twin is SmartSpare.SharedKernel.PersonalData.MaskName.
-- util.mask_name, util.mask_email and util.mask_phone keep their signatures and grants, so every masked view
-- (iam.v_employee_masked, iam.v_app_user_masked, audit.v_audit_log_masked, procurement.v_supplier_contact_masked,
-- fleet.v_customer) follows without being redefined. Before: "J. P***", "j***@d***.lt", "+370 *** **567".
-- =============================================================================

CREATE OR REPLACE FUNCTION util.mask_name(p_full_name text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
    -- Jonas Petraitis -> J. P.
    SELECT CASE WHEN p_full_name IS NULL OR btrim(p_full_name) = '' THEN NULL ELSE
        (SELECT string_agg(left(w, 1) || '.', ' ' ORDER BY ord)
         FROM regexp_split_to_table(btrim(p_full_name), '\s+') WITH ORDINALITY AS t(w, ord))
    END
$$;

CREATE OR REPLACE FUNCTION util.mask_email(p_email text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
    SELECT NULL::text   -- fully hidden
$$;

CREATE OR REPLACE FUNCTION util.mask_phone(p_phone text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
    SELECT NULL::text   -- fully hidden
$$;

COMMENT ON FUNCTION util.mask_name(text)  IS 'Masks a person''s name to initials, e.g. J. P. (one masking rule, STAGE_7_PLAN 14.7).';
COMMENT ON FUNCTION util.mask_email(text) IS 'An e-mail address is fully hidden from roles without access to personal data (one masking rule): always NULL.';
COMMENT ON FUNCTION util.mask_phone(text) IS 'A phone number is fully hidden from roles without access to personal data (one masking rule): always NULL.';
