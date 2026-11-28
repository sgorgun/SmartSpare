-- =============================================================================
-- Procurement 0007 — suppliers on the shared catalogue mechanism, their contact persons and Procurement's copies
-- (PR 7k2; ADR 0025, 0029 amendment 2, 0030 decisions 5 to 7).
-- Migration SuppliersAsCatalogue adds the archive columns, procurement.supplier_contact and the two copies (EF), runs
-- this script and then drops supplier.is_active, which no SQL object reads. This script:
--   * backfills the archive columns from is_active (a deactivated supplier is archived as of its creation);
--   * adds the audit trigger to suppliers and registers them for record history;
--   * refuses supplier and contact writes without the catalogue permission (Procurement.Supplier.Create, .Edit,
--     .Archive), so the separation of duties of ADR 0030 decision 6 holds in the database too (SS301); the table owner
--     (migrations, the demo seed, test setup) is exempt;
--   * procurement.supplier_archive_reasons(id) lists what still uses a supplier, in the API's words; the API guard and
--     the trigger both call it (SS501): open purchase orders (draft, pending approval, approved) and parts it is the
--     primary supplier of that are active in the catalogue (procurement.part_snapshot);
--   * contact persons are personal data: the audit trail leaves their personal columns out, no event carries them, and
--     procurement.anonymise_supplier_contact(id) erases them; an anonymised contact is never changed again (SS503);
--   * procurement.apply_parts and procurement.apply_employees are the only write paths of the two copies (newest event
--     wins), executable only by the logins that host the Procurement module.
-- =============================================================================

UPDATE procurement.supplier SET is_archived = true, archived_at = created_at WHERE NOT is_active;

CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON procurement.supplier
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
INSERT INTO audit.history_table (table_name) VALUES ('procurement.supplier') ON CONFLICT DO NOTHING;

-- ---------------------------------------------------------------------------
-- Permissions in the database (ADR 0028, 0030 decision 6)
-- ---------------------------------------------------------------------------
CREATE FUNCTION procurement.trg_supplier_permission() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF util.current_app_user() IS NULL
       OR pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;   -- migrations, the demo seed and test setup run as the table owner
    END IF;
    -- TG_ARGV: the permission to create, to change and to archive (a table without is_archived never archives).
    IF TG_OP = 'INSERT' THEN
        PERFORM util.require_permission(TG_ARGV[0]);
    ELSIF to_jsonb(NEW) -> 'is_archived' IS DISTINCT FROM to_jsonb(OLD) -> 'is_archived' THEN
        PERFORM util.require_permission(TG_ARGV[2]);
    ELSE
        PERFORM util.require_permission(TG_ARGV[1]);
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_permission() IS
    'Row trigger: an insert, change or archive needs the permission given as the trigger''s first, second or third argument (SS301, ADR 0030 decision 6); the table owner is exempt.';

