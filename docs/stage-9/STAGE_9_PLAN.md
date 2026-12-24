# SmartSpare — Stage 9 Plan: Reporting (minimal)

Status: **approved** by the product owner on 8 December 2026: the outline ("stage 9 as you proposed", STAGE_8_PLAN 15.44
item 7), then P1–P5 of section 7, two of them changed (P2, P5). **Built and released as v0.9.0 (9 December 2026)**; exit
criteria with evidence in section 6.1. Stage 9 of the work plan ([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)),
tracked in #498. Release target: **v0.9.0 by 12 December 2026**, started early on 8 December after v0.8.0.

**Progress** (kept current after every merge): 9a (#499), 9c (#505: 17.4 s against 60 s under the current policy, peak 437 MB), 9b (#507), 9d (#508), R3 (#509), R4 (#510), the deploy policy (#511, 7.2), 9e (#512), 9e2 (#514: the E2E scenario at three viewports and the admission rule in Domain, unit-tested), R6 (#517, #518, #524), R5 (#519), the December bumps (#521), R7 (#522), 9n (#525).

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
- #63, the coverage gate. CI enforced **74 %** during the stage (77 since the gate PR after v0.9.0, #527) (`tools/check.sh coverage`, `COVERAGE_THRESHOLD` default; `ci.yml` sets
  no other value); it rises to 77 at the freeze (CLAUDE.md, STAGE_7_PLAN 12.3), in 9n if the figure allows (section 7.1).

**#15, second half, is superseded:** "Forecasting retrains on `DemandMartRefreshed` and reads its training data through
`Reporting.Contracts`" contradicts ADR 0034, under which Forecasting reads only its own event-fed copies. 9d closes #15 with
that reason, and the first half (the masked audit view in `mart`) is built.

## 1. KPI dashboard (9b)

| KPI | Source | Shown as | Target |
|---|---|---|---|
| KPI-01 Unit fill rate | needs the inventory simulation (ML_REPORT 3.1, optional, not built) | **not measured**, with the reason | ≥ 92.0 % |
| KPI-02 Forecast accuracy | the served policy's gate of the newest training, per demand class (`forecast.policy_gate`, ADR 0034 amendment 6) | the improvement over the best BA benchmark per class and "N of 4 classes pass the 10 % gate"; **no overall "met"** (P2) | ≥ 10 % lower RMSSE |
| KPI-03 Planning lead time | the newest succeeded forecast run's total time (`forecast.forecast_run.timings`) | minutes, with the run's date and id next to it (P3) | ≤ 15 minutes |
| KPI-04 Recommendation acceptance | `mart.v_kpi_recommendation_acceptance` (network, all kinds; the last full month and all time) | % accepted without change | ≥ 80.0 % |
| KPI-05 Non-moving stock | `mart.v_kpi_dead_stock` (network row, and per hub) | % of stock value | ≤ 10.0 % |

- **The database decides what is read; the domain decides the verdict.**
  - One SECURITY DEFINER function, `mart.kpi_dashboard()`, returns the figures. It checks `Reporting.Kpi.View`, the DB
    twin of the endpoint's policy, with T03 assertions.
  - A pure `KpiAssessment` in `Domain/` compares each figure with its target and direction, and gives `Met`, `NotMet`,
    `NoData` or `NotMeasured`; KPI-02 is assessed per class only (`PerClass`, "N of 4 classes pass"), never met overall. It is unit-tested, so it counts towards the coverage metric.
