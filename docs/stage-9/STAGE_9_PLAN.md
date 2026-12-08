# SmartSpare — Stage 9 Plan: Reporting (minimal)

Status: **approved in outline** by the product owner on 8 December 2026 ("stage 9 as you proposed", STAGE_8_PLAN 15.44
item 7). The details below that the outline did not settle are marked "decided while planning, to be confirmed by the
owner" (section 7). Stage 9 of the work plan ([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)),
tracked in #498. Release target: **v0.9.0 by 12 December 2026**, started early on 8 December after v0.8.0.

**Progress** (kept current after every merge): 9a (#499), 9b.

## 0. Scope

| # | Item | Issue | PR |
|---|---|---|---|
| 1 | **KPI dashboard:** the five BA KPIs on one page, from the marts, each with its target and whether it is met, and an honest "not measured" where the data cannot say | — | 9b |
| 2 | **NFR02 at 20,000 SKUs:** the time and peak memory of one forecast run on 20,000 synthetic SKUs, no model or configuration change (a 4-hour measurement) | #488 | 9c |
| 3 | **Audit ledger browse screen** (UC08, US18) on the masked audit view, moved to `mart` | #307, #15 (first half) | 9d |
| 4 | **Counter sale** through the stock ledger, with its permission, DB twin, form and an end-to-end scenario | #479 | 9e |
| 5 | Documentation, CHANGELOG 0.9.0, exit evidence, release | — | 9n |

**Not in stage 9 unless time is left** (each stays in its issue):
- #58 caching. Its Azure half (a Redis instance) costs money, so it needs the owner.
- The CSV export of the KPI and forecast-accuracy tables (US17, Could).
- #63, the coverage gate. It rises to 77 at the freeze (CLAUDE.md, STAGE_7_PLAN 12.3), in 9n if the figure allows.

**#15, second half, is superseded:** "Forecasting retrains on `DemandMartRefreshed` and reads its training data through
`Reporting.Contracts`" contradicts ADR 0034, under which Forecasting reads only its own event-fed copies. 9d closes #15 with
that reason, and the first half (the masked audit view in `mart`) is built.

## 1. KPI dashboard (9b)

| KPI | Source | Shown as | Target |
|---|---|---|---|
| KPI-01 Unit fill rate | needs the inventory simulation (ML_REPORT 3.1, optional, not built) | **not measured**, with the reason | ≥ 92.0 % |
| KPI-02 Forecast accuracy | the served policy's gate of the newest training, per demand class (`forecast.policy_gate`, ADR 0034 amendment 6) | improvement over the best BA benchmark per class; met if any class passes | ≥ 10 % lower RMSSE |
| KPI-03 Planning lead time | the newest succeeded forecast run's duration (`forecast.forecast_run.timings`) | minutes | ≤ 15 minutes |
| KPI-04 Recommendation acceptance | `mart.v_kpi_recommendation_acceptance` (network, all kinds; the last full month and all time) | % accepted without change | ≥ 80.0 % |
| KPI-05 Non-moving stock | `mart.v_kpi_dead_stock` (network row, and per hub) | % of stock value | ≤ 10.0 % |

- **The database decides what is read; the domain decides the verdict.**
  - One SECURITY DEFINER function, `mart.kpi_dashboard()`, returns the figures. It checks `Reporting.Kpi.View`, the DB
    twin of the endpoint's policy, with T03 assertions.
  - A pure `KpiAssessment` in `Domain/` compares each figure with its target and direction, and gives `Met`, `NotMet`,
    `NoData` or `NotMeasured`. It is unit-tested, so it counts towards the coverage metric.
- **API:** `GET /api/v1/reporting/kpis` (`Reporting.Kpi.View`). Each card carries the code, title, value, unit, target,
  status, the basis in words and the as-of time. It gets an API_DOCUMENTATION row, OpenAPI examples and a smoke sample.
- **Permission:** `Reporting.Kpi.View` goes to the planning roles and the sponsor, through `iam.grant_default_permission`.
- **Screen:** `/reporting`, one card per KPI with its status as an icon and a word (never colour alone). There is a layout
  check at 390, 820 and 1280 px and a bUnit test, and the menu entry shows only with the permission.
- **Data checks:** the mart views are checked against stage 8's schema (the recommendation statuses and decision times
  of 8i) in the SQL suite, with a fixture that states each status.

## 2. NFR02 at 20,000 SKUs (9c, #488)

- A manual CI job (`workflow_dispatch`) loads T001 at 20,000 SKUs and trains as the weekly job does. It then times one
  forecast run per phase and records the process's peak working set.
- No model or configuration change: if training at that size does not fit the runner, the job says so and the run uses
  the model trained at 2,000 SKUs, labelled as such.
- The result goes in ML_REPORT (NFR02) and the TRACEABILITY row NFR02.
- Time box: 4 hours. If it does not fit, the measurement is reported as not done, with the reason.

