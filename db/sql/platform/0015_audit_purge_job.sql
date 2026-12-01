-- =============================================================================
-- Platform 0015 — the audit purge can run as a job (#316, STAGE_7_PLAN 12.1 and 14.20).
-- BA 2.8 (GDPR) and US18: audit logs are retained 180 days and then purged automatically. audit.purge_expired existed
-- since V009, but nothing ran it, and only the owner could: detaching and dropping a partition needs the table owner.
-- The job reporting.audit-purge (Reporting owns the audit jobs, ARCHITECTURE_DECISIONS section 8) calls it daily, so:
--   * the procedure runs as its owner (SECURITY DEFINER, fixed search_path);
--   * it refuses a retention shorter than 180 days, so a caller can only drop what the retention rule already says
--     must go, never a recent part of the trail (22023);
--   * EXECUTE goes to app_write (the single host's login) and app_audit (the Reporting service's login).
-- =============================================================================

CREATE OR REPLACE PROCEDURE audit.purge_expired(p_retention interval DEFAULT interval '180 days')
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    r record;
BEGIN
    IF p_retention IS NULL OR p_retention < interval '180 days' THEN
        RAISE EXCEPTION 'Audit records are kept at least 180 days (BA 2.8); a retention of % is refused', p_retention
            USING ERRCODE = '22023';
    END IF;

    FOR r IN
        SELECT c.oid::regclass AS part,
               (regexp_match(pg_get_expr(c.relpartbound, c.oid), 'TO \(''([^'']+)''\)'))[1]::timestamptz AS upper_bound
        FROM pg_inherits i
        JOIN pg_class c ON c.oid = i.inhrelid
        WHERE i.inhparent = 'audit.audit_log'::regclass
          AND pg_get_expr(c.relpartbound, c.oid) <> 'DEFAULT'
        ORDER BY 2
    LOOP
        IF r.upper_bound <= now() - p_retention THEN
            EXECUTE format('ALTER TABLE audit.audit_log DETACH PARTITION %s', r.part);
            EXECUTE format('DROP TABLE %s', r.part);
            RAISE NOTICE 'Dropped expired audit partition %', r.part;
        END IF;
    END LOOP;
END $$;
COMMENT ON PROCEDURE audit.purge_expired(interval) IS
    'Drops audit partitions older than the retention period (default and minimum 180 days, BA 2.8). Runs as its owner; called daily by the job reporting.audit-purge.';

GRANT EXECUTE ON PROCEDURE audit.purge_expired(interval) TO app_write, app_audit;
