-- =============================================================================
-- Procurement 0008 — suppliers on the shared write-permission trigger (#232).
-- procurement/0007 checked supplier and contact writes with its own trigger, which let a session without an
-- application user through ("no session user, so allowed"). Both tables now use util.trg_require_write_permission
-- (platform/0010), where only the table owner is exempt, and the module's own function goes.
-- =============================================================================

DROP TRIGGER trg_supplier_permission ON procurement.supplier;
DROP TRIGGER trg_supplier_permission ON procurement.supplier_contact;
DROP FUNCTION procurement.trg_supplier_permission();

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.supplier
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Procurement.Supplier.Create', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.supplier_contact
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');
