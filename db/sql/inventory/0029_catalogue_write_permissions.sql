-- =============================================================================
-- Inventory 0029 — the write permissions of the Inventory catalogues checked in the database too (#232, ADR 0028).
-- The third "API checked, DB didn't" finding of stage 7 (after #186 and #210): the endpoints required
-- Inventory.<Catalogue>.Create, .Edit and .Archive, the tables only app_write or app_admin grants. Each catalogue table
-- now carries util.trg_require_write_permission (platform/0010) with its three permissions; routes are maintained
-- with Inventory.Warehouse.Edit, like their endpoints. A parts import writes catalog.part as the importing user, so it
-- needs Inventory.Part.Create and .Edit as well (the default holders of Inventory.Import.Run hold both).
-- =============================================================================

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON inventory.adjustment_reason
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Inventory.AdjustmentReason.Create', 'Inventory.AdjustmentReason.Edit', 'Inventory.AdjustmentReason.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON catalog.brand
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Inventory.Brand.Create', 'Inventory.Brand.Edit', 'Inventory.Brand.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON catalog.manufacturer
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Inventory.Manufacturer.Create', 'Inventory.Manufacturer.Edit', 'Inventory.Manufacturer.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON catalog.part
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Inventory.Part.Create', 'Inventory.Part.Edit', 'Inventory.Part.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON inventory.warehouse
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Inventory.Warehouse.Create', 'Inventory.Warehouse.Edit', 'Inventory.Warehouse.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON inventory.warehouse_route
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Inventory.Warehouse.Edit', 'Inventory.Warehouse.Edit', 'Inventory.Warehouse.Edit');
