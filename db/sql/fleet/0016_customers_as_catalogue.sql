-- =============================================================================
-- Fleet 0016 — customers on the shared catalogue mechanism, their names as personal data (PR 7l1b; STAGE_7_PLAN 3.5
-- and 14.5; ADR 0025).
-- Migration CustomersAsCatalogue adds name, kind, anonymised_at and the archive columns (EF), runs this script, then
-- adds the CHECKs and drops is_active, which no SQL object reads. This script:
--   * backfills: a customer without a name is named after its code (the pseudonymised V016 rows had none), and a
--     deactivated customer is archived as of its creation;
--   * adds the updated_at and audit triggers and registers the table for record history; the audit trail leaves the
--     name and the ERP hash out, as no event carries them, so anonymisation leaves nothing behind in the audit trail,
--     an outbox or an inbox;
--   * the name is personal data:
--       - app_read (reporting) reads every column but name and erp_ref_hash; the logins that host Fleet read the whole
--         row through app_write;
--       - fleet.v_customer shows the name masked (util.mask_name, the rule the API applies) to a session without
--         Fleet.Customer.ViewPersonalData, and unmasked with it: the database side of the API's masking;
--       - a session without that permission cannot write a customer (insert or change; archive and restore are
--         allowed), the database side of the API's refusal (SS301): a masked name sent back would overwrite the real one;
--       - fleet.anonymise_customer(id) erases a private farmer's name and ERP hash (a company's name is not personal
--         data, SS504; plan section 6) and needs Fleet.Customer.Anonymise; an anonymised customer is never changed
--         again except by archiving or restoring it (SS503);
--   * refuses customer writes without the catalogue permissions (util.trg_require_write_permission, #232); the code is
--     fixed for everyone (no application role may update it, 42501);
--   * refuses an archived regional hub (SS500, from Fleet's warehouse copy, ADR 0029);
--   * fleet.customer_archive_reasons(id) lists what still uses a customer, in the API's words; the API guard and the
--     trigger both call it (SS501): active machines.
-- =============================================================================

UPDATE fleet.customer SET name = 'Customer ' || customer_code WHERE name = '';
ALTER TABLE fleet.customer ALTER COLUMN name DROP DEFAULT;
UPDATE fleet.customer SET is_archived = true, archived_at = created_at WHERE NOT is_active;

CREATE TRIGGER trg_customer_updated_at BEFORE UPDATE ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit('name', 'erp_ref_hash');
INSERT INTO audit.history_table (table_name) VALUES ('fleet.customer') ON CONFLICT DO NOTHING;

-- ---------------------------------------------------------------------------
-- Grants: the name is personal data
-- ---------------------------------------------------------------------------
REVOKE SELECT ON fleet.customer FROM app_read;
GRANT SELECT (id, customer_code, region_warehouse_id, farm_size_ha, created_at, kind, anonymised_at, is_archived, archived_at,
              archived_by, updated_at) ON fleet.customer TO app_read;
GRANT SELECT ON fleet.customer TO app_write;
GRANT UPDATE (name, kind, region_warehouse_id, farm_size_ha, is_archived, archived_at, archived_by, updated_at) ON fleet.customer TO app_write;

CREATE FUNCTION fleet.sees_customer_personal_data() RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT 'Fleet.Customer.ViewPersonalData' = ANY (util.current_app_permissions())
$$;
COMMENT ON FUNCTION fleet.sees_customer_personal_data() IS
    'Whether the session holds Fleet.Customer.ViewPersonalData (plan 14.5); fleet.v_customer masks the name otherwise.';
REVOKE EXECUTE ON FUNCTION fleet.sees_customer_personal_data() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION fleet.sees_customer_personal_data() TO app_read;

CREATE VIEW fleet.v_customer WITH (security_barrier) AS
SELECT c.id, c.customer_code,
       CASE WHEN fleet.sees_customer_personal_data() THEN c.name::text ELSE util.mask_name(c.name) END AS name,
       NOT fleet.sees_customer_personal_data() AS name_masked,
       c.kind, c.region_warehouse_id, c.farm_size_ha, c.anonymised_at, c.is_archived
FROM fleet.customer c;
COMMENT ON VIEW fleet.v_customer IS
    'Customers with the name masked (util.mask_name) unless the session holds Fleet.Customer.ViewPersonalData (STAGE_7_PLAN 14.5).';
GRANT SELECT ON fleet.v_customer TO app_read;

-- ---------------------------------------------------------------------------
-- Permissions in the database (#232, plan 14.5)
-- ---------------------------------------------------------------------------
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Fleet.Customer.Create', 'Fleet.Customer.Edit', 'Fleet.Customer.Archive');

CREATE FUNCTION fleet.trg_customer_personal_data() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND OLD.anonymised_at IS NOT NULL
       AND (to_jsonb(NEW) - ARRAY['is_archived', 'archived_at', 'archived_by', 'updated_at'])
           IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['is_archived', 'archived_at', 'archived_by', 'updated_at']) THEN
        RAISE EXCEPTION 'Customer % was anonymised and cannot be changed', OLD.customer_code USING ERRCODE = 'SS503';
    END IF;
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;   -- migrations, the demo seed, test setup and fleet.anonymise_customer run as the table owner
    END IF;
    IF TG_OP = 'INSERT' OR NEW.is_archived IS NOT DISTINCT FROM OLD.is_archived THEN
        PERFORM util.require_any_permission(TG_ARGV[0]);   -- the personal-data permission
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_customer_personal_data() IS
    'Customers: an insert or change (not an archive or restore) needs the personal-data permission given as the trigger''s argument (SS301), so a masked name is never written back; an anonymised customer is only archived or restored (SS503). The table owner is exempt from the permission.';
CREATE TRIGGER trg_customer_personal_data BEFORE INSERT OR UPDATE ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_customer_personal_data('Fleet.Customer.ViewPersonalData');

-- ---------------------------------------------------------------------------
-- Regional hub (ADR 0029)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.trg_customer_region_hub_not_archived() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF TG_OP = 'INSERT' OR NEW.region_warehouse_id IS DISTINCT FROM OLD.region_warehouse_id THEN
        PERFORM fleet.require_hub_not_archived(NEW.region_warehouse_id, 'regional hub');
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER trg_customer_region_hub_not_archived
    BEFORE INSERT OR UPDATE OF region_warehouse_id ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_customer_region_hub_not_archived();
COMMENT ON TRIGGER trg_customer_region_hub_not_archived ON fleet.customer IS
    'A customer cannot be created with, or moved to, an archived regional hub (SS500, ADR 0029).';

-- ---------------------------------------------------------------------------
-- Archive guard
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.customer_archive_reasons(p_customer_id bigint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM fleet.machine m WHERE m.customer_id = p_customer_id AND m.status = 'active';
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active machine(s)', v_count);
    END IF;
    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION fleet.customer_archive_reasons(bigint) IS
    'What still uses a customer, in the API''s words; empty when it may be archived. Used by the API guard and trg_customer_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION fleet.customer_archive_reasons(bigint) TO app_read;

CREATE FUNCTION fleet.trg_customer_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := fleet.customer_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Customer % cannot be archived: %', NEW.customer_code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION fleet.trg_customer_catalogue_guard() IS
    'Customers: archiving is refused while fleet.customer_archive_reasons lists anything (SS501 with every reason).';
CREATE TRIGGER trg_customer_catalogue_guard BEFORE UPDATE OF is_archived ON fleet.customer
    FOR EACH ROW EXECUTE FUNCTION fleet.trg_customer_catalogue_guard();

-- ---------------------------------------------------------------------------
-- Anonymisation (GDPR Art. 17, plan 14.5)
-- ---------------------------------------------------------------------------
CREATE FUNCTION fleet.anonymise_customer(p_customer_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_user uuid := util.require_permission('Fleet.Customer.Anonymise');
    v_kind text;
BEGIN
    SELECT kind INTO v_kind FROM fleet.customer WHERE id = p_customer_id;
    IF v_kind = 'company' THEN
        RAISE EXCEPTION 'Customer % is a company: only a private farmer''s personal data is anonymised', p_customer_id USING ERRCODE = 'SS504';
    END IF;
    PERFORM set_config('app.reason', 'gdpr:anonymise-customer', true);
    UPDATE fleet.customer
       SET name = 'Anonymised Customer', erp_ref_hash = NULL, anonymised_at = now()
     WHERE id = p_customer_id AND anonymised_at IS NULL;
    IF NOT FOUND AND NOT EXISTS (SELECT 1 FROM fleet.customer WHERE id = p_customer_id) THEN
        RAISE EXCEPTION 'Customer % not found', p_customer_id USING ERRCODE = 'no_data_found';
    END IF;
END $$;
COMMENT ON FUNCTION fleet.anonymise_customer(bigint) IS
    'GDPR Art. 17: erases a private farmer''s name and ERP hash (the row, its code and its machines stay for history); a company is refused (SS504); idempotent. Needs Fleet.Customer.Anonymise.';
REVOKE EXECUTE ON FUNCTION fleet.anonymise_customer(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION fleet.anonymise_customer(bigint) TO app_write;
