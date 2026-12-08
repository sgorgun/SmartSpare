-- =============================================================================
-- Identity 0034 — the KPI dashboard permission (PR 9b; STAGE_9_PLAN 1; ADR 0028).
-- Reporting.Kpi.View: see the five business KPIs with their targets (GET /api/v1/reporting/kpis and its database twin
-- mart.kpi_dashboard). Every planning role: administrators, brand managers, planners and the sponsor. The Superadministrator
-- holds every permission. Granted through iam.grant_default_permission (#211), so the golden access matrix only gains rows.
-- =============================================================================

INSERT INTO iam.permission (code, module, description) VALUES
    ('Reporting.Kpi.View', 'Reporting', 'See the KPI dashboard: the five business KPIs with their targets.');

SELECT iam.grant_default_permission(r.code, 'Reporting.Kpi.View', 'v0.9.0')
FROM (VALUES ('ADMINISTRATOR'), ('BRAND_MANAGER'), ('INVENTORY_PLANNER'), ('SPONSOR'), ('SUPERADMINISTRATOR')) AS r (code);
