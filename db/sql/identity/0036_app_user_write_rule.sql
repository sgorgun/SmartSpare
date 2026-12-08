-- =============================================================================
-- Identity 0036 — the database twin of the account rules (migration AppUserWriteRule, STAGE_9_PLAN 8 R7, #520).
-- Rights come from the employee an account belongs to (ADR 0026, 0028). The API login (smartspare_api) may SET ROLE
-- app_admin, which inserts and updates every column of iam.app_user, and app_write itself updates the password hash, the
-- security stamp and the lockout counters of any row; no trigger checked a permission. So anything running SQL as the API
-- could relink an account to an administrator's employee, or set another user's password: a privilege escalation through
-- the application's own database role. The row trigger below is the twin:
--   * an account's identity (employee_id, user_name) never changes through the application (anonymisation runs as the
--     owner, in iam.anonymise_user);
--   * a new account, and a change of is_active or anonymised_at, need user administration (TG_ARGV[0], TG_ARGV[1]);
--   * the password hash, the security stamp and the lockout counters change only on the session user's own row (sign-in
--     and self-service run as that user, ADR 0024) or with user administration (reset, unlock, deactivate, a rights
--     change that rotates the stamp).
-- The table owner (migrations, the SECURITY DEFINER functions, T001, test setup) is exempt. SS301 for every refusal.
-- =============================================================================

CREATE FUNCTION iam.trg_app_user_write_rule() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_create text := TG_ARGV[0];
    v_administer text := TG_ARGV[1];
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN NEW;
    END IF;
    IF TG_OP = 'INSERT' THEN
        PERFORM util.require_any_permission(v_create);
        RETURN NEW;
    END IF;
    IF NEW.employee_id IS DISTINCT FROM OLD.employee_id OR NEW.user_name IS DISTINCT FROM OLD.user_name THEN
        RAISE EXCEPTION 'An account''s employee and user name never change through the application' USING ERRCODE = 'SS301';
    END IF;
    IF NEW.is_active IS DISTINCT FROM OLD.is_active OR NEW.anonymised_at IS DISTINCT FROM OLD.anonymised_at THEN
        PERFORM util.require_any_permission(v_administer);
    END IF;
    IF (NEW.password_hash IS DISTINCT FROM OLD.password_hash OR NEW.security_stamp IS DISTINCT FROM OLD.security_stamp
        OR NEW.failed_login_count IS DISTINCT FROM OLD.failed_login_count OR NEW.lockout_end IS DISTINCT FROM OLD.lockout_end)
       AND NEW.id IS DISTINCT FROM util.current_app_user() THEN
        PERFORM util.require_any_permission(v_administer);
    END IF;
    RETURN NEW;
END $$;
COMMENT ON FUNCTION iam.trg_app_user_write_rule() IS
    'BEFORE INSERT OR UPDATE on app_user: no change of employee or user name; a new account, activation and anonymisation need user administration; the password, stamp and lockout change only on the session user''s own row or with user administration (SS301, STAGE_9_PLAN 8 R7). The table owner is exempt.';

REVOKE EXECUTE ON FUNCTION iam.trg_app_user_write_rule() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION iam.trg_app_user_write_rule() TO app_write, app_admin;

CREATE TRIGGER trg_app_user_write_rule BEFORE INSERT OR UPDATE ON iam.app_user
    FOR EACH ROW EXECUTE FUNCTION iam.trg_app_user_write_rule(
        'Organisation.Account.Create|Organisation.Employee.Create',
        'Organisation.Account.Edit|Organisation.Employee.Edit|Organisation.Employee.Archive|Organisation.Employee.Anonymise|Organisation.Position.Edit|Organisation.Role.Edit');
