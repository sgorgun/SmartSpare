# SmartSpare — Evidence index for the thesis

For each thesis chapter, what the repository holds as evidence: the decisions, the reports, the result files, the CI and
workflow runs, the releases and the figures. Every link points into this repository or its GitHub Actions and releases.
**No evidence** marks a claim the thesis may want to make but the repository cannot back yet; each says what is missing
and who can provide it. Written on 9 December 2026 against `main` after v0.9.0; update it when a gap closes.

Run links have the form `https://github.com/sgorgun/SmartSpare/actions/runs/<id>`. Releases are at
<https://github.com/sgorgun/SmartSpare/releases>.

## 1. Requirements

| Claim | Evidence | Status |
|---|---|---|
| The requirements come from the business analysis document (use cases UC01–UC02, user stories, NFRs, transition, localisation, compliance, constraints) | [REQUIREMENTS.md](../requirements/REQUIREMENTS.md) ("Source" and sections 1–9) | evidence |
| Every requirement is traced to where it is built, or to the stage and issue that plans it | [TRACEABILITY.md](../requirements/TRACEABILITY.md) (summary and sections 1–5); `TraceabilityTests` fails when a named class or test moves | evidence |
| The KPIs of the BA are shown against their targets | The KPI dashboard `/reporting` ([STAGE_9_PLAN 6.1](../stage-9/STAGE_9_PLAN.md)); KPI-02 per demand class; the verdicts of KPI-02, KPI-04 and KPI-05 are labelled "Demo data", KPI-03's "Computing time only" (#649) and KPI-01's "Simulated" (#645) | evidence of the calculation; not evidence of an effect at a real dealer |
| The simulated effect on fill rate and non-moving stock, with the missed targets (KPI-01 not met, second condition of KPI-02 not met, KPI-05 met only when the parts still sell at another hub) | [SIMULATION_PROTOCOL](../ml/SIMULATION_PROTOCOL.md), fixed before the first run; [SIMULATION_RESULTS](../ml/SIMULATION_RESULTS.md); the committed [280 results](../ml/simulation/results.jsonl), [summary](../ml/simulation/summary.md) and [checks](../ml/simulation/checks.md); run [51590185436](https://github.com/sgorgun/SmartSpare/actions/runs/51590185436) | evidence of how the planning rules behave on generated data; not of the ML model (0.002 % of the forecasts) and not of an effect at a real dealer |
| Scope was cut by timebox, not by moving stages | [ARCHITECTURE_DECISIONS 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan); each stage plan's cut list; issues in the `future` milestone (#16 Entra logins and per-module roles, #480 ERP pull) | evidence |

## 2. Architecture

| Claim | Evidence | Status |
|---|---|---|
| A microservice architecture: a gateway and six services, each service with its own schema, database login, image and deploy workflow, communicating by events through RabbitMQ and by internal HTTP | [ARCHITECTURE_DECISIONS](../architecture/ARCHITECTURE_DECISIONS.md) (summary, 1, 12); [ADR 0015](../adr/0015-deployment-topology-microservices-behind-yarp-gateway.md); diagram [architecture.svg](../architecture/diagrams/architecture.svg) | evidence |
| Module boundaries are enforced, not only documented | [ADR 0003](../adr/0003-module-boundaries-and-integration-events.md), [ADR 0011](../adr/0011-database-ownership-per-module.md); `tests/SmartSpare.ArchitectureTests` in every CI run | evidence |
| Modules integrate through events with guaranteed delivery (outbox, RabbitMQ, inbox) | [MODULE_INTEGRATION.md](../architecture/MODULE_INTEGRATION.md), [OUTBOX.md](../operations/OUTBOX.md), [BROKER.md](../operations/BROKER.md); [ADR 0017](../adr/0017-rabbitmq-integration-event-transport.md), [ADR 0021](../adr/0021-queue-per-consumer-name.md), [ADR 0024](../adr/0024-acting-user-of-integration-events-and-jobs.md), [ADR 0031](../adr/0031-goods-receipt-as-a-final-document.md); CI job "Topology test"; the broker-outage scenario of `fault-tolerance.yml` (chapter 5) | evidence |
| Authentication: cookie BFF, no token in the browser, short internal tokens between gateway and services | [ADR 0014](../adr/0014-browser-sign-in-through-bff-endpoints.md), [ADR 0016](../adr/0016-authentication-behind-the-gateway.md); Playwright `SignInSmokeTest`; `GatewayTests` | evidence |
| Rights derive from employees and positions; every API guard has a database twin | [ADR 0026](../adr/0026-employee-derived-authorization.md), [ADR 0028](../adr/0028-permissions-model.md); `AccessMatrixTests`, `PolicySqlPermissionParityTests`; SQL suite T03 | evidence |
| Every decision is recorded and none was contradicted silently | The [ADR index](../adr/README.md) (0001–0035, amendments dated inside each ADR) | evidence |
| The API is documented and versioned | [docs/api](../api/README.md) (reference per module, version-controlled OpenAPI files checked in CI), [ADR 0019](../adr/0019-public-api-documentation.md); `/scalar` on the live gateway; `ApiDocumentationTests` | evidence |
| The API documentation follows a stated strategy, and its gaps are known | [documentation-strategy.md](../api/concepts/documentation-strategy.md) (tools, standards, naming and writing conventions, the checks, the known gaps), the [versioning strategy](../api/concepts/versioning.md); the API rubric mapping in STAGE_10_PLAN section 7, decision 14 | evidence |
| Every endpoint has a real example, and the tutorial runs | [docs/api/examples](../api/examples/README.md) (recorded in CI by `ExchangeRecorder`, checked by `tools/api_examples.py check`); `IntegrationTutorialTests` runs the [integration tutorial](../api/guides/integration-tutorial.md) | evidence |
| The application is deployed and works for external users, delivered by CI/CD | README [Live system](../../README.md#live-system) (public URL, what opens without signing in, the deployed version) and "CI/CD at a glance" (build, tests, gates, image, deploy with Key Vault secrets, smoke tests, the latest green deploy runs, the cloud screenshots) | evidence |
| Hot reads are cached without stale data after a write (rubric maximum "Caching") | [ADR 0036](../adr/0036-caching-strategy.md), [caching and freshness](../api/concepts/caching.md); `ReadCacheTests`, `ReadCacheApiTests`, `ReadCacheRedisTests`; the latency of a miss and a hit in `CacheLatencyMeasurementTests` (CI artifact `integration-test-results-*`, `cache-latency.md`; run id in STAGE_10_PLAN decision 20) | evidence |
| The backend and frontend criteria are met item by item, for the defence meetings | [REVIEW_TABLES.md](REVIEW_TABLES.md); SOLID with examples in [CODE_DESIGN.md](../architecture/CODE_DESIGN.md) | evidence |
| The backend and database rubrics are met item by item | [BACKEND_REQUIREMENTS.md](../architecture/BACKEND_REQUIREMENTS.md); [DATABASE_DESIGN 0](../database/DATABASE_DESIGN.md#0-requirements-compliance-matrix) | evidence |

## 3. Data and machine learning

| Claim | Evidence | Status |
|---|---|---|
| Relational design: layers, 3NF, integrity, transactions, concurrency, triggers, views, indexes, roles | [DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md) (2–8), [DATA_DICTIONARY.md](../database/DATA_DICTIONARY.md), [MODULE_MAPPING.md](../database/MODULE_MAPPING.md); diagrams in [docs/database/diagrams](../database/diagrams) | evidence |
| The database rules are tested: 425 SQL assertions and a concurrency test | `db/tests`, `tools/verify_database.sh` (the count is pinned there); the CI database step | evidence |
| Measured at the BA's scale (20,000 SKUs, 7 hubs) | [DATABASE_DESIGN 7.3](../database/DATABASE_DESIGN.md#73-measurements-at-the-ba-scale-20000-skus-7-hubs); `db/tests/perf_benchmark.sql` | evidence |
| A frozen evaluation dataset with a checksum; every figure reproduces in CI | [db/evaluation/E1](../../db/evaluation/E1/README.md) with `MANIFEST.sha256`; [ADR 0034](../adr/0034-forecasting-pipeline.md) amendment 5; the CI ML jobs fail when a recorded figure does not reproduce (`tools/check.sh quick` "ML figures match the recorded results") | evidence |
| Why the data is synthetic, and what it can and cannot teach a model | [ML_REPORT 2 and 2.2](../ml/ML_REPORT.md#2-datasets) | evidence |
| Methods: eight baselines and one global FastTree-Tweedie model, chosen per series by a rolling-origin backtest | [ML_REPORT 4](../ml/ML_REPORT.md#4-methods), [ML_SUMMARY](../ml/ML_SUMMARY.md); [ADR 0008](../adr/0008-mlnet-demand-forecasting.md), [ADR 0034](../adr/0034-forecasting-pipeline.md) | evidence |
| Hyperparameter search and learning curve | `db/evaluation/E1/results/HyperparameterSearch/trials.csv`, `curve.csv`; [learning-curve.svg](../ml/figures/learning-curve.svg) | evidence |
| Preprocessing and its measured impact; feature ablation and importance | [ML_REPORT 6](../ml/ML_REPORT.md#6-preprocessing-and-its-measured-impact); `results/FullBacktest/preprocessing.csv`, `ablation.csv`, `importance.csv`, `importance-groups.csv` | evidence |
| Validation, test and a pre-registered final test without look-ahead | [ML_REPORT 3, 3.1–3.3](../ml/ML_REPORT.md#3-evaluation-design-training-validation-and-test); `results/FinalTest/final-test.md` and `final-test.csv` | evidence |
| Real-data check on Car Parts (Monash archive) | [ML_REPORT 2.3 and 7.2](../ml/ML_REPORT.md#72-car-parts-real-data-external-validity); `db/evaluation/CarParts/results/*.csv` | evidence |
| Explainability, data bias and ethical use | [ML_REPORT 8](../ml/ML_REPORT.md#8-explainability-data-bias-and-ethical-use); the model screen in the application | evidence |
| Each ML criterion of the university's rubric is met | [ML_CRITERIA.md](../ml/ML_CRITERIA.md) | evidence |
| Figures for the chapter | [forecast-actual.svg](../ml/figures/forecast-actual.svg), [learning-curve.svg](../ml/figures/learning-curve.svg), [occurrence.svg](../ml/figures/occurrence.svg), [residuals.svg](../ml/figures/residuals.svg) (generated by `tools/ml_figures.py` from the result files) | evidence |

## 4. Implementation

| Claim | Evidence | Status |
|---|---|---|
| Built in stages, each released with its exit criteria and evidence | Releases v0.1.0–v0.9.0; the stage plans: [3](../stage-3/STAGE_3_PLAN.md), [4](../stage-4/STAGE_4_PLAN.md) (12), [5](../stage-5/STAGE_5_PLAN.md) (12.1), [6](../stage-6/STAGE_6_PLAN.md) (10.1), [7](../stage-7/STAGE_7_PLAN.md) (13.4), [8](../stage-8/STAGE_8_PLAN.md) (13.3), [9](../stage-9/STAGE_9_PLAN.md) (6.1), [10](../stage-10/STAGE_10_PLAN.md); the [CHANGELOG](../../CHANGELOG.md) | evidence |
| Inside a module: vertical slices, a pure domain, readers in Infrastructure, own handlers instead of MediatR | [ARCHITECTURE_DECISIONS 3](../architecture/ARCHITECTURE_DECISIONS.md#3-inside-a-module); [ADR 0005](../adr/0005-own-handlers-instead-of-mediatr.md), [ADR 0013](../adr/0013-domain-model-and-persistence.md); `ReadModelPlacementTests` | evidence |
| Hybrid EF Core code-first, with SQL for what EF cannot model; migrations by a job | [ADR 0004](../adr/0004-hybrid-ef-core-code-first.md), [ADR 0020](../adr/0020-database-migrations-through-the-migration-runner-job.md); the schema diff against the V016 baseline and the upgrade test in CI | evidence |
| Maintenance planning and service kits (UC02) | [MAINTENANCE_PLANNING.md](../architecture/MAINTENANCE_PLANNING.md); [ARCHITECTURE_DECISIONS 4](../architecture/ARCHITECTURE_DECISIONS.md#4-module-integration) | evidence |
| The web client loads each area only when it is opened (code splitting) | [ADR 0037](../adr/0037-lazy-loaded-areas-and-the-web-worker.md); [FRONTEND.md 9](../architecture/FRONTEND.md#9-performance) (baseline and size per assembly); `LazyAreasTests`, `CodeSplittingTest` | evidence |
| The client adapts to phone, tablet, desktop, foldables (the spanned Duo hinge-aware), ultrawide and 4K (Adaptive UI criterion): touch targets, contrast, zoom, orientation, keyboard, bottom navigation on the phone, text size, device detection | [UI_DESIGN_SPECIFICATION.pdf](../ui/UI_DESIGN_SPECIFICATION.pdf), [screenshots](../ui/screenshots/README.md); [FRONTEND.md 11](../architecture/FRONTEND.md#11-adaptive-ui); `AdaptiveUiTest`, `ComponentGalleryTest`; #604, #620 | evidence |
| The client offers a dark and a light theme that meet WCAG AA contrast | [FRONTEND.md 10](../architecture/FRONTEND.md#10-theming); `ThemeContrastTests`, `ThemeToggleTest` | evidence |
| Front end: Blazor WebAssembly with MudBlazor; user flows | [FRONTEND.md](../architecture/FRONTEND.md) (3.1–3.14); [ADR 0006](../adr/0006-frontend-blazor-wasm-mudblazor-bff.md) | evidence |
| The demo story runs on the real pipeline, not on loaded results | [DEMO_REFRESH.md](../operations/DEMO_REFRESH.md), [ADR 0032](../adr/0032-demo-refresh.md); `DemoStoryTests`; the walkthrough [DEMO_SCRIPT.md](../demo/DEMO_SCRIPT.md) | evidence |
| Personal data is masked and anonymised (GDPR) | [ADR 0033](../adr/0033-named-customers-with-masking.md); [DATABASE_DESIGN 8](../database/DATABASE_DESIGN.md#8-security); `util.v_privilege_findings` and its tests | evidence |

## 5. Cloud deployment and operations

| Claim | Evidence | Status |
|---|---|---|
| Deployed on Azure Container Apps: a gateway, six services and the cron jobs, all in Bicep | [README, Cloud (Azure)](../../README.md#cloud-azure) and "Deployed resources"; [infra/README.md](../../infra/README.md); [ADR 0009](../adr/0009-azure-hosting-and-delivery.md) and its amendments, [ADR 0022](../adr/0022-azure-region-north-europe.md) | evidence |
| Every service deploys on its own through a pipeline with a smoke test; a release deploys every service at its tag | [DEPLOYMENT.md](../operations/DEPLOYMENT.md); release deploy of v0.9.0, run [48215099376](https://github.com/sgorgun/SmartSpare/actions/runs/48215099376); the six service deploys of 9 December (runs listed in #533) | evidence |
| The infrastructure deploy is reproducible and keeps the deployed version | Infra deploy run [48316408739](https://github.com/sgorgun/SmartSpare/actions/runs/48316408739) after what-if [48309165416](https://github.com/sgorgun/SmartSpare/actions/runs/48309165416) (STAGE_10_PLAN R11) | evidence |
| The deployed version is visible | `GET /bff/version` on the live gateway; [DEPLOYMENT.md](../operations/DEPLOYMENT.md) | evidence |
| The production cron jobs run on schedule and are watched | [SCHEDULES.md](../operations/SCHEDULES.md); `schedule-watchdog.yml`, e.g. run [48348355145](https://github.com/sgorgun/SmartSpare/actions/runs/48348355145) | evidence |
| Monitoring and alerting: 11 alert rules, 6 dashboards, broker metrics | [infra/grafana](../../infra/grafana) with its Terraform tests; [STAGE_10_PLAN 1](../stage-10/STAGE_10_PLAN.md) "Alerting live" (checked 9 December: 11 of 11 rules healthy, broker gauges arriving); [TRACING.md](../operations/TRACING.md) with screenshots in [docs/operations/images](../operations/images) | evidence |
| Scaling to zero and out, measured cold starts | README "Scaling, cold start and availability"; cold-start run [47948656974](https://github.com/sgorgun/SmartSpare/actions/runs/47948656974); load test run [47586687317](https://github.com/sgorgun/SmartSpare/actions/runs/47586687317) | evidence: every figure cites its run (the first cold-start table was re-based on runs on 9 December) |
| Fault tolerance tested against the deployment | `fault-tolerance.yml`, run [47646849594](https://github.com/sgorgun/SmartSpare/actions/runs/47646849594); README table of the four scenarios | evidence |
| Backups and restore | [BACKUP_RESTORE.md](../operations/BACKUP_RESTORE.md): the local restore drill (`tools/restore-drill.sh`, last run 9 December: 140 tables, 98,364 rows identical) | evidence for the logical restore |
| A production point-in-time restore works | `tools/restore-drill-azure.sh` is prepared, not run (STAGE_10_PLAN O8, #310) | **no evidence**: the owner runs the drill (about EUR 0.02–0.05, 30–45 minutes) |
| A restore point exists for the review window | STAGE_10_PLAN O2 | **no evidence**: the owner confirms it in the portal |
| The running cost matches the estimate (about €22–23 a month) | README "Cost control and teardown" (estimate); the €40 budget in Bicep; cost analysis and budget screenshots [16](../cloud/images/16-budget.png) and [17](../cloud/images/17-cost-analysis.png) (€0.66 actual cost for December by 9 December) | partial: the spend to date is shown; the month's total against the estimate is still the owner's (STAGE_10_PLAN O3) |
| Screenshots of the deployed resources, Grafana dashboards and workflow runs | 33 redacted screenshots of 9 December 2026 in [docs/cloud/images](../cloud/images/README.md), linked from the README's cloud tables | evidence |
| Secrets in Key Vault, rotated keys | Key Vault references in [apps.bicep](../../infra/modules/apps.bicep); gitleaks over the whole history | evidence for storage; **no evidence** for rotation (STAGE_10_PLAN O6) |
| Per-service Entra logins and per-module database roles | Cut to `future` (#16) | not built: the thesis states it as future work |

## 6. Testing and quality

| Claim | Evidence | Status |
|---|---|---|
| One check set, identical locally and in CI | `tools/check.sh`; [ci.yml](../../.github/workflows/ci.yml); the change-based job selection (`tools/ci_changes.py`) | evidence |
| Test levels: unit, integration (Testcontainers), architecture, topology, bUnit, Playwright at three widths | [ARCHITECTURE_DECISIONS 11](../architecture/ARCHITECTURE_DECISIONS.md#11-testing-and-quality); `tests/`; CI on `main`, e.g. run [48340863041](https://github.com/sgorgun/SmartSpare/actions/runs/48340863041) | evidence |
| Unit coverage of business logic 77.8 %, gated at 77 % | CI job "Coverage report" (e.g. run [48322184997](https://github.com/sgorgun/SmartSpare/actions/runs/48322184997)); the definition in `CoverageDefinitionTests` (#63) | evidence |
| Static analysis and duplication fail the build | SonarAnalyzer rules and jscpd in `tools/check.sh` (README "Back-end", "Static analysis") | evidence |
| Schema, upgrade and demo-date checks | `tools/schema_diff.sh` against the V016 baseline, `tools/upgrade_test.sh`, `tools/demo_dates.sh` (eight dates) in CI | evidence |
| Defects found are recorded with cause and fix | The "found during the stage" tables of each plan (e.g. STAGE_10_PLAN 6: R1–R12); the flaky test R10 fixed by cause (#531), not by retry | evidence |

## 7. Results

| Claim | Evidence | Status |
|---|---|---|
| The forecasting result, framed by the product owner | [ML_REPORT 1.1](../ml/ML_REPORT.md) and 3.2 (the per-class gate table) | evidence |
| The final test on E1, judged once | [ML_REPORT 7.1](../ml/ML_REPORT.md#71-the-final-test-on-e1-pre-registered-section-31); `db/evaluation/E1/results/FinalTest/final-test.md` | evidence |
| External validity on real data | [ML_REPORT 7.2](../ml/ML_REPORT.md#72-car-parts-real-data-external-validity) | evidence |
| NFR02: a forecast run at 20,000 SKUs within 60 s (17.4 s, peak 437 MB) | [ML_REPORT 4](../ml/ML_REPORT.md#4-methods); STAGE_9_PLAN 6.1 (#488) | evidence |
| NFR01: p95 within 2.0 s with 50 users and 20,000 SKUs in Azure (slowest 562 ms) | [LOAD_TEST.md](../operations/LOAD_TEST.md); run [51777693129](https://github.com/sgorgun/SmartSpare/actions/runs/51777693129), 25 December | evidence; the time of a catalogue CSV upload (US03) is **not measured** (#308) |
| Cold start and scaling figures | Chapter 5 rows above | evidence |
| The application is reachable and healthy for the review | The live URL; `/warmup`; the watchdog and Grafana checks recorded in STAGE_10_PLAN | evidence |
| A walkthrough of the business story on production | [DEMO_SCRIPT.md](../demo/DEMO_SCRIPT.md) and its read-only check `demo-walk.yml` | evidence once its first run is recorded there |
