-- =============================================================================
-- Procurement 0011 — responsible employees of suppliers (STAGE_7_PLAN 3.7, PR 7k4a), the shared pattern for the fifth
-- record kind. Audited like the others; its roles (BUYER, ACCOUNT_MANAGER) grant no rights, so a change needs
-- Procurement.Supplier.Edit, which util.trg_require_write_permission (#232) checks in the database too.
-- =============================================================================

CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON procurement.supplier_responsible
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.supplier_responsible
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');

GRANT SELECT ON procurement.supplier_responsible TO app_read;
GRANT INSERT, DELETE ON procurement.supplier_responsible TO app_write;
GRANT USAGE ON SEQUENCE procurement.supplier_responsible_id_seq TO app_write;
