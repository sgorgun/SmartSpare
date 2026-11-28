-- =============================================================================
-- Procurement 0009 — part suppliers and their prices maintained through the API (PR 7k3a, ADR 0030 decisions 1 and 3).
-- Migration PartSuppliers adds the archive columns of procurement.supplier_part (EF) and the partial unique index on
-- one active primary per part, then runs this script, which repeats every API rule in the database:
--   * writes need Procurement.Supplier.Edit (util.trg_require_write_permission, #232) on part suppliers and prices;
--   * a new or primary part supplier needs an active supplier and a part that is not archived in Procurement's copy
--     (SS500); archiving a part supplier is refused while open purchase-order lines order the part from that supplier
--     (procurement.supplier_part_archive_reasons, shared with the API, SS501);
--   * a price never starts in the past for an application user (it would change what the price was on a past day,
--     SS503) and is never added to an archived part supplier (SS500); the table owner (seed, tests) is exempt;
--   * a purchase-order line refuses an archived part supplier (SS500).
-- =============================================================================

INSERT INTO audit.history_table (table_name) VALUES ('procurement.supplier_part') ON CONFLICT DO NOTHING;

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.supplier_part
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.supplier_price
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');

CREATE FUNCTION procurement.supplier_part_archive_reasons(p_supplier_part_id bigint) RETURNS text[]
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[] := '{}';
    v_count   bigint;
BEGIN
    SELECT count(DISTINCT po.id) INTO v_count
      FROM procurement.supplier_part sp
      JOIN procurement.purchase_order po ON po.supplier_id = sp.supplier_id AND po.status IN ('draft', 'pending_approval', 'approved')
      JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id AND l.part_id = sp.part_id
     WHERE sp.id = p_supplier_part_id;
    IF v_count > 0 THEN
        v_reasons := v_reasons || format('ordered on %s open purchase order(s)', v_count);
    END IF;
    RETURN v_reasons;
END $$;
COMMENT ON FUNCTION procurement.supplier_part_archive_reasons(bigint) IS
    'What still uses a part supplier, in the API''s words; empty when it may be archived. Used by the API guard and trg_supplier_part_guard (SS501).';
GRANT EXECUTE ON FUNCTION procurement.supplier_part_archive_reasons(bigint) TO app_read;

CREATE FUNCTION procurement.trg_supplier_part_guard() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_reasons text[];
BEGIN
    IF TG_OP = 'INSERT' OR (NEW.is_preferred AND NOT OLD.is_preferred) THEN
        IF EXISTS (SELECT 1 FROM procurement.supplier s WHERE s.id = NEW.supplier_id AND s.is_archived) THEN
            RAISE EXCEPTION 'Supplier % is archived', NEW.supplier_id USING ERRCODE = 'SS500';
        END IF;
        IF EXISTS (SELECT 1 FROM procurement.part_snapshot p WHERE p.part_id = NEW.part_id AND NOT p.is_active) THEN
            RAISE EXCEPTION 'Part % is archived', NEW.part_id USING ERRCODE = 'SS500';
        END IF;
    END IF;
    IF TG_OP = 'UPDATE' AND NEW.is_archived AND NOT OLD.is_archived THEN
        v_reasons := procurement.supplier_part_archive_reasons(NEW.id);
        IF cardinality(v_reasons) > 0 THEN
            RAISE EXCEPTION 'Part supplier % cannot be archived: %', NEW.id, array_to_string(v_reasons, '; ') USING ERRCODE = 'SS501';
        END IF;
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_part_guard() IS
    'Part suppliers: a new or primary one needs an active supplier and part (SS500); archiving is refused while procurement.supplier_part_archive_reasons lists anything (SS501).';

CREATE TRIGGER trg_supplier_part_guard BEFORE INSERT OR UPDATE OF is_preferred, is_archived ON procurement.supplier_part
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_part_guard();

CREATE FUNCTION procurement.trg_supplier_price_new() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM procurement.supplier_part sp WHERE sp.id = NEW.supplier_part_id AND sp.is_archived) THEN
        RAISE EXCEPTION 'Part supplier % is archived', NEW.supplier_part_id USING ERRCODE = 'SS500';
    END IF;
    IF NEW.valid_from < current_date
       AND NOT pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RAISE EXCEPTION 'A price starts today or later (asked: %); the price of a past day never changes', NEW.valid_from USING ERRCODE = 'SS503';
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_price_new() IS
    'A new price starts today or later (SS503; the table owner, i.e. seed and tests, may back-date) and never on an archived part supplier (SS500).';

CREATE TRIGGER trg_supplier_price_new BEFORE INSERT ON procurement.supplier_price
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_price_new();

-- procurement.trg_po_line_validate, as in procurement/0006, refusing an archived part supplier.
CREATE OR REPLACE FUNCTION procurement.trg_po_line_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_po    procurement.purchase_order;
    v_sp    procurement.supplier_part;
    v_price procurement.supplier_price;
BEGIN
    SELECT * INTO v_po FROM procurement.purchase_order
    WHERE id = coalesce(NEW.purchase_order_id, OLD.purchase_order_id);

    IF v_po.status NOT IN ('draft', 'pending_approval') THEN
        RAISE EXCEPTION 'Lines of purchase order % (%) cannot be changed', v_po.number, v_po.status USING ERRCODE = 'SS300';
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;

    SELECT * INTO v_sp FROM procurement.supplier_part WHERE supplier_id = v_po.supplier_id AND part_id = NEW.part_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Part % is not offered by supplier %', NEW.part_id, v_po.supplier_id USING ERRCODE = 'SS401';
    END IF;
    IF v_sp.is_archived THEN
        RAISE EXCEPTION 'Supplier % no longer offers part % (archived)', v_po.supplier_id, NEW.part_id USING ERRCODE = 'SS500';
    END IF;
    IF NEW.quantity < v_sp.moq OR mod(NEW.quantity, v_sp.pack_size) <> 0 THEN
        RAISE EXCEPTION 'Quantity % violates supplier conditions (MOQ %, pack size %)', NEW.quantity, v_sp.moq, v_sp.pack_size
              USING ERRCODE = 'SS400',
                    HINT = format('Nearest valid quantity: %s', ceil(greatest(NEW.quantity, v_sp.moq) / v_sp.pack_size) * v_sp.pack_size);
    END IF;
    IF NEW.unit_price IS NULL THEN   -- default price: the price in effect today, in the order's currency (ADR 0030)
        v_price := procurement.price_at(v_sp.id, current_date);
        IF v_price.id IS NULL OR v_price.currency_code <> v_po.currency_code THEN
            RAISE EXCEPTION 'No valid price of supplier % for part % on % in %', v_po.supplier_id, NEW.part_id, current_date, v_po.currency_code
                USING ERRCODE = 'SS402';
        END IF;
        NEW.unit_price := v_price.unit_price;
    END IF;
    RETURN NEW;
END $$;
