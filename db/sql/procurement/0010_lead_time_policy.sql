-- =============================================================================
-- Procurement 0010 — the default lead time (PR 7k3c2, ADR 0030 decision 4).
-- procurement.lead_time_policy holds one row (id = 1, CHECK) with the lead time of a part without a primary supplier,
-- 30 days to start with. Every role reads it; a change needs Procurement.Supplier.Edit (util.trg_require_write_permission,
-- #232), is audited, and reaches Forecasting as LeadTimeDefaultChanged. The row is never inserted or deleted by the
-- application.
-- =============================================================================

INSERT INTO procurement.lead_time_policy (id, default_lead_time_days) VALUES (1, 30) ON CONFLICT (id) DO NOTHING;

GRANT SELECT ON procurement.lead_time_policy TO app_read, app_ml;
GRANT UPDATE (default_lead_time_days, updated_at) ON procurement.lead_time_policy TO app_write;

CREATE TRIGGER trg_lead_time_policy_updated_at BEFORE UPDATE ON procurement.lead_time_policy
    FOR EACH ROW EXECUTE FUNCTION util.trg_set_updated_at();
CREATE TRIGGER trg_require_write_permission BEFORE INSERT OR UPDATE OR DELETE ON procurement.lead_time_policy
    FOR EACH ROW EXECUTE FUNCTION util.trg_require_write_permission('Procurement.Supplier.Edit', 'Procurement.Supplier.Edit', 'Procurement.Supplier.Edit');
CREATE TRIGGER trg_audit AFTER INSERT OR UPDATE OR DELETE ON procurement.lead_time_policy
    FOR EACH ROW EXECUTE FUNCTION audit.trg_row_audit();
