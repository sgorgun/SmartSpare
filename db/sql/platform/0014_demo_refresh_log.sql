-- =============================================================================
-- Platform 0014 — the log of demo refreshes (STAGE_7_PLAN 14.18, ADR 0032).
-- `MigrationRunner refresh-demo-data` wipes the demo data and reloads it; this table is the one thing it keeps, so every
-- refresh stays on record: when, who (the user or the Container Apps job execution), where, how many SKUs, how many
-- queues it purged. Written only by the refresh, as the owner; audited like every table; readable for reporting.
-- =============================================================================

CREATE TABLE util.demo_refresh_log (
    id              bigint GENERATED ALWAYS AS IDENTITY,
    refreshed_at    timestamptz NOT NULL DEFAULT now(),
    run_by          text        NOT NULL,
    environment     text        NOT NULL,
    parts           integer     NOT NULL,
    queues_purged   integer     NOT NULL,
    CONSTRAINT pk_demo_refresh_log PRIMARY KEY (id),
    CONSTRAINT ck_demo_refresh_log_parts CHECK (parts > 0),
    CONSTRAINT ck_demo_refresh_log_queues CHECK (queues_purged >= 0)
);
COMMENT ON TABLE util.demo_refresh_log IS 'Every demo refresh (MigrationRunner refresh-demo-data, ADR 0032): kept by the refresh itself.';
GRANT SELECT ON util.demo_refresh_log TO app_read;
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON util.demo_refresh_log
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
