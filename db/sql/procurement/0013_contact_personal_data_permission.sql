-- =============================================================================
-- Procurement 0013 — writing a supplier contact needs the personal-data permission (product owner, 29 November 2026;
-- STAGE_7_PLAN 14.7).
-- Contact persons are masked by the one masking rule for a caller without Procurement.Supplier.ViewPersonalData (the
-- API; procurement.v_supplier_contact_masked for app_read, which follows util.mask_* since platform/0011). Adding or
-- changing a contact also needs that permission, besides Procurement.Supplier.Edit (util.trg_require_write_permission,
-- procurement/0008), so a masked contact is never written back: the database twin of the API's refusal (SS301). The
-- table owner is exempt (migrations, the demo seed, procurement.anonymise_supplier_contact).
-- =============================================================================

CREATE FUNCTION procurement.trg_contact_personal_data() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    PERFORM util.require_any_permission(TG_ARGV[0]);   -- the personal-data permission
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_contact_personal_data() IS
    'Supplier contacts: an insert or change needs the personal-data permission given as the trigger''s argument (SS301), so a masked contact is never written back; the table owner is exempt.';
CREATE TRIGGER trg_contact_personal_data BEFORE INSERT OR UPDATE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_contact_personal_data('Procurement.Supplier.ViewPersonalData');