- **API:** `GET /api/v1/reporting/kpis` (`Reporting.Kpi.View`). Each card carries the code, title, value, unit, target,
  status, the basis in words and the as-of time. KPI-01's card states why it is not measured (P1; since #645 it shows the simulated result); KPI-02's card lists the
  classes; KPI-03's names the run (date and id). It gets an API_DOCUMENTATION row, OpenAPI examples and a smoke sample.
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
  entries. **Not a breaking change (P5):** the old name stays as a deprecated alias of the new mart view (same columns and
  grants) until after 16 February 2027, when it is dropped (#504); the migration stays backward compatible with v0.8.0.
- **API:** `GET /api/v1/reporting/audit`, filtered by table, record, actor, operation and time range, with keyset
  paging, newest first. **As built (9d), confirmed as the owner's decision (8 December 2026):** it needs the existing
  `Audit.Log.View` ("Read the audit trail", administrators and the sponsor, the BA's auditor, since identity/0011), not a
  new `Reporting.Audit.View`: one source of rights, and the permission was defined for exactly this and never used. The DB
  twin is `mart.audit_ledger(...)` (T03).
- **The reporting role** (`app_read`) reads every column of `mart.v_audit_log_masked` but the actor's login (`user_name`),
  which `util.v_privilege_findings` lists as a personal column; the administrators' and auditors' roles read it all.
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
- An E2E scenario at three viewports: sale -> stock -> demand. **Split (8 December):** 9e ships the API, the form, the database twin, the host test that a sale reaches the demand copy the next forecast run reads, the bUnit tests and the layout check; the E2E scenario follows as 9e2, before 9n, and is the first thing cut if short (section 5). The forecast and recommendation steps are checked by the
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

1. `/reporting` shows the five KPIs with target and status. KPI-01 says "not measured" with its reason; KPI-02 is shown
   per class with no overall verdict; KPI-03 names its run. The figures come
   from `mart.kpi_dashboard()`, which checks `Reporting.Kpi.View` (T03).
2. #488: the 20,000-SKU run's time and peak memory are recorded in ML_REPORT and TRACEABILITY, or reported as not done
   with the reason.
3. #307: the audit ledger can be browsed and filtered through the API and the screen; the masked view lives in `mart`
   with the old name as a deprecated alias (#15's first half, P5); #15's second half is closed as superseded by ADR 0034.
4. #479: a counter sale is recorded through the ledger with its permission in the API and the database, and reaches the
   weekly demand copy; or, if cut, it is moved with the reason.
5. Every PR ships its own tests. Unit coverage of business logic is at least 77 %; the gate (74 % today) rises to 77 at the
   freeze.
6. API documentation, OpenAPI, smoke samples, schema diff, SQL suite, layout checks and TRACEABILITY rows are green and
   current.
7. CHANGELOG 0.9.0 and the release v0.9.0 are published after `tools/release-gate.sh`.

### 6.1 Exit criteria with evidence (9 December 2026)

| # | Criterion | Met | Evidence |
|---|---|---|---|
| 1 | `/reporting` shows the five KPIs with target and status; KPI-01 not measured with its reason, KPI-02 per class, KPI-03 names its run; `mart.kpi_dashboard()` checks `Reporting.Kpi.View` | yes | #507; `KpiDashboardApiTests`, `KpiAssessmentTests`, `ReportingPageTests`, T03; the layout check |
| 2 | #488: the 20,000-SKU run's time and peak memory recorded | yes | #505; ML_REPORT 4, TRACEABILITY NFR02: 17.4 s against 60 s under the current policy, 437 MB; the model path extrapolated, not measured |
| 3 | #307: the audit ledger browsed and filtered through the API and the screen; the masked view in `mart` with the old name as a deprecated alias; #15's second half superseded | yes | #508 (closes #307, #15); `AuditLedgerApiTests`, `AuditLedgerScreenTests`, T03 |
| 4 | #479: a counter sale through the ledger with its permission in the API and the database, reaching the weekly demand copy | yes | #512, #514 (closes #479); `CounterSaleApiTests` (the sale reaches `forecast.demand_week_copy`), `CounterSaleTests`, `CounterSaleScenarioTest` at three viewports, T03 |
| 5 | Every PR ships its own tests; unit coverage of business logic at least 77 % | yes | 77.4 % on `main` before 9n; 9n adds unit tests of rules only host tests reached (the figure at the tag is in the release notes); the gate (74 %) rises to 77 at the freeze (STAGE_10_PLAN) |
| 6 | API documentation, OpenAPI, smoke samples, schema diff, SQL suite, layout checks and TRACEABILITY current | yes | every new endpoint has its row (`ApiDocumentationTests`); SQL assertions 400 → 414; the database docs regenerated (DATA_DICTIONARY, DDL, diagrams) |
| 7 | CHANGELOG 0.9.0 and the release published after `tools/release-gate.sh` | yes, with the release | CHANGELOG 0.9.0; the gate's manual CI run with the hyperparameter search, the tag, the release and its release deploy are recorded on #498 and in the release notes |

Beyond the plan: R3 (no query depends on the session context outside a transaction, and a test keeps it so), R4, R5 and R7
(database twins of the ledger, new transfers and orders, and accounts), R6 (the SDK pin and its check), and the deploy
policy of 7.2.

## 7. Decided while planning, confirmed by the owner (8 December 2026)

| # | Proposed | The owner's decision (8 December 2026) |
|---|---|---|
| P1 | KPI-01 is shown as "not measured" (the inventory simulation was not built) | **Yes:** "not measured", with the reason on screen. |
| P2 | KPI-02 is "met" if any demand class passes the 10 % gate; each class is listed | **No.** Shown per class ("N of 4 classes pass the 10 % gate"), with no overall "met". |
| P3 | KPI-03 uses the newest succeeded forecast run's total time (training excluded, as NFR02) | **Yes**, with the run's date and id next to it. |
| P4 | #15's second half is closed as superseded by ADR 0034 | **Yes.** |
| P5 | The audit view's old name is dropped (a breaking SQL change) | **No breaking change.** `audit.v_audit_log_masked` stays as a deprecated alias of the new mart view until after 16 February 2027; a future issue drops it (#504). Migrations stay backward compatible with v0.8.0. |

### 7.1 Other decisions of 8 December 2026 (the owner)

1. **The coverage gate, stated once.** CI enforces **74 %**: `tools/check.sh coverage` uses `COVERAGE_THRESHOLD`, default
   74, and `ci.yml` sets no other value. "The gate is 77" (the morning report, STAGE_8_PLAN 15.44 item 7) was wrong: 77 is
   the gate at the freeze (15 December), and 77 % is the figure every stage 9 PR keeps (77.1 % at v0.8.0). The plan,
   CONTRIBUTING and #63 now say the same.
2. **`DB_SCHEDULE_ENABLED` stays unset.** The database runs through the 10–23 December window: the production cron jobs and
   the watchdog depend on it, and the resource group is torn down after 23 December anyway
   ([SCHEDULES.md](../operations/SCHEDULES.md)).
3. **Dependabot #497:** my own PR, after #488 and 9b and no later than 12 December: every `VersionOverride` dropped;
   `Microsoft.IdentityModel.*` kept at `main`'s version; an ignore rule for `SonarAnalyzer.CSharp` (minor and major) until
   after 16 February 2027, with a future issue; the other bumps only if they pass without code changes, anything else to a
   future issue; #497 closed with a link. A package the Vulnerable packages workflow flags goes first.
4. **`carparts_analysis.py`:** open; the owner answers separately.
5. **Order:** #488 (9c), 9b, 9d, 9e, the Dependabot PR, 9n with the tag v0.9.0 by 12 December; then, only if time is left,
   #58 and the CSV export. The expert reviews of 10 December keep priority; before 10 December, check that Always on ran
   (the watchdog), and if not, run `gh workflow run always-on.yml --ref main`.

### 7.2 Deployment policy (product owner, 8 December 2026, evening)

1. **Effective at once:** merges do not wait for production deploys. Merge on green CI and start the next item; before the
   next merge, check that the previous commit's deploys and smoke tests are green, and fix a red one first. The watchdog and
   `tools/smoke-test.sh` are the monitoring.
2. **From 10 December:** one batched deploy a day. The owner sets `DEPLOY_ON_PUSH=false` on the morning of 10 December; then
   `gh workflow run daily-deploy.yml --ref main` deploys every service changed since its last deployment, once a day around
   20:00 Vilnius after main's CI is green. Operation and rollback: [DEPLOYMENT.md](../operations/DEPLOYMENT.md); the decision
   is ADR 0009 amendment 6 (#511).
3. **Every stage's release is deployed:** after the tag and the published release, `release-deploy.yml` deploys the tagged
   commit to every service, independent of `DEPLOY_ON_PUSH`. Each service is smoke-tested, and the run ids go into the
   release notes and the release evidence. The release is done only when that run is green. The version shows in the
   footer and `GET /bff/version`. A failure is fixed forward or rolled back to the previous tag; the tag is never moved.
   First use: v0.9.0 (9n).

## 8. Found during the stage

| # | When | Finding | Fix |
|---|---|---|---|
| R1 | 8 Dec, 9b's CI | **`GET /api/v1/reporting/kpis` answered 500 for every user** (SS301 "no application user in session"). The session context (user, permissions) reaches PostgreSQL only when a transaction starts (`SessionContextInterceptor`), and a query runs outside one, so `mart.kpi_dashboard()`'s permission check saw no user. The SQL suite passed because it sets the session itself. | The handler reads in a short transaction under the execution strategy and rolls it back; `KpiDashboardApiTests` (host, real PostgreSQL) covers it (#507). |
| R2 | 8 Dec, reproducing R1 | **`mart.v_kpi_recommendation_acceptance` divided by zero on a database without decided recommendations:** `GROUP BY ROLLUP` over no rows still gives the grand-total row with `count(*) = 0`. Present since reporting/0001; the dashboard is its first reader that runs on such a database. | `nullif(count(*), 0)` in `CREATE OR REPLACE VIEW` (same columns and grants) in reporting/0012, with its schema-diff entries (#507). |
| R3 | 8 Dec, the owner's systemic check after R1 | **Does any other query depend on the session context outside a transaction?** The session context is transaction-local by design (a pooled connection never carries it), and commands, consumers and jobs run in a transaction. The sweep derived from `db/sql` every function and view that reads an `app.*` setting, a `util.current_*` value or a `util.require_*` check (59 objects, transitively) and matched them against every C# file that runs raw SQL: outside commands, consumers and jobs, only the KPI and audit readers name one, and both read in a transaction since R1. No other endpoint was affected; `iam.v_app_user_masked` masks for everyone and reads no setting. | `SessionContextReadTests` (architecture) derives the same set from `db/sql` and fails when a query handler runs SQL naming one of those objects without opening a transaction; checked by removing the KPI reader's transaction, which makes it fail (#509). |
| R4 | 8 Dec, preparing 9e | **A stock adjustment had no database twin.** `POST /api/v1/inventory/stock-adjustments` requires `Inventory.Stock.Adjust` and, for a keeper, the own hub (SS302), but the application role inserts the ledger row itself and the database checked neither: `app_write` could insert any movement type at any hub directly ("every API guard has a DB twin"). | `inventory.trg_stock_movement_write_permission` (`inventory/0045`, as `trg_warehouse_part_levels` in 8g1a1): a direct adjustment needs the permission (SS301) and the hub (SS302); any other type is refused (SS301), since each has its SECURITY DEFINER function; the owner is exempt. Three T03 assertions (405). A security gap, so it went before 9e (CLAUDE.md, #510). **Checked after the deploy (owner, 8 December):** nothing that already runs is refused. Every ledger writer is a SECURITY DEFINER function run as the owner (transfers, service kits, goods receipts), the import (`staging.load_demand_history`, called only by the owner-run `staging.process_batch`), or T001/T002 and the demo refresh as `smartspare_migrator`, a member of `smartspare_owner`; the Car Parts loader and the #488 generator write no ledger row of their own (the generator is T001). The test fixtures insert as the owner; #510's full CI passed. In production, after the migration (deploy run 48109813469, 17:32 UTC), Loki shows no SS301/SS302 or "posted through its function" line in the inventory app or its jobs, and `inventory-demand-publish` and `inventory-reservation-expiry` ran cleanly. |
| R5 | 8 Dec, the tables pass of 9n (owner's follow-up 2) | **A transfer or a purchase order could be inserted already approved.** `app_write` holds a table-wide INSERT on `inventory.transfer_order` and `procurement.purchase_order`, and their status guards fire only on UPDATE: a session without any permission inserted a transfer as `approved` (probe, rolled back), which a keeper could then dispatch; a purchase order could likewise be inserted approved, or with a forged creator, around the four-eyes rule. | `inventory.trg_transfer_order_insert_rule` and `procurement.trg_purchase_order_insert_rule` (`inventory/0047`, `procurement/0023`): a direct insert needs the create permission (SS301) and starts as a proposal, or as a draft created by the session's user; the owner-run functions are exempt; the triggers fire after the archive checks. Four T03 assertions (411). |
| R6 | 8 Dec, #515's CI and main's run 48148944864 | **Main turned red without a change of ours.** SDK 10.0.405 (runtime 10.0.16) was published; `global.json` allowed `rollForward: latestFeature`, so setup-dotnet installed it, and its implicit packages (ILLink.Tasks, AspNetCore.App.Internal.Assets 10.0.16) no longer matched the committed lock files (10.0.15): locked restore failed with NU1004 in every integration shard, and the image builds and deploys would have failed the same way. | `global.json` pins the SDK exactly (`rollForward: disable`, 10.0.404), so CI, the image builds and local builds use the SDK the lock files were made with; moving to 10.0.405 with refreshed lock files is #516. **Done the same evening:** this machine's SDK was updated to 10.0.405 and 10.0.404 removed, so the exact pin broke local builds; the pin moved to 10.0.405 with the lock files refreshed (only the SDK's implicit packages, 10.0.15 to 10.0.16), so CI and local builds agree again (#518, closes #516). **Follow-up:** the SDK update procedure is in CONTRIBUTING ("Updating the .NET SDK"), and `tools/sdk_check.py` runs first in the restore step: a missing pinned SDK, or lock files made with another runtime, fail with a message naming both versions instead of NU1004 (#524). |
| R7 | 9 Dec, the #520 triage (owner, night run) | **The account table allowed a privilege escalation through the application's own database role.** The API login may `SET ROLE app_admin`, which inserts and updates every column of `iam.app_user`, and `app_write` updates the password hash, the security stamp and the lockout counters of any row; no trigger checked a permission. Anything running SQL as the API could relink an account to an administrator's employee (rights come from the employee, ADR 0026) or set another user's password. **Triage of #520** (who reaches the write path today; the worst case): `iam.app_user`: the API login, directly and as app_admin; escalation to administrator and account takeover. `catalog.part_analogue`: app_write (API and jobs login); wrong analogue groups, so pooled demand and forecasts are wrong (integrity). `fleet.engine_hours_reading`: app_write; forged readings move due dates and draft service orders (integrity). `fleet.maintenance_plan` and its parts: app_write; wrong kits and maintenance demand (integrity). `fleet.service_order` and its lines: app_write (status changes stay guarded); forged drafts or lines hold stock through kit reservations (integrity, availability). Only the first is an escalation. | `iam.trg_app_user_write_rule` (`identity/0036`): an account's employee and user name never change through the application; a new account, activation and anonymisation need user administration; the password, stamp and lockout change only on the session user's own row (sign-in and self-service act as that user) or with user administration; the owner is exempt. Three T03 assertions (414); the Identity integration tests (35) and the host tests of sign-in, users, roles and the organisation (42) pass. The four integrity groups stay in #520 for stage 11 (#522). |