## 3. Audit ledger browse screen (9d, #307, #15)

- `audit.v_audit_log_masked` moves to `mart.v_audit_log_masked`, a new migration with grants, T03 and the schema-diff
  entries. The old name is dropped in the same migration, and CHANGELOG lists it under "Breaking changes".
- **API:** `GET /api/v1/reporting/audit`, filtered by table, record, actor, operation and time range, with keyset
  paging, newest first. It needs `Reporting.Audit.View` (administrators), with a DB twin.
- **Screen:** `/reporting/audit`, the filters and a table: who, when, what, the old and new value, and the reason. It gets
  a layout check and a bUnit test.
- Personal data stays masked, as the view does today (14.7).

## 4. Counter sale (9e, #479)

As #479 states:
- `ISSUE_SALE` goes through the stock ledger by a SECURITY DEFINER function, in the `stock_balance` lock order and with
  no negative stock.
- `Inventory.Sale.Record` is granted through positions and checked in the API and in the database (T03).
- The sale feeds the weekly demand copy.
- It ships with the API documentation, unit, integration and SQL tests, a bUnit test of the form and the smoke sample.
- An E2E scenario at three viewports: sale -> stock -> demand. The forecast and recommendation steps are checked by the
  pipeline's host test, not by waiting for a weekly run in E2E.

Estimate: about 1.5 PR-days.

## 5. Order and dates

| Day | Work |
|---|---|
| 8 Dec | 9a (this plan), 9b |
| 9 Dec | 9c, 9d |
| 10 Dec | expert-review fixes first (they keep priority); then 9e |
| 11 Dec | 9e, then anything from "not in stage 9 unless time" |
| 12 Dec | 9n, tag v0.9.0 (after `tools/release-gate.sh`) |

**Cut order if short:** the "unless time" items, then 9e's E2E scenario (the API, form and tests stay), then the audit
screen (the API stays). The KPI dashboard and the measurement are never cut.

## 6. Exit criteria for v0.9.0

1. `/reporting` shows the five KPIs with target and status. KPI-01 says "not measured" with its reason. The figures come
   from `mart.kpi_dashboard()`, which checks `Reporting.Kpi.View` (T03).
2. #488: the 20,000-SKU run's time and peak memory are recorded in ML_REPORT and TRACEABILITY, or reported as not done
   with the reason.
3. #307: the audit ledger can be browsed and filtered through the API and the screen; the masked view lives in `mart`
   (#15's first half); #15's second half is closed as superseded by ADR 0034.
4. #479: a counter sale is recorded through the ledger with its permission in the API and the database, and reaches the
   weekly demand copy; or, if cut, it is moved with the reason.
5. Every PR ships its own tests. Unit coverage of business logic is at least 77 %; the gate rises to 77 at the freeze.
6. API documentation, OpenAPI, smoke samples, schema diff, SQL suite, layout checks and TRACEABILITY rows are green and
   current.
7. CHANGELOG 0.9.0 and the release v0.9.0 are published after `tools/release-gate.sh`.

## 7. Decided while planning, to be confirmed by the owner

| # | Decision | Alternatives |
|---|---|---|
| P1 | KPI-01 is shown as "not measured" (the inventory simulation was not built) | Build a simplified fill-rate simulation (about a day; not in the outline) |
| P2 | KPI-02 is "met" if any demand class passes the 10 % gate; each class is listed | Met only if every class passes; or the network-wide figure only |
| P3 | KPI-03 uses the newest succeeded forecast run's total time (training excluded, as NFR02) | Training plus run; or the p95 of the last runs |
| P4 | #15's second half is closed as superseded by ADR 0034 | Build it (it would contradict an accepted ADR) |
| P5 | The audit view's old name is dropped, not kept as an alias (a breaking SQL change, in the CHANGELOG) | Keep `audit.v_audit_log_masked` as a view on the new one until stage 11 |

## 8. Found during the stage

| # | When | Finding | Fix |
|---|---|---|---|
| R1 | 8 Dec, 9b's CI | **`GET /api/v1/reporting/kpis` answered 500 for every user** (SS301 "no application user in session"). The session context (user, permissions) reaches PostgreSQL only when a transaction starts (`SessionContextInterceptor`), and a query runs outside one, so `mart.kpi_dashboard()`'s permission check saw no user. The SQL suite passed because it sets the session itself. | The handler reads in a short transaction under the execution strategy and rolls it back; `KpiDashboardApiTests` (host, real PostgreSQL) covers it (#506). |
| R2 | 8 Dec, reproducing R1 | **`mart.v_kpi_recommendation_acceptance` divided by zero on a database without decided recommendations:** `GROUP BY ROLLUP` over no rows still gives the grand-total row with `count(*) = 0`. Present since reporting/0001; the dashboard is its first reader that runs on such a database. | `nullif(count(*), 0)` in `CREATE OR REPLACE VIEW` (same columns and grants) in reporting/0012, with its schema-diff entries (#506). |