CREATE TRIGGER trg_supplier_permission BEFORE INSERT OR UPDATE ON procurement.supplier
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_permission('Procurement.Supplier.Create', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Archive');

-- ---------------------------------------------------------------------------
-- Archive guard (ADR 0030 decision 5)
-- ---------------------------------------------------------------------------
CREATE FUNCTION procurement.supplier_archive_reasons(p_supplier_id integer) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM procurement.purchase_order po
     WHERE po.supplier_id = p_supplier_id AND po.status IN ('draft', 'pending_approval', 'approved');
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s open purchase order(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM procurement.supplier_part sp
      JOIN procurement.part_snapshot p ON p.part_id = sp.part_id AND p.is_active
     WHERE sp.supplier_id = p_supplier_id AND sp.is_preferred;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('the primary supplier of %s active part(s); choose another primary supplier first', v_count);
    END IF;

    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION procurement.supplier_archive_reasons(integer) IS
    'What still uses a supplier, in the API''s words; empty when it may be archived. Used by the API guard and trg_supplier_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION procurement.supplier_archive_reasons(integer) TO app_read;

CREATE FUNCTION procurement.trg_supplier_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := procurement.supplier_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Supplier % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_catalogue_guard() IS
    'Suppliers: archiving is refused while procurement.supplier_archive_reasons lists anything (SS501 with every reason).';

CREATE TRIGGER trg_supplier_catalogue_guard BEFORE UPDATE OF is_archived ON procurement.supplier
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_catalogue_guard();

-- ---------------------------------------------------------------------------
-- Contact persons: personal data (ADR 0030 decision 7)
-- ---------------------------------------------------------------------------
GRANT SELECT ON procurement.supplier_contact TO app_read;
GRANT INSERT ON procurement.supplier_contact TO app_write;
GRANT UPDATE (full_name, job_title, email, phone, note, updated_at) ON procurement.supplier_contact TO app_write;

CREATE TRIGGER trg_supplier_contact_updated_at BEFORE UPDATE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_supplier_permission BEFORE INSERT OR UPDATE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_permission('Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit('full_name', 'job_title', 'email', 'phone', 'note');

CREATE FUNCTION procurement.trg_supplier_contact_anonymised() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF OLD.anonymised_at IS NOT NULL THEN
        RAISE EXCEPTION 'Contact % was anonymised and cannot be changed', OLD.id USING ERRCODE = 'SS503';
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_contact_anonymised() IS
    'An anonymised supplier contact is never changed again (SS503).';
CREATE TRIGGER trg_supplier_contact_anonymised BEFORE UPDATE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_contact_anonymised();

CREATE FUNCTION procurement.anonymise_supplier_contact(p_contact_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Procurement.Supplier.Edit');
BEGIN
    PERFORM set_config('app.reason', 'gdpr:anonymise-supplier-contact', true);
    UPDATE procurement.supplier_contact
       SET full_name = 'Anonymised Contact', job_title = NULL, email = NULL, phone = NULL, note = NULL, anonymised_at = now()
     WHERE id = p_contact_id AND anonymised_at IS NULL;
    IF NOT FOUND AND NOT EXISTS (SELECT 1 FROM procurement.supplier_contact WHERE id = p_contact_id) THEN
        RAISE EXCEPTION 'Supplier contact % not found', p_contact_id USING ERRCODE = 'no_data_found';
    END IF;
END $$;
COMMENT ON FUNCTION procurement.anonymise_supplier_contact(bigint) IS
    'GDPR Art. 17: erases the personal data of a supplier contact (the row stays for history); idempotent. Needs Procurement.Supplier.Edit.';
REVOKE EXECUTE ON FUNCTION procurement.anonymise_supplier_contact(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.anonymise_supplier_contact(bigint) TO app_write;

-- ---------------------------------------------------------------------------
-- Procurement's read-only copies (ADR 0029 amendment 2, ADR 0030)
-- ---------------------------------------------------------------------------
GRANT SELECT ON procurement.part_snapshot, procurement.employee_snapshot TO app_read, app_ml;

CREATE FUNCTION procurement.apply_parts(
    p_occurred_at timestamptz, p_ids bigint[], p_brands text[], p_oems text[], p_descriptions text[], p_active boolean[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO procurement.part_snapshot AS s (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at, updated_at)
    SELECT x.part_id, x.brand_code, x.oem_part_number, x.description, x.is_active, p_occurred_at, now()
    FROM unnest(p_ids, p_brands, p_oems, p_descriptions, p_active) AS x (part_id, brand_code, oem_part_number, description, is_active)
    ON CONFLICT (part_id) DO UPDATE
       SET brand_code = EXCLUDED.brand_code, oem_part_number = EXCLUDED.oem_part_number, description = EXCLUDED.description,
           is_active = EXCLUDED.is_active, source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION procurement.apply_parts(timestamptz, bigint[], text[], text[], text[], boolean[]) IS
    'Applies one PartCatalogChanged to the part copy, newest event wins; the only write path of procurement.part_snapshot.';

CREATE FUNCTION procurement.apply_employees(
    p_occurred_at timestamptz, p_ids uuid[], p_codes text[], p_names text[], p_active boolean[], p_accounts uuid[]) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO procurement.employee_snapshot AS s (employee_id, code, display_name, is_active, account_id, source_occurred_at, updated_at)
    SELECT x.employee_id, x.code, x.display_name, x.is_active, x.account_id, p_occurred_at, now()
    FROM unnest(p_ids, p_codes, p_names, p_active, p_accounts) AS x (employee_id, code, display_name, is_active, account_id)
    ON CONFLICT (employee_id) DO UPDATE
       SET code = EXCLUDED.code, display_name = EXCLUDED.display_name, is_active = EXCLUDED.is_active, account_id = EXCLUDED.account_id,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION procurement.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) IS
    'Applies one EmployeeDirectoryChanged to the employee copy, newest event wins; the only write path of procurement.employee_snapshot.';

REVOKE EXECUTE ON FUNCTION procurement.apply_parts(timestamptz, bigint[], text[], text[], text[], boolean[]) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION procurement.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.apply_parts(timestamptz, bigint[], text[], text[], text[], boolean[]) TO smartspare_api, smartspare_procurement;
GRANT EXECUTE ON FUNCTION procurement.apply_employees(timestamptz, uuid[], text[], text[], boolean[], uuid[]) TO smartspare_api, smartspare_procurement;
