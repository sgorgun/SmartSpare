-- =============================================================================
-- Inventory 0038 — database twins of the brand and manufacturer archive guards (#315, STAGE_7_PLAN 12.1 and 14.20).
-- Every API guard has a database twin. Brands and manufacturers were the exception: archiving one with active parts or
-- responsible employees was refused only by the C# guards, and the database accepted is_archived = true.
-- As for warehouses (0027), one function per table lists what still uses the record, in the API's words; the API
-- guard and the trigger both call it, so they refuse for the same reasons (SS501):
--   * catalog.brand_archive_reasons(id): active parts of the brand, responsible employees of the brand;
--   * catalog.manufacturer_archive_reasons(id): active parts of the manufacturer, its responsible employees.
-- =============================================================================

CREATE FUNCTION catalog.brand_archive_reasons(p_brand_id smallint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM catalog.part p WHERE p.brand_id = p_brand_id AND NOT p.is_archived;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active part(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM catalog.brand_responsible r WHERE r.brand_id = p_brand_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s responsible employee(s); remove them on the Responsibilities page first', v_count);
    END IF;

    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION catalog.brand_archive_reasons(smallint) IS
    'What still uses a brand, in the API''s words; empty when it may be archived. Used by the API guard and trg_brand_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION catalog.brand_archive_reasons(smallint) TO app_read;

CREATE FUNCTION catalog.manufacturer_archive_reasons(p_manufacturer_id smallint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(*) INTO v_count FROM catalog.part p WHERE p.manufacturer_id = p_manufacturer_id AND NOT p.is_archived;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s active part(s)', v_count);
    END IF;

    SELECT count(*) INTO v_count FROM catalog.manufacturer_responsible r WHERE r.manufacturer_id = p_manufacturer_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('%s responsible employee(s); remove them first', v_count);
    END IF;

    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION catalog.manufacturer_archive_reasons(smallint) IS
    'What still uses a manufacturer, in the API''s words; empty when it may be archived. Used by the API guard and trg_manufacturer_catalogue_guard (SS501).';
GRANT EXECUTE ON FUNCTION catalog.manufacturer_archive_reasons(smallint) TO app_read;

CREATE FUNCTION catalog.trg_brand_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := catalog.brand_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Brand % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION catalog.trg_brand_catalogue_guard() IS
    'Brands: archiving is refused while catalog.brand_archive_reasons lists anything (SS501 with every reason).';

CREATE TRIGGER trg_brand_catalogue_guard BEFORE UPDATE OF is_archived ON catalog.brand
    FOR EACH ROW EXECUTE FUNCTION catalog.trg_brand_catalogue_guard();

CREATE FUNCTION catalog.trg_manufacturer_catalogue_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := catalog.manufacturer_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Manufacturer % cannot be archived: %', NEW.code, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION catalog.trg_manufacturer_catalogue_guard() IS
    'Manufacturers: archiving is refused while catalog.manufacturer_archive_reasons lists anything (SS501 with every reason).';

CREATE TRIGGER trg_manufacturer_catalogue_guard BEFORE UPDATE OF is_archived ON catalog.manufacturer
    FOR EACH ROW EXECUTE FUNCTION catalog.trg_manufacturer_catalogue_guard();
