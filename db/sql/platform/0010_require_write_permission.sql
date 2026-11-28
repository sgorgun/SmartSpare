-- =============================================================================
-- Platform 0010 — one database check of the write permission of every catalogue table (#232, ADR 0028).
-- The catalogue endpoints require <Module>.<Catalogue>.Create, .Edit and .Archive, but the tables were writable by
-- app_write or app_admin, so a write outside the endpoints was not checked ("API checked, DB didn't"). Each module
-- attaches util.trg_require_write_permission to its catalogue tables as a row trigger with three arguments: the
-- permission to insert, the permission to change (and delete) and the permission to archive (a change of is_archived).
-- An argument may list alternatives separated by "|" (any one is enough).
-- Only the table owner is exempt (migrations, the demo seed, test setup). A session without an application user is
-- refused like any other: there is no "no session user, so allowed" path (#232).
-- A T03 guard fails when an application role may write a table with archive columns that has no such trigger.
-- =============================================================================

CREATE FUNCTION util.require_any_permission(p_permissions text) RETURNS uuid
LANGUAGE plpgsql STABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_wanted text[] := string_to_array(p_permissions, '|');
BEGIN
    IF v_wanted && util.current_app_permissions() AND util.current_app_user() IS NOT NULL THEN
        RETURN util.current_app_user();
    END IF;
    RETURN util.require_permission(v_wanted[1]);   -- raises SS301 naming the first permission
END $$;
COMMENT ON FUNCTION util.require_any_permission(text) IS
    'Returns the session user if it holds any of the "|"-separated permissions, otherwise raises SS301 (ADR 0028, #232).';
REVOKE EXECUTE ON FUNCTION util.require_any_permission(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION util.require_any_permission(text) TO app_write, app_admin;

CREATE FUNCTION util.trg_require_write_permission() RETURNS trigger
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    IF pg_has_role(current_user, (SELECT c.relowner FROM pg_class c WHERE c.oid = TG_RELID), 'MEMBER') THEN
        RETURN coalesce(NEW, OLD);   -- migrations, the demo seed and test setup run as the table owner
    END IF;
    IF TG_OP = 'INSERT' THEN
        PERFORM util.require_any_permission(TG_ARGV[0]);
    ELSIF TG_OP = 'UPDATE' AND to_jsonb(NEW) -> 'is_archived' IS DISTINCT FROM to_jsonb(OLD) -> 'is_archived' THEN
        PERFORM util.require_any_permission(TG_ARGV[2]);
    ELSE
        PERFORM util.require_any_permission(TG_ARGV[1]);
    END IF;
    RETURN coalesce(NEW, OLD);
END $$;
COMMENT ON FUNCTION util.trg_require_write_permission() IS
    'Row trigger of catalogue tables: an insert, change (or delete) and archive need the permission of the first, second and third argument (SS301, #232); only the table owner is exempt.';
