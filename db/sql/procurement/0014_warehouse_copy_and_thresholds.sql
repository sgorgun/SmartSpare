-- =============================================================================
-- Procurement 0014 — the warehouse copy and the approval thresholds (PR 7o1a; STAGE_7_PLAN 4.1 and 14.12).
-- * procurement.warehouse_snapshot: Procurement's read-only copy of Inventory's warehouses with the same ids, fed by
--   WarehouseCatalogChanged (ADR 0029, as Fleet's), for hub codes and the archived-hub rule of purchase orders. Written
--   only by procurement.apply_warehouses (SECURITY DEFINER), newest event wins, executable only by the logins that host
--   the Procurement module. inventory.warehouse-catalog-publish fills it once (the repair path for a lost event).
-- * procurement.approval_threshold: one approval threshold per currency (owner, 30 November 2026). There is no FX
--   conversion, so a currency without a row always requires approval. Every role reads the thresholds; a change needs
--   Procurement.ApprovalThreshold.Edit (util.trg_require_write_permission, #232) and is audited with its history. The
--   former constant of EUR 5,000 is the seed row. An order keeps the decision taken at its submission (7o1b).
-- =============================================================================

GRANT SELECT ON procurement.warehouse_snapshot TO app_read, app_ml;

CREATE FUNCTION procurement.apply_warehouses(
    p_occurred_at timestamptz, p_ids smallint[], p_codes text[], p_names text[], p_archived boolean[])
RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    v_rows integer;
BEGIN
    INSERT INTO procurement.warehouse_snapshot AS s (warehouse_id, code, name, is_archived, source_occurred_at, updated_at)
    SELECT w.warehouse_id, w.code, w.name, w.is_archived, p_occurred_at, now()
    FROM unnest(p_ids, p_codes, p_names, p_archived) AS w (warehouse_id, code, name, is_archived)
    ON CONFLICT (warehouse_id) DO UPDATE
       SET code = EXCLUDED.code, name = EXCLUDED.name, is_archived = EXCLUDED.is_archived,
           source_occurred_at = EXCLUDED.source_occurred_at, updated_at = now()
     WHERE s.source_occurred_at < EXCLUDED.source_occurred_at;   -- an older or repeated event never overwrites a newer one
    GET DIAGNOSTICS v_rows = ROW_COUNT;
    RETURN v_rows;
END $$;
COMMENT ON FUNCTION procurement.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[]) IS
    'Applies one WarehouseCatalogChanged to the warehouse copy, newest event wins; the only write path of procurement.warehouse_snapshot.';
REVOKE EXECUTE ON FUNCTION procurement.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION procurement.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[]) TO smartspare_api, smartspare_procurement;

-- ---------------------------------------------------------------------------
-- Approval thresholds per currency
-- ---------------------------------------------------------------------------
ALTER TABLE procurement.approval_threshold
    ADD CONSTRAINT fk_approval_threshold_currency FOREIGN KEY (currency_code) REFERENCES ref.currency (code);

INSERT INTO procurement.approval_threshold (currency_code, amount) VALUES ('EUR', 5000.00) ON CONFLICT DO NOTHING;

GRANT SELECT ON procurement.approval_threshold TO app_read, app_ml;
GRANT INSERT, DELETE ON procurement.approval_threshold TO app_write;
GRANT UPDATE (amount, updated_at) ON procurement.approval_threshold TO app_write;

CREATE TRIGGER trg_approval_threshold_updated_at BEFORE UPDATE ON procurement.approval_threshold
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.approval_threshold
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission(
        'Procurement.ApprovalThreshold.Edit', 'Procurement.ApprovalThreshold.Edit', 'Procurement.ApprovalThreshold.Edit');
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON procurement.approval_threshold
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
INSERT INTO audit.history_table (table_name) VALUES ('procurement.approval_threshold') ON CONFLICT DO NOTHING;
