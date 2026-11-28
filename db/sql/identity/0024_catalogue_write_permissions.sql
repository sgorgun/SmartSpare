-- =============================================================================
-- Identity 0024 — the write permissions of positions, employees and roles checked in the database too (#232, ADR 0028).
-- The endpoints required Organisation.Position.*, Organisation.Employee.* and Organisation.Role.Edit, but app_admin
-- could write the tables directly. These tables carry rights (a position's role templates, a role's permissions), so
-- the database now requires the same permissions through util.trg_require_write_permission (platform/0010):
--   * iam.position: .Create, .Edit, .Archive; its role templates (iam.position_role) are written when a position is
--     created or changed, so either Organisation.Position.Create or .Edit;
--   * iam.employee: .Create, .Edit, .Archive (iam.anonymise_employee runs as the owner and stays as it is);
--   * iam.role and iam.role_permission: Organisation.Role.Edit.
-- =============================================================================

CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON iam.position
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Organisation.Position.Create', 'Organisation.Position.Edit', 'Organisation.Position.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON iam.position_role
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Organisation.Position.Create|Organisation.Position.Edit', 'Organisation.Position.Create|Organisation.Position.Edit',
        'Organisation.Position.Create|Organisation.Position.Edit');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON iam.employee
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Organisation.Employee.Create', 'Organisation.Employee.Edit', 'Organisation.Employee.Archive');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON iam.role
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Organisation.Role.Edit', 'Organisation.Role.Edit', 'Organisation.Role.Edit');
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON iam.role_permission
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Organisation.Role.Edit', 'Organisation.Role.Edit', 'Organisation.Role.Edit');
