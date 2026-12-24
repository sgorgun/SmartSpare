# Reporting API reference

Every operation of the `reporting` OpenAPI document, one row per operation or group of related operations. The specification
itself is [`schemas/reporting.json`](../schemas/reporting.json) (OpenAPI 3.1, exported from the code and checked against it in CI);
the same document is served at `/openapi/reporting.json` and rendered by Scalar at `/scalar` (entry "Reporting"). How to
read this table, and the conventions every row relies on, are in the [API documentation's entry page](../README.md#how-to-read-the-reference).

Base path: `/api/v1/reporting`. Every operation requires a signed-in session and the permission in the second column.

| Operation | Permission (ADR 0028) | Responses |
|---|---|---|
| `GET /api/v1/reporting/kpis`: the KPI dashboard (9b, STAGE_9_PLAN 1), KPI-01 to KPI-05 of the BA with the figure, target, status (`Met`, `NotMet`, `NoData`, `PerClass`), what the figure rests on, its as-of time and a breakdown per demand class (KPI-02), month (KPI-04) or hub (KPI-05); KPI-01 is always the simulated figure, never one of the installation's data (#645); KPI-02 has no overall verdict: `PerClass` with `classesPassing` of `classesDecided` classes passing the 10 % gate (P2); KPI-03 names its forecast run (`sourceId`, P3); `qualifier` says what a verdict must be read with: `ComputingTimeOnly` (KPI-03: the planner's own work is not included), `DemoData` (KPI-02, KPI-04 and KPI-05, only while the demo dataset is loaded in the database, `mart.holds_demo_data`) or `Simulated` (KPI-01), otherwise null (#649); `simulation` (KPI-01, KPI-02 and KPI-05, otherwise null) holds the fixed results of the [inventory simulation](../../ml/SIMULATION_RESULTS.md) with their 95 % intervals, stock value and own status, apart from the live figure | `Reporting.Kpi.View` (DB twin: `mart.kpi_dashboard`, SS301) | 200 `KpiDashboard`; 401; 403 |
| `GET /api/v1/reporting/audit`: the audit ledger across records (9d, STAGE_9_PLAN 3, #307, UC08, US18), newest first: who (initials and login), when, the operation, table and record, the changed columns, the old and new row as JSON and the reason; filtered by `table`, `record`, `actor` (login), `action` (`INSERT`, `UPDATE`, `DELETE`), `from` and `to`; keyset-paged by `cursor` (the previous page's `nextCursor`) and `limit` (1–200, default 50) | `Audit.Log.View` (administrators and the sponsor; DB twin: `mart.audit_ledger`, SS301) | 200 `AuditLedgerPage`; 400 (a malformed filter or cursor); 401; 403 |
