-- =============================================================================
-- Procurement 0006 — prices as an append-only history (ADR 0030, STAGE_7_PLAN 14.3 item 13, PR 7k1).
-- Migration PriceHistory adds valid_from, currency_code and the audit columns (EF), runs this script, drops the
-- daterange column of V016 and creates the unique index on (supplier_part_id, valid_from). This script:
--   * backfills valid_from = lower(valid_during) and the currency from the supplier, so no row is lost;
--   * drops the EXCLUDE constraint of the daterange model;
--   * references ref.currency from prices, suppliers and purchase orders (ISO 4217, no conversion);
--   * makes prices immutable: no UPDATE ever, and no DELETE of a price already in effect (SS503); a future price not
--     yet in effect may be withdrawn. app_write keeps INSERT and DELETE only;
--   * procurement.price_at(supplier_part_id, date): the row with the latest valid_from on or before the date;
--   * trg_po_line_validate (as in procurement/0002) takes the default line price from price_at and only in the order's
--     currency (SS402 otherwise), so a later price never changes an existing line.
-- =============================================================================

UPDATE procurement.supplier_price p
   SET valid_from = lower(p.valid_during), currency_code = s.currency_code
  FROM procurement.supplier_part sp
  JOIN procurement.supplier s ON s.id = sp.supplier_id
 WHERE sp.id = p.supplier_part_id;

ALTER TABLE procurement.supplier_price DROP CONSTRAINT ex_supplier_price_no_overlap;

ALTER TABLE procurement.supplier_price
    ADD CONSTRAINT fk_supplier_price_currency FOREIGN KEY (currency_code) REFERENCES ref.currency (code);
ALTER TABLE procurement.supplier
    ADD CONSTRAINT fk_supplier_currency FOREIGN KEY (currency_code) REFERENCES ref.currency (code);
ALTER TABLE procurement.purchase_order
    ADD CONSTRAINT fk_purchase_order_currency FOREIGN KEY (currency_code) REFERENCES ref.currency (code);

REVOKE UPDATE ON procurement.supplier_price FROM app_write;

CREATE FUNCTION procurement.trg_supplier_price_immutable() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        RAISE EXCEPTION 'A price is never changed: enter a new price with a later valid_from' USING ERRCODE = 'SS503';
    END IF;
    IF OLD.valid_from <= current_date THEN
        RAISE EXCEPTION 'A price in effect since % cannot be removed; enter a new price with a later valid_from', OLD.valid_from
            USING ERRCODE = 'SS503';
    END IF;
    RETURN OLD;
END $$;
COMMENT ON FUNCTION procurement.trg_supplier_price_immutable() IS
    'Prices are immutable (ADR 0030): no UPDATE, no DELETE of a price in effect (SS503); a future price may be withdrawn.';

CREATE TRIGGER trg_supplier_price_immutable BEFORE UPDATE OR DELETE ON procurement.supplier_price
    FOR EACH ROW EXECUTE FUNCTION procurement.trg_supplier_price_immutable();

CREATE FUNCTION procurement.price_at(p_supplier_part_id bigint, p_date date) RETURNS procurement.supplier_price
LANGUAGE sql STABLE SET search_path = pg_catalog, pg_temp AS $$
    SELECT p.* FROM procurement.supplier_price p
    WHERE p.supplier_part_id = p_supplier_part_id AND p.valid_from <= p_date
    ORDER BY p.valid_from DESC
    LIMIT 1
$$;
COMMENT ON FUNCTION procurement.price_at(bigint, date) IS
    'The price of a supplier-part at a date: the row with the latest valid_from on or before it (ADR 0030); NULL if none.';
GRANT EXECUTE ON FUNCTION procurement.price_at(bigint, date) TO app_read;

-- procurement.trg_po_line_validate, as in procurement/0002, with the default price from price_at in the order's currency.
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
