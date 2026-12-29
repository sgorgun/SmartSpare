# SmartSpare

Agricultural machinery maintenance planning and spare-parts demand forecasting (EHU bachelor's diploma project, Sergei Gorgun, 2026/27).

## Live system

**SmartSpare runs in production on Azure** and can be opened by anyone with the link:
<https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io>.

| Open without signing in | What it shows |
|---|---|
| [Sign-in page](https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io/login) | the Blazor WebAssembly client served by the YARP gateway (every other page redirects here until you sign in) |
| [`/bff/version`](https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io/bff/version) | the deployed version and commit, as JSON |
| [`/scalar`](https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io/scalar/) | the interactive API reference of the six services (ADR 0019); calls need a session |
| [`/openapi/inventory.json`](https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io/openapi/inventory.json) | one of the six OpenAPI documents (`identity`, `inventory`, `fleet`, `procurement`, `forecasting`, `reporting`) |

- **Reviewer access:** the demo accounts (one per role, [Sign in as a demo user](#sign-in-as-a-demo-user)) and their
  passwords are sent to reviewers privately; no password is stored in this repository. The demo data is the API
  sandbox ([docs/api/guides/sandbox.md](docs/api/guides/sandbox.md)); a walk through it is the
  [demo script](docs/demo/DEMO_SCRIPT.md).
- **Deployed version:** `GET /bff/version` answers with what runs now. Production changes once a day at 17:43 UTC
  (19:43 Vilnius) through the gated daily deploy, and every release is deployed in full ([DEPLOYMENT.md](docs/operations/DEPLOYMENT.md)).
  On 11 December 2026 it ran commit `2c60b08` (the daily deploy of 10 December); the last release deployed is
  [`v0.9.0`](https://github.com/sgorgun/SmartSpare/releases/tag/v0.9.0) ([release deploy run](https://github.com/sgorgun/SmartSpare/actions/runs/48215099376)).
- **Cold start:** the services scale to zero; on review days the gateway and Identity stay running, and the first
  request to another service may take up to about 30 seconds ([Scaling, cold start and availability](#scaling-cold-start-and-availability)).

### CI/CD at a glance

| Stage | What runs | Where to see it |
|---|---|---|
| Build | `dotnet build -warnaserror` (analyzers, nullable, warnings as errors), `dotnet format --verify-no-changes` | [ci.yml](.github/workflows/ci.yml), job "Build and test"; main's latest green run [48666522891](https://github.com/sgorgun/SmartSpare/actions/runs/48666522891) |
| Tests | unit, architecture, bUnit; integration on PostgreSQL 17 with Testcontainers (3 shards); the topology test (gateway + services + RabbitMQ); end-to-end Playwright scenarios at three widths; 425 SQL assertions; the schema diff and the v0.6.0 upgrade test; the demo data on eight dates; the forecast backtest | the jobs of [ci.yml](.github/workflows/ci.yml); `tools/check.sh` runs the same steps locally ([Contributing](.github/CONTRIBUTING.md)) |
| Quality gates | unit coverage of business logic **≥ 77 %** (78.3 % on main), vulnerable packages as errors (NuGet audit, [vulnerabilities.yml](.github/workflows/vulnerabilities.yml)), a smoke test of two built images, generated-file and API-documentation drift checks, Redocly lint | job "Coverage report"; job "Docs and repository checks"; the repository ruleset requires every check |
| Images | one chiseled, non-root image per service, built and pushed to Azure Container Registry | [images.yml](.github/workflows/images.yml) and the build step of each `deploy-<service>.yml` |
| Deploy | per service: wait for main's green CI on the commit, image, the module's migrations (MigrationRunner job), new Container Apps revision, its cron jobs moved to the new image. Azure sign-in through OIDC (no client secret); runtime secrets are Key Vault references read by each app's managed identity; settings in the GitHub `production` environment | the generated [deploy-gateway.yml](.github/workflows/deploy-gateway.yml) (one per service), [daily-deploy.yml](.github/workflows/daily-deploy.yml), [release-deploy.yml](.github/workflows/release-deploy.yml); [Secrets](#secrets) |
| Smoke tests | `tools/smoke-test.sh` through the public gateway after every deploy; [demo-walk.yml](.github/workflows/demo-walk.yml) reads every step of the demo script on production every morning | the deploy runs below |
| Latest green deploy | the daily deploy of 10 December at `2c60b08`: [daily deploy 48629472521](https://github.com/sgorgun/SmartSpare/actions/runs/48629472521), [gateway 48629566605](https://github.com/sgorgun/SmartSpare/actions/runs/48629566605), [inventory 48629576867](https://github.com/sgorgun/SmartSpare/actions/runs/48629576867); the release deploy of v0.9.0 [48215099376](https://github.com/sgorgun/SmartSpare/actions/runs/48215099376); the demo walk [48535826634](https://github.com/sgorgun/SmartSpare/actions/runs/48535826634) | [all deploy runs](https://github.com/sgorgun/SmartSpare/actions/workflows/daily-deploy.yml) |
| Cloud evidence | 33 redacted screenshots of 9 December 2026: resource group, apps and scaling, ingress, Key Vault, PostgreSQL, budget, Grafana, a deploy run, the fault-tolerance test, the live start page | [docs/cloud/images](docs/cloud/images/README.md), for example [a deploy run](docs/cloud/images/22-deploy-gateway-run.png) and [the start page with its version](docs/cloud/images/24b-start-page-version.png) |

## For reviewers

- **Review target:** the release [`v0.7.0`](https://github.com/sgorgun/SmartSpare/releases/tag/v0.7.0) (1 December 2026). `main` keeps moving with stage 8. Changes made after the release: [`v0.7.0...main`](https://github.com/sgorgun/SmartSpare/compare/v0.7.0...main). The earlier snapshot tag `review-2026-12-01` is superseded by the release.
- **Live:** see [Live system](#live-system) at the top: the public URL, what opens without signing in, reviewer access and the deployed version; the cloud deployment, its resources, security, cost and the cloud criteria are in [Cloud (Azure)](#cloud-azure).
- **Walk it:** the 10–15 minute [demo script](docs/demo/DEMO_SCRIPT.md) on production, step by step with the demo user of each
  step; `demo-walk.yml` reads every step on production without changing anything. Where each thesis claim has its
  evidence: [EVIDENCE_INDEX.md](docs/thesis/EVIDENCE_INDEX.md).
- **Run it:** follow [Quick start (application)](#quick-start-application): start the gateway and the six services with `dotnet run --project src/SmartSpare.AppHost -- --topology services`, then run **Load demo data** on the `postgres` resource. The demo users and their roles are in [Sign in as a demo user](#sign-in-as-a-demo-user).
- **What to read first:**
  - [Diploma criteria](#diploma-criteria);
  - [architecture decisions](docs/architecture/ARCHITECTURE_DECISIONS.md) and the [ADRs](docs/adr/README.md);
  - the backend and frontend criteria item by item: [REVIEW_TABLES.md](docs/thesis/REVIEW_TABLES.md);
  - the [backend rubric mapping](docs/architecture/BACKEND_REQUIREMENTS.md);
  - the [API documentation](docs/api/README.md) (and Scalar at `/scalar` when running);
  - the [CHANGELOG](CHANGELOG.md), whose "Breaking changes" under *0.7.0* and *Unreleased* list every API and SQL change since v0.6.0.
- **State at the release:**
  - Stages 1–7 are released. Stage 7 ([plan](docs/stage-7/STAGE_7_PLAN.md), exit criteria with evidence in section 13.4): employee-derived rights, the master-data mechanism and its catalogues, suppliers and price history, purchase orders with four-eyes approval and the supplier's CSV, goods receipts, the Fleet master data.
  - Requirements of the BA document are traced in [TRACEABILITY.md](docs/requirements/TRACEABILITY.md): what is built, and the stage and issue of what is planned.
  - Stage 8 (Forecasting), 7–11 December, came next: it is built and released, see below.
- **Since the release, on `main` (8 December 2026):**
  - Stage 8 is built ([plan](docs/stage-8/STAGE_8_PLAN.md), exit criteria with evidence in section 13.3):
    - the forecasting pipeline on event-fed copies;
    - the weekly training with the gate on the served policy;
    - forecast runs, recommendations with their explanation, decisions as events (UC01), the forecasting screens and the
      demo story from the real pipeline;
    - the pre-registered final test on E1 and the real-data check on Car Parts ([ML_SUMMARY](docs/ml/ML_SUMMARY.md),
      [ML_CRITERIA](docs/ml/ML_CRITERIA.md)).
  - Released as [`v0.8.0`](https://github.com/sgorgun/SmartSpare/releases/tag/v0.8.0) (8 December 2026); the 20,000-SKU
    measurement (NFR02) followed in v0.9.0 (#488).
  - Stage 9 (reporting, minimal; [plan](docs/stage-9/STAGE_9_PLAN.md), exit criteria with evidence in section 6.1):
    - the KPI dashboard (`/reporting`), the audit ledger (`/reporting/audit`), the counter sale (#479);
    - NFR02 at 20,000 SKUs: one run 17.4 s against 60 s under the current policy, peak 437 MB;
    - the database twins found by the tables pass (R4, R5, R7), and the deploy policy for the review windows
      ([DEPLOYMENT.md](docs/operations/DEPLOYMENT.md)).
  - Released as [`v0.9.0`](https://github.com/sgorgun/SmartSpare/releases/tag/v0.9.0) (9 December 2026), deployed to every
    service by the release deploy; `GET /bff/version` shows the tag.
  - Unit coverage of business logic 78.3 % (gate 77 %, raised from 74 before the freeze, #63); 425 SQL assertions + concurrency test.
- **Quality at the release:**
  - CI runs build, analyzers, format, tests, architecture tests, the topology test, end-to-end scenarios at three widths, the schema diff against the V016 baseline, the v0.6.0 upgrade test and the demo data on eight dates.
  - Unit coverage of business logic is 75.0 % (gate 74 %, rising to 77 % by the freeze; [plan](docs/stage-7/STAGE_7_PLAN.md#123-unit-test-coverage-plan-product-owner-29-november-2026)).
  - Database rules: 319 SQL assertions + concurrency test.

Stack: ASP.NET Core 10 · Blazor WebAssembly + MudBlazor · EF Core 10 + Npgsql · **PostgreSQL 17** · ML.NET · Quartz.NET ·
YARP · RabbitMQ · OpenTelemetry + Grafana stack · Azure Container Apps.

Architecture: **microservices**: a YARP gateway and six services (Identity, Inventory, Fleet, Procurement, Forecasting,
Reporting), each service with its own schema, database login, image and deploy workflow, communicating by events through
RabbitMQ and by internal HTTP ([ADR 0015](docs/adr/0015-deployment-topology-microservices-behind-yarp-gateway.md)).
For fast local development and tests the services' modules can also run in one process (`SmartSpare.Host`); it is never
deployed. The full system starts locally with `--topology services`. Start with
[ARCHITECTURE_DECISIONS.md](docs/architecture/ARCHITECTURE_DECISIONS.md) and the [ADRs](docs/adr/README.md).
Compliance with the backend grading rubric: [BACKEND_REQUIREMENTS.md](docs/architecture/BACKEND_REQUIREMENTS.md).

## Diploma criteria

Where each criterion is implemented, as of release v0.4.0 (end of stage 4). **done** means it exists on `main` and can be shown;
**planned** names the stage it comes with ([ARCHITECTURE_DECISIONS §13](docs/architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)).

### Back-end

The full matrix with evidence for every rubric row is [BACKEND_REQUIREMENTS.md](docs/architecture/BACKEND_REQUIREMENTS.md).
The database criteria are in [DATABASE_DESIGN.md §0](docs/database/DATABASE_DESIGN.md#0-requirements-compliance-matrix).

| Requirement | Where | Status |
|---|---|---|
| Modern framework, ORM, database | .NET 10 LTS, EF Core 10, PostgreSQL 17 ([ADR 0007](docs/adr/0007-dotnet-10-lts.md), [ADR 0004](docs/adr/0004-hybrid-ef-core-code-first.md)) | done |
| Layered, modular architecture | `src/Modules/<Module>/` (Domain, Features, Infrastructure, Contracts); `tests/SmartSpare.ArchitectureTests` | done |
| Microservices, independently deployable | Gateway + six services in `src/Bootstrapper`; CI job "Topology test"; `deploy-<service>.yml` ([ADR 0015](docs/adr/0015-deployment-topology-microservices-behind-yarp-gateway.md)) | done; in production on Azure since 5 December 2026 |
| Asynchronous messaging | Outbox/Inbox + RabbitMQ transport (`SmartSpare.Infrastructure.RabbitMq`, [ADR 0017](docs/adr/0017-rabbitmq-integration-event-transport.md)); `RabbitMqTransportTests`, CI job "Topology test" | done |
| Security | Cookie BFF, ES256 internal tokens, policies, antiforgery, rate limit, CSP ([ADR 0014](docs/adr/0014-browser-sign-in-through-bff-endpoints.md), [ADR 0016](docs/adr/0016-authentication-behind-the-gateway.md)); `tests/SmartSpare.Host.IntegrationTests` | done |
| Error handling, logging, tracing | ProblemDetails with a trace id; OpenTelemetry → Grafana stack ([TRACING.md](docs/operations/TRACING.md), [ADR 0018](docs/adr/0018-observability-with-the-grafana-stack.md)) | done |
| Monitoring and alerting | Dashboards and 11 alert rules in [`infra/observability`](infra/observability) (local Grafana), provisioned to Grafana Cloud by Terraform in [`infra/grafana`](infra/grafana); test alert delivered by e-mail | done; production traffic from stage 10 (#85) |
| Tests and coverage gate | Unit, integration (Testcontainers), architecture, topology, bUnit, Playwright; `tools/check.sh coverage` fails below 77 % of business logic (78.3 % on 26 December 2026). Database rules: 425 SQL assertions + concurrency test, not in the .NET figure | done |
| Static analysis | SonarQube C# rules (`SonarAnalyzer.CSharp`) fail the build like the .NET analyzers; `tools/check.sh duplication` (jscpd) fails above 3 % duplicated lines. Results: the build log and the "Check duplication" step of the CI job "Build and test" (JSON report in `TestResults/duplication`) | done |
| CI/CD | `.github/workflows/ci.yml` (gates, integration, E2E, topology, images), `deploy-<service>.yml`, Bicep in [`infra/`](infra) | done; first deployed in stage 10 (#85) |
| No secrets in the repository | user-secrets, Key Vault references; gitleaks scan of the whole history ([`.gitleaksignore`](.gitleaksignore)) | done |
| Caching | HybridCache in every service: catalogue lookups, reference data, KPI figures and model series choices, invalidated by tag on writes and through integration events; Redis as L2 locally, L1 only in production; 304 revalidation of versioned records ([ADR 0036](docs/adr/0036-caching-strategy.md), [caching and freshness](docs/api/concepts/caching.md)) | done |

### Front-end

Details in [FRONTEND.md](docs/architecture/FRONTEND.md).

| Requirement | Where | Status |
|---|---|---|
| Modern SPA framework, justified | Blazor WebAssembly + MudBlazor 9 in [`src/Web/SmartSpare.Web.Client`](src/Web/SmartSpare.Web.Client) ([ADR 0006](docs/adr/0006-frontend-blazor-wasm-mudblazor-bff.md)) | done |
| Component structure | `Features/<Module>` pages, `Layout/`, `Shared/` components, typed API clients ([FRONTEND.md §2](docs/architecture/FRONTEND.md#2-component-structure)) | done |
| Routing with authentication | `AuthorizeRouteView`, `RedirectToLogin`, role-based menu (`NavigationAreas`), pages guarded by policy (`[Authorize(Policy = ReadInventory)]`) | done |
| Secure sign-in | BFF with an HttpOnly cookie, no token in the browser ([ADR 0014](docs/adr/0014-browser-sign-in-through-bff-endpoints.md)); Playwright `SignInSmokeTest` checks scripts can't read it | done |
| Forms and validation | MudForm with the shared FluentValidation validators of `SmartSpare.ApiContracts` (same rules as the server) | done |
| Error handling | ProblemDetails → readable messages with "Reference: \<trace id\>"; 401 → sign-in, 403 → snackbar (`Http/Handlers.cs`) | done |
| Loading states | Busy buttons, progress bars, the parts grid's loading row, `data-interactive` once WebAssembly runs | done |
| Responsive layout | MudBlazor grid and responsive drawer; the parts grid becomes stacked cards on a phone; Playwright `MobileLayoutTest` at 390 × 844 | done |
| Accessibility | ARIA labels, visible focus, icons next to colour (`StatusChip`), WCAG 2.1 AA target | done for the existing pages |
| Adaptive UI (Web/Mobile) | The UI design specification [docs/ui/UI_DESIGN_SPECIFICATION.pdf](docs/ui/UI_DESIGN_SPECIFICATION.pdf) (rubric mapping, design tokens, component library with states, main screens on phone, tablet and desktop), the [screenshots](docs/ui/screenshots/README.md) of production, and the checks in Playwright `AdaptiveUiTest` ([FRONTEND.md §11](docs/architecture/FRONTEND.md#11-adaptive-ui)) | minimum done; maximum: three of four items met (device detection, display settings, one-hand use with bottom navigation), "any screen type" partly (foldables with the spanned Duo hinge-aware, ultrawide and 4K shown; smartwatches out of scope) |
| Tests | bUnit `tests/SmartSpare.Web.Tests` (27 tests); Playwright `tests/SmartSpare.E2E` (sign-in, API reference, mobile, parts catalogue) in CI job "End-to-end smoke test" | done |
| Server-side data grid | Inventory → Parts catalogue: `MudDataGrid` with server paging and search, loading and error states with the reference ([`InventoryPage.razor`](src/Web/SmartSpare.Web.Inventory/Features/Inventory/InventoryPage.razor), `InventoryClient`); bUnit `InventoryPageTests`, Playwright `PartsCatalogueTest` | done |
| Business screens | Inventory, Fleet, Procurement and Forecasting (stages 5–8); Reporting: the KPI dashboard `/reporting` (9b) | done; the audit ledger screen comes with 9d (#307) |

### API documentation

Details in [docs/api](docs/api/README.md).

| Requirement | Where | Status |
|---|---|---|
| Machine-readable API description | One OpenAPI 3.1 document per module at `/openapi/{module}.json`, and `/openapi/bff.json` for the session endpoints ([`ApiDocumentation.cs`](src/BuildingBlocks/SmartSpare.Infrastructure/Http/ApiDocumentation.cs), [ADR 0019](docs/adr/0019-public-api-documentation.md) and its amendment 1) | done |
| Interactive documentation | Scalar at `/scalar` with the session and every module document, nonce CSP, no CDN ([`ApiReference.cs`](src/BuildingBlocks/SmartSpare.Bff/ApiReference.cs)) | done |
| Version-controlled specification | The seven documents committed in [`docs/api/schemas/`](docs/api/schemas/), exported by `tools/export-openapi.sh`; `ApiSpecificationFileTests` fails when they drift from the code, and Redocly CLI lints them with zero problems ([`docs/api/redocly.yaml`](docs/api/redocly.yaml)) | done |
| Sign-in documented | `/bff/login`, `/bff/logout`, `/bff/me`, `/bff/antiforgery` with request and response examples, 400 `SS-AUTH-001`/`002`, 401, 429 with `Retry-After` ([`BffEndpoints.cs`](src/BuildingBlocks/SmartSpare.Bff/BffEndpoints.cs)) | done |
| Public, but endpoints protected | Documents anonymous in every environment; every `/api/v1` endpoint requires authorization (`ApiDocumentationTests`) | done |
| Versioning | Business API under `/api/v1/{module}`; operational endpoints marked and unversioned ([ADR 0012](docs/adr/0012-evolvability-principles.md)) | done |
| Errors documented | ProblemDetails (RFC 9457) with stable `code` values (`ProblemCodes`); the schema documents `code` and `traceId`, and every error response has an example ([`OpenApiConventions.cs`](src/BuildingBlocks/SmartSpare.Infrastructure/Http/OpenApiConventions.cs)) | done |
| Internal endpoints hidden | `/internal/*` excluded from documents and never routed by the gateway (`GatewayTests`) | done |
| Business endpoints described | Inventory: `GET /api/v1/inventory/parts` (search, paging), `/parts/{id}` (404 ProblemDetails), `/warehouses`, each with summary, parameters, typed responses, field descriptions and examples; `InventoryApiTests`, `ApiDocumentationTests` | done for Inventory reads; the rest with stages 5–9 |

### Forecasting (ML)

A short overview for reviewers: [docs/ml/ML_SUMMARY.md](docs/ml/ML_SUMMARY.md); each ML assessment criterion with its status,
where it is implemented and how to check it: [docs/ml/ML_CRITERIA.md](docs/ml/ML_CRITERIA.md). For the ML review: the current
short report and criteria map, and what changed after the review, in [docs/ml/review](docs/ml/review/CHANGES_AFTER_REVIEW.md).

What the model does, how it is evaluated and the results: [docs/ml/ML_REPORT.md](docs/ml/ML_REPORT.md), with a glossary of
the project's internal references in its section 11; the plan of the stage: [STAGE_8_PLAN](docs/stage-8/STAGE_8_PLAN.md).

SmartSpare forecasts the weekly demand of every hub × spare part 12 weeks ahead with an 80 % interval, derives safety stock and
reorder points from it, and recommends transfers and purchases. Eight statistical baselines (including Croston, SBA and TSB
for intermittent demand) compete with one global ML.NET FastTree model per series in a rolling-origin backtest: methods are
chosen on the validation origins and reported on held-out test origins, with RMSSE, MASE and bias.

**The result** (frozen evaluation dataset E1: 190,284 weekly demand rows, 7,219 hub × part series; final configuration,
trial 21 of a 24-trial search: 500 trees, 64 leaves, at least 40 examples per leaf, learning rate 0.0655, Tweedie power 1.86):
the per-series policy lies between −1.8 % and +1.5 % of the strongest benchmark, far from the 10 % the pre-registered gate
requires, so the statistical methods serve. The final test on the held-out origins (run once, 7 December 2026) supports
per-series choice in the intermittent class and on the series the model serves, by less than 1 % of RMSSE; on the real Car
Parts data the standalone model is the most accurate method on test in every class, and the gate still promotes none
([ML_REPORT 1.1 and 7](docs/ml/ML_REPORT.md#7-results-and-comparison)). Every figure is reproduced exactly by CI. Unit
coverage of business logic: 78.3 % against a gate of 77 %.

**The simulated business effect** (ten generated datasets, 280 runs, the rules fixed before the first run;
[SIMULATION_RESULTS](docs/ml/SIMULATION_RESULTS.md)):
- **Fill rate in the peak season (KPI-01): not met.** 82.38 % with EUR 5.41 M of stock, against a target of 92.0 %. Today's rules
  reach 74.99 % with EUR 5.70 M.
- **Non-moving stock (KPI-05):** 7.44 % against at most 10.0 %, met only when the parts still sell at another hub. When whole parts
  stop selling at every hub it is 26.43 %, not met.
- **Second condition of KPI-02: not met.** The simple benchmark forecast gives a higher fill rate, 84.36 % with EUR 5.81 M.
- The gate passed in 1 of 360 checks and the ML model made 0.002 % of the forecasts. The result shows the planning rules, transfers
  and statistical forecasts, not the ML model.

**Where the demand comes from.** Counter sales reach SmartSpare in two ways:
- the dealer's ERP or POS history, through the `demandHistory` CSV import (TR-01, `HISTORICAL_DEMAND` movements);
- **since v0.9.0, a counter sale recorded in the app** (#479): `POST /api/v1/inventory/sales` and the "Counter sale" form on a
  stock position post an `ISSUE_SALE` with its receipt number through the stock ledger. That needs `Inventory.Sale.Record`
  and the own hub, checked in the API and by `inventory.record_counter_sale` in the database.

Parts issued for service come from SmartSpare's own service orders (`ISSUE_SERVICE`), split into the planned kit and the rest.
All of these feed the weekly demand copy that the forecast reads; a recorded sale counts in the next forecast run
(`CounterSaleApiTests`). A scheduled pull from an ERP API is #480 (v0.11.0).

| Part | State |
|---|---|
| Baselines, metrics, rolling-origin backtest, intervals, safety stock and pooling (pure C#, unit-tested) | done, v0.8.0 |
| ML model: features, FastTree-Tweedie, reproducible single-threaded training, models stored in the database | done, v0.8.0 |
| Training job (`forecasting.train`, weekly), backtest results per class and set, promotion on validation; the full 2,000-SKU backtest as its own CI job (`tools/ml_backtest.sh`, results in the job summary) | done, v0.8.0 |
| Models API (list, details, pin with `Forecasting.Model.Manage`); the forecasting jobs in [FORECASTING_JOBS.md](docs/operations/FORECASTING_JOBS.md) | done, v0.8.0 |
| Category, calendar and peer-demand features with their ablation; the TSB + model combination | done, v0.8.0 |
| Hyperparameter search and learning curve | done, v0.8.0 |
| Feature importance and the reproducibility record | done, v0.8.0 |
| Experiment tracking in MLflow (local container; [FORECASTING_JOBS.md](docs/operations/FORECASTING_JOBS.md#experiment-tracking-mlflow)) | done, v0.8.0 |
| Forecast runs, recommendations with their explanation, prediction for a new series, decisions as events | done, v0.8.0 |
| The forecasting screens with the model comparison, the demo story from the real pipeline, monitoring and alerts | done, v0.8.0 |
| The pre-registered final test on E1, the real-data check on Car Parts, the full report | done, v0.8.0 ([ML_REPORT 7](docs/ml/ML_REPORT.md#7-results-and-comparison)) |
| The inventory simulation of KPI-01, KPI-05 and the second condition of KPI-02, shown as "Simulated" on the KPI dashboard | done, unreleased ([SIMULATION_RESULTS](docs/ml/SIMULATION_RESULTS.md), #645) |
| NFR02 at 20,000 SKUs: one run 17.4 s against 60 s, peak 437 MB ([ML_REPORT 4](docs/ml/ML_REPORT.md#4-methods)) | done, v0.9.0 (#488) |
| NFR01 in Azure with 50 users and 20,000 SKUs: slowest 95th percentile 562 ms against 2,000 ms ([LOAD_TEST](docs/operations/LOAD_TEST.md)) | met, measured on 25 December 2026; the time of a catalogue CSV upload (US03) is open (#308) |

## Cloud (Azure)

**Public URL:** <https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io> (sign in with a
[demo user](#sign-in-as-a-demo-user); API reference at `/scalar`). The apps scale to zero, so the first request after an idle
period waits for a cold start (measured below); on the review and defence days the gateway and Identity stay running.

Decisions: [ADR 0009](docs/adr/0009-azure-hosting-and-delivery.md) and its amendments (hosting, cost, least privilege, the
database's network, always-on windows), [ADR 0015](docs/adr/0015-deployment-topology-microservices-behind-yarp-gateway.md)
(topology), [ADR 0017](docs/adr/0017-rabbitmq-integration-event-transport.md) (broker),
[ADR 0018](docs/adr/0018-observability-with-the-grafana-stack.md) (observability),
[ADR 0020](docs/adr/0020-database-migrations-through-the-migration-runner-job.md) (migrations),
[ADR 0022](docs/adr/0022-azure-region-north-europe.md) (region). Templates and the full command reference:
[infra/README.md](infra/README.md).

### Architecture

```
            Internet (HTTPS 443)
                   │
        ┌──────────▼───────────┐   Container Apps environment cae-smartspare-prod (Consumption, North Europe)
        │ gateway (YARP + BFF) │   external ingress · cookie sign-in · antiforgery · rate limits · 0–3 replicas
        └──────────┬───────────┘
                   │ internal ingress, 2-minute ES256 internal token
   ┌────────┬──────┴───┬───────────┬─────────────┬───────────┐
identity inventory   fleet   procurement  forecasting  reporting      six services, 0–1 replicas each
   │         │         │          │            │           │
   └─────────┴────┬────┴──────────┴────────────┴───────────┘
                  │ TLS (VerifyFull), one login per service           ┌─────────────────────────────┐
     ┌────────────▼─────────────┐                                     │ Container Apps jobs (cron): │
     │ PostgreSQL 17 Flexible   │◄────────────────────────────────────┤ expiry, demand publish,     │
     │ Server B1ms, schema per  │                                     │ retention, purge, training, │
     │ module                   │                                     │ forecast run, migrations,   │
     └──────────────────────────┘                                     │ demo refresh                │
   integration events: Outbox → RabbitMQ (CloudAMQP) → Inbox          └─────────────────────────────┘
   telemetry: OpenTelemetry (OTLP) → Grafana Cloud · secrets: Key Vault references · images: ACR
```

Every module runs as its own service; the gateway is the only public endpoint. The services talk to each other through
integration events (transactional outbox, RabbitMQ, idempotent inbox) and, for reads during a request, through internal
HTTP with the caller's internal token. Consumers also wake on their RabbitMQ queues (KEDA). Scheduled work runs as
Container Apps jobs from the owning service's image (`--job <name>`), because an app at zero runs no timers.

### Deployed resources

All in the resource group `rg-smartspare-prod` (North Europe), created by [Bicep](infra/main.bicep) except the group itself.

| Resource | Name | Size and settings | Screenshots |
|---|---|---|---|
| Container Apps environment | `cae-smartspare-prod` | Consumption workload profile; no Log Analytics workspace (telemetry goes to Grafana Cloud) | [02](docs/cloud/images/02-container-apps.png), [08](docs/cloud/images/08-jobs.png) |
| Container App: gateway | `gateway` | 0.25 vCPU, 0.5 GiB; external ingress; 0–3 replicas (HTTP rule: 10 concurrent requests per replica); 1 minimum on the always-on days | [03](docs/cloud/images/03-gateway-replicas.png), [04](docs/cloud/images/04-gateway-ingress-https.png), [06](docs/cloud/images/06-gateway-scale.png), [18](docs/cloud/images/18-gateway-replicas-scale.png), [24](docs/cloud/images/24-start-page.png), [24b](docs/cloud/images/24b-start-page-version.png), [24c](docs/cloud/images/24c-sign-in.png) |
| Container Apps: services | `identity`, `inventory`, `fleet`, `procurement`, `forecasting`, `reporting` | 0.25 vCPU, 0.5 GiB; internal ingress; 0–1 replicas (HTTP rule; consumers also a RabbitMQ queue-length rule); Identity 1 minimum on the always-on days | [05](docs/cloud/images/05-inventory-ingress-internal.png), [07](docs/cloud/images/07-inventory-scale.png) |
| Container Apps jobs | 12 cron jobs (with `broker-metrics` since 9 December), `migrations`, `demo-refresh`, `demo-decisions` | listed in [infra/README.md](infra/README.md#scheduled-jobs-utc); 0.25 vCPU / 0.5 GiB, training 2 vCPU / 4 GiB | [08](docs/cloud/images/08-jobs.png), [09](docs/cloud/images/09-forecast-run-executions.png) |
| PostgreSQL Flexible Server | `psql-smartspare-prod` | PostgreSQL 17, Burstable B1ms (1 vCore, 2 GiB), 32 GiB storage, 7-day backups, TLS required | [10](docs/cloud/images/10-postgres-networking.png), [11](docs/cloud/images/11-postgres-require-secure-transport.png), [12](docs/cloud/images/12-postgres-connections.png), [12b](docs/cloud/images/12b-postgres-cpu.png), [12c](docs/cloud/images/12c-postgres-overview.png) |
| Container Registry | `acrsmartspareprod` | Basic; admin user off; the apps pull with their identities | [01](docs/cloud/images/01-resource-group.png) |
| Key Vault | `kv-smartspare-prod` | Standard, RBAC authorization, purge protection, 7-day soft delete; every secret and the gateway's Data Protection key | [13](docs/cloud/images/13-keyvault-secrets.png), [14](docs/cloud/images/14-keyvault-roles.png) |
| Storage account | `stsmartspareprod` | Standard LRS; the gateway's Data Protection key ring (no shared keys, no anonymous access) | [01](docs/cloud/images/01-resource-group.png) |
| Managed identities | `id-smartspare-prod-<app>` | one per app (the gateway, six services, the migrations image), shared by that image's jobs; each holds only the roles it needs | [14](docs/cloud/images/14-keyvault-roles.png), [15](docs/cloud/images/15-rg-roles-pipeline.png) |
| Budget | `budget-smartspare-prod` | €40 a month; e-mail alerts at 50, 80 and 100 % and at a 100 % forecast | [16](docs/cloud/images/16-budget.png), [16b](docs/cloud/images/16b-budget-alerts.png), [17](docs/cloud/images/17-cost-analysis.png) |

**Managed services outside Azure** (free plans): RabbitMQ on **CloudAMQP** "Little Lemur" (events between services) and
**Grafana Cloud** Free (logs, metrics, traces, dashboards, alerts). Both are reached over TLS with credentials kept in Key
Vault.

### Secrets

No secret is in the repository, an image or a workflow file. Every secret is a Key Vault secret, written once by the owner
with [`tools/azure-secrets.sh`](tools/azure-secrets.sh): generated values (database passwords, the internal-token key) never
leave the script, typed values are read without echo, nothing is printed or passed on a command line. Each app is configured
with only its own secrets, as Key Vault references through its managed identity; the role behind them (Key Vault Secrets User)
is granted on the whole vault, so the vault itself does not separate the apps (#16). The pipeline signs in to
Azure with OIDC (a federated credential for the GitHub environment `production`): no client secret exists. The only GitHub
secret is the PostgreSQL admin password, used by the deployment that creates the server. The list of secrets and who reads
each: [infra/README.md, Secrets](infra/README.md#secrets).

### Network

| What | Reachable from | Port | Protection |
|---|---|---|---|
| Gateway | the internet (external ingress) | 443; 80 redirects to HTTPS | TLS at the ingress, HttpOnly SameSite=Strict cookie, antiforgery, rate limits, CSP; forwarded headers trusted from the ingress only |
| Six services | inside the environment only (internal ingress) | 443 | the gateway's 2-minute ES256 internal token on every request; `/internal/*` never routed by the gateway |
| Jobs | nothing (outbound only) | — | — |
| PostgreSQL | public endpoint with the firewall rule "Allow Azure services" (0.0.0.0) | 5432 | TLS required by the server and verified by the clients (`SSL Mode=VerifyFull`); one login per service with its own generated password; the admin login used only by the migrations job's bootstrap |
| Key Vault, Storage, Registry | public endpoints | 443 | Entra ID and RBAC only (no access keys, no admin user, no anonymous access) |

**The PostgreSQL firewall rule and its trade-off.** A Container Apps environment without its own virtual network has no
fixed outbound IP address, so the server cannot allow-list our apps by address. The rule "Allow Azure services" admits
connections from Azure's address space, which includes other customers' services; what protects the data is TLS, a strong
password per login and the absence of any app using the admin login. The upgrade path is private access: the environment in
a virtual network and the server in a delegated subnet without a public endpoint, about €24 a month more; a NAT gateway with
a fixed outbound IP would cost about €58 more. Both were rejected against the €35 monthly target
([ADR 0009 amendment 2](docs/adr/0009-azure-hosting-and-delivery.md)).

### Deployment from zero

Two scripts for the owner's one-time steps and GitHub Actions workflows for everything else, the same for every
deployment. Commands and details: [infra/README.md, First deployment](infra/README.md#first-deployment-from-zero).

1. **Bootstrap** (owner, once): `tools/azure-bootstrap.sh "<subscription name>"` registers the resource providers, creates
   the resource group, the app registration with its federated credential, the pipeline's two roles on that group only
   (Contributor; Role Based Access Control Administrator limited by a condition to the four roles the templates assign), the
   GitHub environment and variables, and the admin password secret. It ends with a checklist and is safe to run again.
2. **Phase 1, the platform:** `infra.yml` with `phase=platform` (registry, Key Vault, storage, PostgreSQL, environment,
   identities, budget).
3. **Secrets** (owner): `tools/azure-secrets.sh rg-smartspare-prod` writes every secret into Key Vault.
4. **Images:** `images.yml` builds and pushes all eight images (gateway, six services, migrations) at one commit.
5. **Phase 2, the apps and jobs:** `infra.yml` with `phase=apps` at the same commit; its output is the public URL.
6. **Database:** `deploy-migrations.yml` creates the logins and migrates every module (MigrationRunner job, ADR 0020).
7. **Services:** each `deploy-<service>.yml`: quality gates, image, the module's migrations, new revision, then a smoke test
   that waits for the revision and requires the service's own readiness through the gateway.
8. **Data:** `run-job.yml` with `demo-refresh`, `inventory-demand-publish`, `forecasting-train`, `forecasting-forecast-run`,
   `demo-decisions`.

A redeploy from zero takes about 1.5–2 hours, mostly the image builds, the first migration and the training.

**Daily deploy (from 10 December 2026).** `DEPLOY_ON_PUSH=false`, and `gh workflow run daily-deploy.yml --ref main` deploys
every service changed since its last deployment, once a day ([DEPLOYMENT.md](docs/operations/DEPLOYMENT.md), ADR 0009
amendment 6).

**Automatic deployment.** With the repository variable `DEPLOY_ON_PUSH=true`, every push to `main` deploys what it changed:

- **On push, per service:** each `deploy-<service>.yml` has a path filter generated from that service's project references
  (`tools/generate_deploy_workflows.py`; CI fails if a filter is stale), so a change deploys only the services built from
  it. Each run: the quality gates, the image, the module's migrations, a new revision, the smoke test through the gateway,
  then the service's cron and manual jobs move to the new image. `deploy-migrations.yml` runs when the migration runner, the
  Platform's SQL or the demo dataset change.
- **Manual:** `infra.yml` (the Bicep templates; phase 2 needs the images of the same commit), `images.yml`, the first
  migrations run that bootstraps the logins, `run-job.yml`, `always-on.yml` by hand, `load-test.yml`, `cold-start.yml` and
  `fault-tolerance.yml`.
- **A revision that fails to start:** Container Apps runs one revision at a time and moves the traffic only when the new
  revision is ready, so a revision whose startup or readiness probe fails never serves a request; the previous revision
  keeps serving. The smoke test then fails the workflow run, and the jobs stay on the previous image.
- **A revision that starts but fails the smoke test** (ready, yet the page or its readiness through the gateway is wrong)
  **already has the traffic**: single revision mode switched to it when it became ready. The workflow run fails and the
  jobs stay on the previous image, but the app serves the new revision until it is rolled back by hand:
  `az containerapp update --name <app> --resource-group rg-smartspare-prod --image <registry>/smartspare/<app>:<previous
  commit>` (the previous tag is in the app's revision list, `az containerapp revision list`). Blue-green with revision
  labels or an automatic rollback is planned after v0.8.0 (STAGE_8_PLAN 15.36).
- **Two pushes in a row:** each deploy workflow has its own concurrency group with `cancel-in-progress: false`, so a second
  run waits until the first has finished; a run is never cancelled mid-migration. GitHub keeps one waiting run per group:
  a third push replaces the waiting one (which never started), and the newest commit deploys everything before it. Two
  migration runs of the same module (a service's deploy and `deploy-migrations.yml` after one push) wait for each other on
  the module's history table lock (EF Core's migration lock, `LOCK TABLE` in Npgsql).
- **Only `main` deploys:** the `production` environment, which holds the Azure OIDC login and the production secrets,
  accepts only the `main` branch (a deployment branch policy); `tools/check_docs.py` fails if a workflow that uses it can
  cancel a run or runs it for a pull request.

### Scaling, cold start and availability

- **Scale to zero and out:** every app scales to zero when idle. The gateway scales out to three replicas on HTTP load (it
  holds no database connection, and its key ring is in Blob Storage, so any replica serves any session); the services stay
  at one replica because PostgreSQL B1ms allows 35 connections. **Load test** (`load-test.yml`, run [47583576386](https://github.com/sgorgun/SmartSpare/actions/runs/47583576386), 60 parallel streams of
  `GET /` for 180 s): the gateway went from 1 to 3 replicas within about 12 seconds and served 19,671 requests (109 a second,
  all 200; average 0.55 s, slowest 6.8 s), using about 362 vCPU-seconds of the 180,000 free each month. It stayed at 3 for
  the 6 minutes observed after the load; the scale-in after the cool-down is shown by the next run ([47586687317](https://github.com/sgorgun/SmartSpare/actions/runs/47586687317)), which observes for 15
  minutes.
- **Response time under load (NFR01), met:** 50 users for 10 minutes on 20,032 parts on 25 December 2026 (run
  [51777693129](https://github.com/sgorgun/SmartSpare/actions/runs/51777693129); conditions and limits in [LOAD_TEST.md](docs/operations/LOAD_TEST.md)):

  | Request | Requests | p95 (limit 2,000 ms) | Errors |
  |---|---:|---:|---:|
  | Catalogue search | 4,933 | 302 ms | 0 % |
  | Stock look-up | 3,513 | 562 ms | 0 % |
  | Engine-hours reading | 920 | 250 ms | 0 % |
  | Change of one part (US03) | 139 | 341 ms | 0 % |

- **Cold start**, measured on this deployment by workflow runs:

  | Step | Cold | Warm | Runs |
  |---|---|---|---|
  | First page (the gateway starting from zero) | 24.8 s | not measured by a run | cold-start [47948656974](https://github.com/sgorgun/SmartSpare/actions/runs/47948656974) (every app at zero) |
  | Sign-in (Identity starting from zero) | 22.9 s | not measured by a run | cold-start [47948656974](https://github.com/sgorgun/SmartSpare/actions/runs/47948656974) |
  | `/warmup` (every service from zero) | 39 s and 53 s | 8–23 ms per service | the scheduled warm-ups [48208461299](https://github.com/sgorgun/SmartSpare/actions/runs/48208461299) (01:52 UTC) and [48159527441](https://github.com/sgorgun/SmartSpare/actions/runs/48159527441) (20:56 UTC), the duration of their call; warm: the demo walk [48364591483](https://github.com/sgorgun/SmartSpare/actions/runs/48364591483) |

  Earlier figures without a run (26.4 s, 29.2 s, 47 s) were replaced by these on 9 December.

- **Always-on windows:** on the review and defence days the gateway and Identity keep one replica running, so neither the
  first page nor the sign-in waits; the days are in [`infra/always-on-windows.txt`](infra/always-on-windows.txt), applied daily
  by `always-on.yml` and switchable by hand with one workflow run (`mode=on|off|auto`). On other days `warm-up.yml` wakes every
  app before a demo (and weekly).
- **Module cold starts:** each service scales to zero on its own, so before ADR 0009 amendment 4 every module's first page
  waited for its own service. Now the app loading (the sign-in page included, ADR 0009 amendment 5) wakes every service in
  the background, in
  the always-on windows each service stays up 45 minutes after its last request, and a request waiting longer than three
  seconds shows "Starting the service, this can take up to 30 seconds." Measured with `cold-start.yml` after every app had
  been idle:

  | Page (first visit after sign-in) | Before | Wake on sign-in (amendment 4) | Wake on the sign-in page (amendment 5) |
  |---|---|---|---|
  | Parts | 19.6 s | 11.1 s | 2.6 s |
  | Stock (same service as Parts) | 0.4 s | 0.4 s | 1.1 s |
  | Purchase orders | 25.4 s | 26.2 s | 2.8 s |
  | Service orders | 25.8 s | 3.0 s | 2.4 s |
  | Forecasting | 26.1 s | 2.5 s | 2.2 s |

  Since amendment 5 the services start when the sign-in page opens, so after a long pause the wait is at the start instead:
  with all seven apps at zero, the first page took 24.8 s (the gateway starting) and the sign-in 22.9 s (Identity starting),
  and every module page then opened in 1.1–2.8 s (run [47948656974](https://github.com/sgorgun/SmartSpare/actions/runs/47948656974), 8 December). On 25 December, with 20,032 parts loaded,
  the first page took 30.7 s, the sign-in 16.9 s and each first module page 1.2–3.2 s (run [51782745034](https://github.com/sgorgun/SmartSpare/actions/runs/51782745034)). In the always-on windows the gateway and Identity are
  already up. Keeping every service always on would cost about €27 a month more (ADR 0009 amendment 4, not built).
- **Health:** every app has startup, liveness and readiness probes on `/health/live` and `/health/ready` (database, broker,
  outbox state); Container Apps restarts a replica whose liveness probe fails.
- **Fault tolerance:** events are written to the outbox in the same transaction as the data and delivered with retries and
  back-off, so a broker outage delays events but loses none; consumers are idempotent (inbox). `fault-tolerance.yml`
  (`tools/fault-tolerance.sh`) runs four scenarios against the deployment, checks each and undoes every change:

  | Scenario | Result |
  |---|---|
  | 1. Restart the gateway's and Inventory's active revisions | passed: new replicas after 3 s; the session signed in before and the data answered at once |
  | 2. Point Reporting's liveness probe at a missing path | passed: Container Apps restarted the container after 92 s (restart count 0 → 1); configuration restored |
  | 3. Cut Forecasting off the broker for 3 minutes during a forecast run | passed: the run stayed Running during the outage, its events waiting in the outbox, and Succeeded 61 s after the broker returned |
  | 4. Redeploy Identity and the gateway (new revisions) | passed: both ready; the session signed in before still works and the data is unchanged |

  The first runs found two real defects, fixed before this result: a cold Identity turned the sign-in into 503 because
  app-to-app calls gave up after 30 s (now 60 s per attempt, 90 s in total), and a forecast run interrupted by a rolling
  update stayed Running until the next request (the run trigger now passes again once the old worker's lease has run out).
- **External uptime check:** Grafana Cloud Synthetic Monitoring checks the public URL once an hour from Frankfurt and alerts
  the owner by e-mail when it fails or stops reporting ([`infra/grafana/uptime.tf`](infra/grafana/uptime.tf), applied with
  `tools/grafana-cloud.sh`; [setup](infra/grafana/README.md#4-the-hourly-uptime-check-of-the-public-url)).

### Monitoring and logging

- **Logs, metrics and traces** go from every app and job to **Grafana Cloud** over OpenTelemetry (OTLP): Loki, Prometheus-
  compatible metrics and Tempo, with provisioned dashboards (ASP.NET Core, per-service rate, errors and duration, messaging,
  business KPIs, free-tier usage) and alert rules delivered by e-mail and Telegram, provisioned by Terraform
  ([infra/grafana](infra/grafana)). A ProblemDetails response carries its trace id, shown in the UI as "Reference"
  ([TRACING.md](docs/operations/TRACING.md)).
- **Container Apps' own log destination is off:** sending console and system logs to a Log Analytics workspace is billed per
  GB ingested, while the same logs already reach Grafana Cloud's free tier; the environment therefore has no workspace.
- **Azure Monitor metrics** need no workspace and are available in the portal for every app (replicas, requests, CPU,
  memory, restarts) and for PostgreSQL (CPU, memory, connections, storage).

### Cost control and teardown

| Item | Monthly |
|---|---|
| PostgreSQL B1ms, 32 GiB storage, backups | about €17–18 |
| Container Registry Basic | about €4.6 |
| Container Apps (apps and jobs) | €0 within the monthly free grant; about €0.36 a day for the two always-on replicas on window days |
| Key Vault, Storage | under €0.50 |
| CloudAMQP, Grafana Cloud | €0 (free plans) |
| **Total** | **about €22–23** in a month without a window, about €28 in December |

**Registry size.** Every deploy pushes new images, so `registry-cleanup.yml` (Sundays and Wednesdays 10:41 UTC, and by hand as a
dry run) keeps per repository every image an app or job uses plus the newest five tags, deletes the rest, untagged
manifests included, and prints the registry's size before and after (Basic includes 10 GiB).

The budget (€40) alerts the owner by e-mail at 50, 80 and 100 % of actual cost and at a 100 % forecast. The pipeline's
identity cannot create anything outside `rg-smartspare-prod`. **Teardown** after the review removes every paid resource:
first `gh variable set DEPLOY_ON_PUSH -R sgorgun/SmartSpare --body false`, so no push tries to deploy into a deleted group,
then `az group delete --name rg-smartspare-prod --yes` (Key Vault keeps the vault soft-deleted for 7 days, so its name is
reserved until then). Before the pre-defence the environment is deployed again from zero with the same scripts and workflows, as
proof that the deployment is reproducible.

### Evidence

Screenshots under [`docs/cloud/images`](docs/cloud/images), with secrets, keys, connection strings and subscription and
tenant IDs redacted: 33 shots of 9 December 2026 (resource group, environment and apps, ingress and scaling, PostgreSQL
networking and metrics, Key Vault secret names and roles, budget and cost, Grafana dashboards, trace and the 11 alert
rules, a deploy run, the fault-tolerance results, the public start page); the [shot list](docs/cloud/images/README.md)
says what each one shows. They are linked from [Deployed resources](#deployed-resources) and the cloud criteria below.

### Cloud criteria

Each item of the course's cloud requirements, where it is implemented and how to check it. Results that come from tests still
to be run are marked as such.

**Minimum requirements**

| # | Requirement | Where it is implemented | How to check |
|---|---|---|---|
| 1 | Deploy, configure and operate an application in a cloud environment | Azure (North Europe): Container Apps, PostgreSQL Flexible Server, Key Vault, Container Registry, Storage; operated through GitHub Actions ([Deployment from zero](#deployment-from-zero)) | the resource group `rg-smartspare-prod`; the Actions runs of `infra.yml`, the deploy workflows and `run-job.yml`; screenshots [01](docs/cloud/images/01-resource-group.png), [02](docs/cloud/images/02-container-apps.png) |
| 2 | At least one component deployed and reachable through a public URL | the full stack (gateway with the web client, six services, jobs); the gateway's external ingress | open the [public URL](#cloud-azure) and sign in as a [demo user](#sign-in-as-a-demo-user); screenshots [24](docs/cloud/images/24-start-page.png), [24b](docs/cloud/images/24b-start-page-version.png), [24c](docs/cloud/images/24c-sign-in.png) |
| 3 | Documentation of every deployment step and configuration, enough to reproduce the environment | [Deployment from zero](#deployment-from-zero) and [infra/README.md](infra/README.md) (commands, secrets, jobs, network, cold start, teardown) | follow the eight steps; each names its script or workflow |
| 4 | At least one managed cloud service | Azure Database for PostgreSQL Flexible Server, Azure Container Registry, Key Vault, Blob Storage, Container Apps (managed runtime); CloudAMQP (managed RabbitMQ) | [Deployed resources](#deployed-resources); screenshots [01](docs/cloud/images/01-resource-group.png), [12c](docs/cloud/images/12c-postgres-overview.png) |
| 5 | Sensitive configuration stored with cloud-native mechanisms; no credentials in the repository | Key Vault references read by managed identities; OIDC federated sign-in for the pipeline (no client secret); [`tools/azure-secrets.sh`](tools/azure-secrets.sh) writes the secrets without printing them; a gitleaks scan of the whole history with its reviewed false positives in [`.gitleaksignore`](.gitleaksignore) ([Secrets](#secrets)) | Key Vault shows secret names only; `gitleaks git` over the repository reports nothing beyond `.gitleaksignore`; screenshots [13](docs/cloud/images/13-keyvault-secrets.png), [14](docs/cloud/images/14-keyvault-roles.png) |
| 6 | Git repository with visible history; documentation of the cloud architecture and every deployed resource | this repository (GitHub Flow, one PR per change, rebase-merged); [Architecture](#architecture) and [Deployed resources](#deployed-resources) | the commit history and closed pull requests |
| 7 | Consistently reachable during evaluation; network settings for secure availability | external ingress for the gateway only (443, HTTP redirected), internal ingress for the services, the PostgreSQL firewall rule with TLS required ([Network](#network)); always-on windows for the review days, warm-up and smoke tests ([Scaling, cold start and availability](#scaling-cold-start-and-availability)) | the public URL on a review day; the services have no public URL; PostgreSQL refuses non-TLS connections; screenshots [04](docs/cloud/images/04-gateway-ingress-https.png), [05](docs/cloud/images/05-inventory-ingress-internal.png), [10](docs/cloud/images/10-postgres-networking.png), [11](docs/cloud/images/11-postgres-require-secure-transport.png) |
| 8 | No unnecessary paid resources running during or after evaluation | every app scales to zero outside the always-on windows; no Log Analytics workspace, NAT gateway or virtual network; the 15-minute broker-metrics job stays within the Container Apps free grant; budget alerts; teardown deletes the one resource group ([Cost control and teardown](#cost-control-and-teardown)) | the cost table and the budget in Cost Management; replica counts at zero when idle; screenshots [06](docs/cloud/images/06-gateway-scale.png), [16](docs/cloud/images/16-budget.png), [16b](docs/cloud/images/16b-budget-alerts.png), [17](docs/cloud/images/17-cost-analysis.png) |

**Maximum requirements**

| # | Requirement | Where it is implemented | How to check |
|---|---|---|---|
| 1 | Full stack in containers or orchestration, with CI/CD for automated, reliable delivery | one container image per service (chiseled Ubuntu, non-root) on Azure Container Apps; [ci.yml](.github/workflows/ci.yml) gates every change, `images.yml`, a generated `deploy-<service>.yml` per service (gates, image, module migrations, new revision, its jobs, smoke test) and `deploy-migrations.yml` | the Actions runs: a deploy run's steps and its smoke test; screenshots [22](docs/cloud/images/22-deploy-gateway-run.png) |
| 2 | At least two different managed cloud services in a multi-service architecture | PostgreSQL Flexible Server (data), Key Vault (secrets), Container Registry (images), Blob Storage (the gateway's key ring), CloudAMQP (events between the services), Grafana Cloud (telemetry) | [Architecture](#architecture): a forecast run sends its planning snapshot as events between three services through CloudAMQP and stores the result in PostgreSQL |
| 3 | Infrastructure as Code, reproducible | Bicep: [main.bicep](infra/main.bicep), [platform](infra/modules/platform.bicep), [apps](infra/modules/apps.bicep), [budget](infra/modules/budget.bicep), built and linted on every infrastructure PR and checked with what-if from `main` before a deploy; Grafana Cloud by Terraform ([infra/grafana](infra/grafana)) | `infra.yml` runs; `az bicep build --file infra/main.bicep` |
| 4 | Cloud-native monitoring and logging; automated restarts or auto-scaling; basic fault-tolerance testing | OpenTelemetry to Grafana Cloud, Azure Monitor metrics ([Monitoring and logging](#monitoring-and-logging)); liveness, readiness and startup probes with automatic restarts; scale to zero, the gateway 0–3 on HTTP load (load test: 1 → 3 replicas), consumers on queue length; the fault-tolerance test passes four scenarios (revision restarts, a failing liveness probe, a broker outage during a forecast run, a redeploy) | the load-test result and the fault-tolerance table in [Scaling](#scaling-cold-start-and-availability); `fault-tolerance.yml`; screenshots [06](docs/cloud/images/06-gateway-scale.png), [07](docs/cloud/images/07-inventory-scale.png), [18](docs/cloud/images/18-gateway-replicas-scale.png), [19](docs/cloud/images/19-grafana-overview.png), [19b](docs/cloud/images/19b-grafana-messaging.png), [20](docs/cloud/images/20-grafana-trace.png), [21](docs/cloud/images/21-grafana-alert-rules.png), [21b](docs/cloud/images/21b-grafana-alert-rules.png), [21c](docs/cloud/images/21c-grafana-alert-rules.png), [23](docs/cloud/images/23-fault-tolerance-results.png), [23b](docs/cloud/images/23b-fault-tolerance-run.png) |
| 5 | IAM roles and least privilege, minimal cost, documented security measures | the pipeline holds Contributor and a condition-limited RBAC Administrator on one resource group only; one managed identity per app with only AcrPull, Key Vault Secrets User and (gateway) Blob and key roles; per-service database logins; cost in [Cost control and teardown](#cost-control-and-teardown); security in [Secrets](#secrets) and [Network](#network) ([ADR 0009 amendment 2](docs/adr/0009-azure-hosting-and-delivery.md)) | the bootstrap script's checklist; the resource group's role assignments; screenshots [14](docs/cloud/images/14-keyvault-roles.png), [15](docs/cloud/images/15-rg-roles-pipeline.png), [17](docs/cloud/images/17-cost-analysis.png) |
| 6 | Evidence through screenshots with sensitive information redacted | [`docs/cloud/images`](docs/cloud/images): 33 redacted screenshots of 9 December 2026, with the redaction rules and the shot list | the [shot list](docs/cloud/images/README.md) |
| 7 | Scripts or configurations for full reproducibility | [`tools/azure-bootstrap.sh`](tools/azure-bootstrap.sh), [`tools/azure-secrets.sh`](tools/azure-secrets.sh), the Bicep templates and the workflows deploy the environment from zero; a redeploy from zero before the pre-defence proves it | [Deployment from zero](#deployment-from-zero) |

**Penalties and how they are avoided**

| Penalty | How it is avoided | How to check |
|---|---|---|
| Application not reachable via cloud URL (−2) | public external ingress; always-on windows on the review days; warm-up; smoke test after every deploy; external uptime check with an alert (Synthetic Monitoring, hourly) | the public URL; the check `smartspare-gateway` in Grafana Cloud |
| No use of any managed cloud service (−1) | six managed services (minimum 4, maximum 2) | [Deployed resources](#deployed-resources) |
| Missing cloud setup description (−1) | this section and [infra/README.md](infra/README.md) | this section |
| Credentials exposed in repository (−2) | Key Vault, managed identities, OIDC; a gitleaks scan of the whole history (`.gitleaksignore`) | `gitleaks git` over the repository |
| Legacy or unsupported cloud services (−1) | current services only: Container Apps (Consumption workload profile), PostgreSQL 17 Flexible Server, Key Vault with RBAC authorization, .NET 10 LTS, azure/login v3 on Node.js 24 | [Deployed resources](#deployed-resources); the API versions in the Bicep templates |
| Application fails after restart or deployment (−1) | sessions survive a restart or a new revision (Data Protection key ring in Blob Storage, data in PostgreSQL); the smoke test fails a deploy whose revision is not ready; app-to-app calls wait for a cold start; an interrupted forecast run resumes; the fault-tolerance test's restart and redeploy scenarios pass | `fault-tolerance.yml` scenarios 1 and 4 |
| Hardcoded local paths, no environment variables (−1) | all configuration comes from environment variables and Key Vault references set in [apps.bicep](infra/modules/apps.bicep) (connection strings, broker, telemetry, keys); no local path in the images | the `env` blocks in apps.bicep; an app's Environment variables in the portal |
| Running unnecessary resources leading to waste (−1) | scale to zero, budget alerts, no idle paid add-ons, teardown of the one resource group | minimum requirement 8 |

## Quick start (application)

Prerequisites: .NET 10 SDK (version pinned in `global.json`), Docker Desktop (running) and the Aspire 17 CLI bundle
(`~/.aspire`): since Aspire 17 the AppHost is a plain .NET project, and `dotnet run` starts the dashboard and the
orchestrator from that bundle ([migration guide](https://aspire.dev/integrations/dotnet/migrate-dotnet-project-resource/)).

**The real system**, as in production: the gateway, the six services, RabbitMQ and the Grafana stack:

```bash
dotnet run --project src/SmartSpare.AppHost -- --topology services   # the gateway answers at https://localhost:7090
```

**The fast development start**, the default: all modules in one process, `SmartSpare.Host`:

```bash
dotnet run --project src/SmartSpare.AppHost                          # the host answers at https://localhost:7080
```

Either way the AppHost starts PostgreSQL 17, runs `SmartSpare.MigrationRunner` (cluster bootstrap and the EF Core migrations
of every module) and starts the gateway and the services, or the host, once the migrations have finished. The Aspire
dashboard opens in the browser and lists the `gateway` or the `host` resource with its URL. Every module's API is under `/api/v1/<module>/` (`identity`, `inventory`,
`fleet`, `procurement`, `forecasting`, `reporting`) and needs a signed-in user; health probes `/health/live` and `/health/ready`, the OpenAPI documents `/openapi/<module>.json` and the API
reference `/scalar` need no sign-in, in every environment (ADR 0019).

**Troubleshooting:** after a WSL or Docker restart, the AppHost may leave `migrations` and `host` waiting because the
persistent `postgres` container stayed stopped; start it with **Start resource** on the `postgres` row in the dashboard.
If it still doesn't start (`docker start smartspare-postgres` reports "network … not found"), stop the AppHost and remove
only the container, `docker rm smartspare-postgres`: the data stays in the volume `smartspare-postgres17-data`, and the
next AppHost start recreates the container on it.

To run the host alone, without Aspire: `dotnet run --project src/Bootstrapper/SmartSpare.Host` (https://localhost:7080; the
session cookies are `Secure`, so the default launch profile is HTTPS).

### The services topology

Production runs every module as its own service behind the gateway (ADR 0015). `--topology services` (the first command
above) starts the same system locally:
- `gateway` at https://localhost:7090: sign-in, the web app, `/scalar`, `/warmup`;
- the six services `identity` … `reporting`, each on its own database login and only reachable through the gateway;
- `messaging`: RabbitMQ 4.4 with the management UI;
- the observability stack of ADR 0018:
  - `otelcollector`, which forwards everything to the services below and to the Aspire dashboard;
  - `prometheus`, `loki` and `tempo`;
  - `grafana`, with the SmartSpare dashboards and alert rules from `infra/observability/` (anonymous viewer; the admin
    password is the `grafana-admin-password` parameter).

To try the diagnostics probe, sign in and `POST /api/identity/diagnostics/probe` through the gateway. Its trace in Tempo
goes gateway → Identity, and the delivery's trace (publish → Inventory) links to it ([TRACING.md](docs/operations/TRACING.md)).

To use CloudAMQP instead of the local broker, give the AppHost the instance's URL:

```bash
dotnet user-secrets set ConnectionStrings:messaging "amqps://<user>:<password>@<host>/<vhost>" --project src/SmartSpare.AppHost
```

The services then declare their queues on that instance ([BROKER.md](docs/operations/BROKER.md)). Remove the secret to
use the local broker again. The `broker-metrics` resource, started from the Aspire dashboard, runs the broker metrics job
once against whichever broker is configured.

To also send the telemetry to a Grafana Cloud stack, give the AppHost the stack's OTLP endpoint, instance id and an
access policy token with write scopes only ([infra/grafana](infra/grafana/README.md), which also provisions the stack's
dashboards and alert rules with Terraform):

```bash
dotnet user-secrets set GrafanaCloud:OtlpEndpoint "https://otlp-gateway-<region>.grafana.net/otlp" --project src/SmartSpare.AppHost
dotnet user-secrets set GrafanaCloud:InstanceId "<instance id>" --project src/SmartSpare.AppHost
dotnet user-secrets set GrafanaCloud:Token "<access policy token>" --project src/SmartSpare.AppHost
```

Without these secrets nothing leaves the machine.

If the AppHost is stopped abruptly, its containers can stay behind. Remove them with
`docker rm -f $(docker ps -aq --filter name=otelcollector- --filter name=prometheus- --filter name=loki- --filter name=tempo- --filter name=grafana- --filter name=messaging-)`.
The data stays in the `smartspare-*` volumes.

### Sign in as a demo user

1. Start everything: `dotnet run --project src/SmartSpare.AppHost -- --topology services`, or without the option for the
   fast development start (Docker running). The Aspire dashboard opens.
2. Load the demo data once: on the `postgres` resource, open the menu "..." and run **Load demo data** (details in the
   database quick start below).
3. Look up the demo users' password: the AppHost parameter `demo-user-password`, under **Parameters** in the dashboard.
   To choose your own, run `dotnet user-secrets set Parameters:demo-user-password <value> --project src/SmartSpare.AppHost`
   before loading the demo data.
4. Open https://localhost:7090 (the `gateway` link in the dashboard), or https://localhost:7080 (the `host` link) after the
   fast development start. You are sent to the sign-in page.
5. Sign in, for example as `tomas.radzevicius` (brand manager: every area) or `lukas.vaitkus` (warehouse keeper:
   inventory, procurement, reporting). The menu follows the user's roles; every endpoint checks its own policy on the
   server. Sign out from the account menu at the top right.

**Demo users.** Every account is created from an employee, and its rights follow from the organisation (ADR 0026): roles
from the employee's position, brand scope from brand-manager assignments, hubs from keeper or service-base assignments.
All of them sign in with the AppHost parameter `demo-user-password`; no password is stored in Git. Reads are never
scoped: every role sees every hub and brand; the brands and hubs below limit approvals and stock changes.

| User | Employee | Position | Roles | Brand scope | Hubs (write access) |
|---|---|---|---|---|---|
| `tomas.radzevicius` | E0001 | Brand manager | BRAND_MANAGER | CLAAS, LEMKEN | — |
| `rasa.kazlauskiene` | E0002 | Brand manager | BRAND_MANAGER | JD, VAD | — |
| `darius.petraitis` | E0003 | Commercial director | BRAND_MANAGER, SPONSOR | FENDT, MF, CASE, NH | — |
| `mantas.petrauskas` | E0004 | Service engineer | SERVICE_ENGINEER | — | PNV (service base) |
| `jonas.balciunas` | E0005 | Service engineer | SERVICE_ENGINEER | — | KNS (service base) |
| `egle.stankeviciute` | E0006 | Warehouse keeper | WAREHOUSE_KEEPER | — | KLP (keeper) |
| `lukas.vaitkus` | E0007 | Warehouse keeper | WAREHOUSE_KEEPER | — | PNV (keeper) |
| `ruta.jankauskaite` | E0008 | Warehouse keeper | WAREHOUSE_KEEPER | — | VLN (keeper) |
| `ignas.zukauskas` | E0009 | Inventory planner | INVENTORY_PLANNER | — | — |
| `vida.mockute` | E0010 | Managing director | SPONSOR | — | — |
| `admin.smartspare` | E0011 | System administrator | ADMINISTRATOR | — | every hub (administrator) |
| `paulius.urbonas` | E0012 | (left, anonymised) | — | — | cannot sign in |
| `superadmin.smartspare` | E0013 | Superadministrator | SUPERADMINISTRATOR (every permission) | every brand | every hub |

`superadmin.smartspare` is **emergency access, not for daily work** (ADR 0028). It signs in with the separate parameter
`superadmin-password` (Key Vault in Azure), never with `demo-user-password`. Only another superadministrator can move
someone into or out of that position, and the database invariants and the four-eyes rule still bind it.

Eight more employees (E0101–E0108, an accountant, workshop foremen, keepers of UTN and MRJ, a planner) have no account:
not every employee works in SmartSpare. The table matches T001, whose rights `AccessMatrixTests` checks on every build.

An error message ends with `Reference: <trace id>`; [docs/operations/TRACING.md](docs/operations/TRACING.md) shows how
to find that request's trace. The same flow runs in CI as a Playwright test in Chromium (`tools/check.sh e2e`).

### Sign-in endpoints (BFF)

The browser signs in through the BFF endpoints of the gateway ([ADR 0014](docs/adr/0014-browser-sign-in-through-bff-endpoints.md),
[ADR 0016](docs/adr/0016-authentication-behind-the-gateway.md)): `GET /bff/antiforgery` returns a request token,
`POST /bff/login` with `{ "userName", "password", "rememberMe" }` and the token in the `X-XSRF-TOKEN` header sets the
HttpOnly cookie `__Host-SmartSpare`, `GET /bff/me` shows the session, and `POST /bff/logout` ends it. The cookie and
antiforgery cookies are `Secure`, so use the HTTPS URL. Demo users and their password: see the database quick start.
The OpenAPI document `/openapi/bff.json` describes these endpoints with examples and every error; `/scalar` shows it
first.

Module endpoints also accept an **internal token** (`Authorization: Bearer`), the 2-minute ES256 token the gateway
mints. `SmartSpare.Host` validates it with a key that never lives in a file of the repository. Without a
key, every bearer token is rejected, which is the safe default. To try the token path locally, put a P-256 key into the
host's user secrets:

```bash
openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt > key.pem
dotnet user-secrets set InternalTokens:SigningKey "$(cat key.pem)" --project src/Bootstrapper/SmartSpare.Host
rm key.pem
```

Services get only the public key as a JWKS document (`InternalTokens:Jwks`).

**Data Protection keys** (cookies and antiforgery tokens, #22). With a database, the host keeps its key ring in
`iam.data_protection_keys` under the application name `SmartSpare`, so every instance of the host accepts the others'
cookies. Protection of the keys at rest is configured per environment in the section `DataProtection`:

| Setting | Effect |
|---|---|
| none (local development) | keys stored unencrypted in the table (readable only by the API login) |
| `DataProtection:CertificatePath` + `DataProtection:CertificatePassword` (secret) | keys encrypted with the certificate from a PFX file |
| `DataProtection:CertificateThumbprint` | keys encrypted with a certificate from the CurrentUser\My store |
| `DataProtection:UseKeyVault` | refused until stage 10, when the production Key Vault exists |

The gateway keeps its key ring in a directory (`DataProtection:KeysDirectory`, locally under `%LOCALAPPDATA%/SmartSpare/gateway-keys`); in Azure it moves to Blob Storage, protected with Key Vault, in stage 10 ([ADR 0016](docs/adr/0016-authentication-behind-the-gateway.md) §6).

| Task | Command |
|---|---|
| **All checks, exactly as CI** (Docker running) | `tools/check.sh` — stale terms, locked restore, Release build with `-warnaserror` (including the SonarQube C# rules), format, duplication, check-model, vulnerable packages, tests (the architecture tests in Debug as well) with the coverage gate (≥ 71 % of business logic, printed next to the SQL suite count), integration tests, database verification, schema diff against the V016 baseline |
| Checks without Docker (the CI "Build and test" job) | `tools/check.sh fast` |
| Selected checks | `tools/check.sh <step> ...` with steps `stale-terms deploy-paths restore vulnerabilities build format duplication check-model test architecture-debug coverage coverage-all integration database schema-diff upgrade demo-dates coverage-combined` |
| End-to-end smoke test (Docker; installs Chromium) | `tools/check.sh restore build e2e` — Playwright signs in and out in Chromium; screenshots in `TestResults/e2e` |
| Schema diff (Docker) | `tools/check.sh restore build schema-diff` — EF-built schema vs. the frozen V016 baseline; fails on a difference not documented in `tools/schema_diff.allow` (a CI gate in the integration job) |

Run `tools/check.sh` (Git Bash on Windows) before pushing. Stage new files first: the stale-terms check scans tracked
files only. While iterating, plain `dotnet build` / `dotnet test --filter "Category!=Integration"` are fine, but only
the script reproduces CI. Locally it runs the test projects one at a time to save memory (`CHECK_SEQUENTIAL=1`, at
most one Testcontainers PostgreSQL at once; see CONTRIBUTING); CI runs them in parallel.

CI (`.github/workflows/ci.yml`) runs the same script on every push and pull request to `main`: the "Build and test" job
runs the steps of `tools/check.sh fast`, the integration job runs `integration` and `database`, and the end-to-end job
runs `e2e` and uploads screenshots and the Playwright trace when it fails.

## Repository layout

```
src/
  Bootstrapper/SmartSpare.Gateway       production BFF (ADR 0015, 0016): YARP routes to the services, cookie sign-in, internal
                                        tokens per session, the web app, /warmup; references no module
  Bootstrapper/Services/SmartSpare.Services.<Module>
                                        one host per module service (ADR 0015): its module only, RabbitMQ, internal
                                        tokens only; --job <name> runs one job; ServiceHost.cs is shared by all six
  Bootstrapper/SmartSpare.Host          local development and tests only, never deployed: the services' modules in one
                                        process with the BFF sign-in and the web app
  Bootstrapper/SmartSpare.ModuleCatalog the modules and their databases in migration order (shared by host and runner)
  Bootstrapper/SmartSpare.MigrationRunner  bootstrap + EF migrations of every context, or --module <name> for one
                                        service (ADR 0020); check-model
  BuildingBlocks/
    SmartSpare.SharedKernel             Entity, AggregateRoot, ValueObject, Result, Error — no dependencies
    SmartSpare.Infrastructure           command/query handlers + decorators, IModuleInstaller, Result → ProblemDetails,
                                        Persistence (Platform DbContext, unit of work, outbox/inbox, interceptors)
    SmartSpare.Bff                      /bff sign-in endpoints, session cookie, antiforgery, internal-token issuer
    SmartSpare.ServiceDefaults          OpenTelemetry, health checks, service discovery, HTTP resilience
  Modules/<Module>/                     Identity, Inventory, Fleet, Procurement, Forecasting, Reporting
    SmartSpare.Modules.<Module>         internal implementation: Domain/, Features/<UseCase>/, Infrastructure/,
                                        public <Module>ModuleInstaller
    SmartSpare.Modules.<Module>.Contracts  public surface: integration events, read-only query interfaces
  Web/SmartSpare.Web.Client             Blazor WebAssembly + MudBlazor: sign-in page, menu by policy, typed HTTP clients
  Web/SmartSpare.ApiContracts           HTTP DTOs + validators, role, claim, policy and problem-code names
  SmartSpare.AppHost                    .NET Aspire, local development only
tests/
  SmartSpare.SharedKernel.UnitTests, SmartSpare.Infrastructure.UnitTests
  SmartSpare.ArchitectureTests          module boundaries (NetArchTest + project references)
  SmartSpare.Modules.Identity.UnitTests, SmartSpare.Modules.Identity.IntegrationTests
  SmartSpare.Host.IntegrationTests      sign-in, cookie, antiforgery, authorization, internal tokens, CSP (in memory and
                                        on postgres:17)
  SmartSpare.Web.Tests                  bUnit: sign-in page, menu, HTTP handlers
  SmartSpare.E2E                        Playwright smoke test in Chromium (Category=E2E, tools/check.sh e2e)
  SmartSpare.Persistence.IntegrationTests  migrations, ownership, unit of work and outbox on postgres:17 (Testcontainers)
  SmartSpare.Topology.Tests             gateway + Identity + Inventory with postgres:17 and rabbitmq:4.4 (tools/check.sh topology)
infra/                                  Bicep for Azure (applied from stage 10, #85) and observability/ (dashboards, alerts,
                                        the local Grafana stack); see infra/README.md
db/
  bootstrap/000_bootstrap_cluster.sql   roles + database (once per server; run by the MigrationRunner or the server admin)
  sql/<module>/                         SQL parts of the EF migrations: triggers, functions, views, grants, seed
                                        (embedded in the module assembly, applied by migrationBuilder.Sql — ADR 0004)
  testdata/T001__demo_dataset.sql       deterministic synthetic dataset (dev/test only)
  tests/                                SQL test suite (425 assertions) + concurrency test
  scripts/                              reset_local.sh, load_testdata.sh, env.sh (credentials from .env)
  baseline/v016_schema.sql              frozen schema of the former SQL-built database (input of tools/schema_diff.sh)
  ddl/smartspare_schema.sql             complete DDL of the EF-built database (generated)
docs/
  architecture/ARCHITECTURE_DECISIONS.md approved architecture (start here)
  architecture/BACKEND_REQUIREMENTS.md  backend rubric compliance matrix (done / planned / gap)
  architecture/diagrams/                solution architecture diagram
  adr/                                  architecture decision records
  database/DATABASE_DESIGN.md           database design + requirements compliance matrix
  architecture/MODULE_INTEGRATION.md     module context and event flows (rights, purchase order to receipt, catalogues)
  requirements/REQUIREMENTS.md          BA and stage 7 requirements, with the decisions that changed them
  requirements/TRACEABILITY.md          requirement → code → test, kept true by TraceabilityTests
  database/MODULE_MAPPING.md            ownership of every database object per module, events and copies
  database/DATA_DICTIONARY.md           data dictionary (generated from the catalogue)
  database/diagrams/                    logical schema (colour-coded), data flow
  operations/TRACING.md                 from an error reference to its trace
  operations/BROKER.md                  what the CloudAMQP free plan offers, and how to check a broker
  operations/SCHEDULES.md               every schedule, the watchdog and the manual fallbacks
  operations/LOAD_TEST.md               the load test of NFR01: results, steps, safeguards and the way back
  stage-3/STAGE_3_PLAN.md               plan and exit criteria of stage 3
tools/                                  verify_database.sh, schema_diff.sh, DDL / doc / diagram generators
```

## Quick start (database)

The database is built by the **EF Core migrations of each module** (ADR 0004, ADR 0011); triggers, functions, views,
grants and seed data are SQL parts of those migrations in `db/sql/`. There are two local ways to get one.

**With the AppHost** (nothing else to configure): `dotnet run --project src/SmartSpare.AppHost` builds the database on
start. To load the demo data, run the command **Load demo data** on the `postgres` resource in the Aspire dashboard
(resource menu "..."). It runs T001 with the container's `psql`, then `MigrationRunner set-demo-passwords`, then the
forecasting pipeline (`SmartSpare.Host --demo-pipeline`: demand publish, training, forecast run) and the demo decisions
(`MigrationRunner demo-decisions`), using the connection and the generated passwords Aspire already holds, so nothing is
copied from the dashboard. The forecasts and recommendations are computed, never loaded ([DEMO_REFRESH.md](docs/operations/DEMO_REFRESH.md)). The demo users'
password is the AppHost parameter `demo-user-password` (shown under Parameters in the dashboard; choose your own with
`dotnet user-secrets set Parameters:demo-user-password <value> --project src/SmartSpare.AppHost`). The command loads
into a freshly migrated database; to reload, remove the `smartspare-postgres17-data` volume and start again.

**With docker compose and `.env`** (fixed port 5432, needed by the SQL suite and the doc generators):

```bash
cp .env.example .env                              # then set your own passwords in .env
docker compose up -d                              # PostgreSQL 17 on localhost:5432
db/scripts/reset_local.sh                         # drop + MigrationRunner: bootstrap + all EF migrations
db/scripts/load_testdata.sh                       # demo dataset T001 (2,000 SKUs, ~30 s) + passwords + pipeline + decisions
db/tests/run_tests.sh                             # SQL test suite (425 assertions; after T001 and db/tests/fixtures/F01, not the pipeline)
db/tests/concurrency_test.sh                      # row-lock test (NFR03)
```

Credentials are never stored in Git: copy `.env.example` to `.env` (gitignored) before the first `docker compose up` and
set your own passwords there; `docker compose`, the `db/` scripts and the `tools/` generators read them from `.env`.
The scripts need `psql` (PostgreSQL 17 client) on `PATH`; `tools/verify_database.sh` needs only Docker, because it runs
psql inside its own container.

On Windows run the `.sh` scripts in Git Bash or WSL. Demo users (synthetic) such as `tomas.radzevicius` (brand manager) or `mantas.petrauskas` (service engineer) log in with the password you choose as `SMARTSPARE_DEMO_USER_PASSWORD` in `.env` (any value). No password or hash is stored in Git: T001 writes random placeholder hashes, and `load_testdata.sh` then runs `MigrationRunner set-demo-passwords`, which hashes your password with the application's settings (PBKDF2-HMAC-SHA512, 220,000 iterations).

## Diagrams

| Diagram | Image | Editable (draw.io) |
|---|---|---|
| Logical schema — overview (keys) | `docs/database/diagrams/logical_schema_overview.svg` | `logical_schema_overview.drawio` |
| Logical schema — OLTP core (all columns) | `docs/database/diagrams/logical_schema_core.svg` | `logical_schema_core.drawio` |
| Import data layers raw → staging → core | `docs/database/diagrams/logical_schema_import_layers.svg` | `logical_schema_import_layers.drawio` |
| Data flow through the layers | `docs/database/diagrams/data_flow.svg` | `data_flow.drawio` |
| Solution architecture | `docs/architecture/diagrams/architecture.svg` | `architecture.drawio` |

* **Solution architecture legend:** grey = external system; dashed border = local development and tests only, never
  deployed.
* **All five diagrams in one file (one page each):** `docs/SmartSpare_diagrams.drawio`.
  Open with [app.diagrams.net](https://app.diagrams.net) (File → Open from → Device), the draw.io desktop app,
  or VS Code with the *Draw.io Integration* extension. Export to PNG/SVG/PDF/VSDX from File → Export as.
* **Schema as code (DBML):** `docs/database/diagrams/smartspare_core.dbml` — 114 tables, 12 enums, 94 relationships,
  8 colour-coded table groups (schemas). References between modules are plain ids, so they have no relationship line
  (ADR 0011). Open [dbdiagram.io](https://dbdiagram.io), create a diagram and paste the file
  (or Import → DBML). Free dbdiagram diagrams are public — do not upload anything confidential.
* The database diagrams, the data dictionary and `db/ddl/smartspare_schema.sql` are **generated** from a database built
  by the migrations with T001 loaded (`docker compose` + `reset_local.sh` + `load_testdata.sh`, then `ANALYZE`):
  `tools/export_ddl.sh && python3 tools/generate_db_docs.py && python3 tools/generate_editable_diagrams.py`
  (needs psql/pg_dump 17 and Graphviz). `data_flow.dot` and `architecture.dot` are written by hand and only rendered.
  Manual layout changes made in draw.io are lost on regeneration — save such versions under a different name.

## Data access layer

| Where | What |
|---|---|
| `src/BuildingBlocks/SmartSpare.Infrastructure/Persistence/` | shared plumbing: unit of work (+ outbox), session context interceptor, `DatabaseErrorMapper`, SQL resource helper for migrations, Platform context (`ref`, `util`, `audit`) |
| `src/Modules/<Module>/…/Infrastructure/Persistence/` | per module: `DbContext`, `Configurations/`, `Migrations/` |
| `db/sql/<module>/` | SQL parts of that module's migrations (triggers, functions, views, grants, seed) |
| `src/Bootstrapper/SmartSpare.MigrationRunner`, `SmartSpare.ModuleCatalog` | migration order of all module databases; bootstrap, migrations (all, or `--module <name>`) and `check-model` locally, in CI and as the Azure migration job (ADR 0020) |

There is no single data project on purpose: every module owns its schema, DbContext and migrations
(ADR 0002, ADR 0011), and EF Core maps the module's domain aggregates directly, with no generic repository
([ADR 0013](docs/adr/0013-domain-model-and-persistence.md)). Details: [DATABASE_DESIGN §2.1](docs/database/DATABASE_DESIGN.md#21-data-access-layer).

## Rules for changing the database

1. Never edit an applied migration — add a new one to the owning module, for example
   `dotnet ef migrations add <Name> --project src/Modules/Fleet/SmartSpare.Modules.Fleet --startup-project src/Bootstrapper/SmartSpare.MigrationRunner --context FleetDbContext --output-dir Infrastructure/Persistence/Migrations`.
   CI fails (`check-model`) when a model change has no migration.
2. Objects EF cannot model (triggers, functions, views, grants, partitions) go into a new numbered file in
   `db/sql/<module>/` and are applied by the migration with `migrationBuilder.Sql` (ADR 0004); never edit a SQL part
   that an applied migration uses.
3. Grant privileges for new objects in the same migration; `db/tests/T03` fails if `util.v_privilege_findings` returns rows.
4. No foreign keys, JOINs or transactions across modules (ADR 0011); a reference to another module is a plain id.
5. A schema change that should differ from the V016 baseline needs an entry with its reason in `tools/schema_diff.allow`.
6. Regenerate the DDL and the docs (see Diagrams). `*.sql` and `*.sh` files are checked out with LF line endings
   (`.gitattributes`), so the scripts run unchanged in the Linux containers.

## Contributing

Development follows GitHub Flow with protected `main`, pull requests and Conventional Commits — see [.github/CONTRIBUTING.md](.github/CONTRIBUTING.md).

## Licence

SmartSpare is proprietary software, all rights reserved. The repository is public so that the project can be reviewed; the
[LICENSE.md](LICENSE.md) says what is allowed.
