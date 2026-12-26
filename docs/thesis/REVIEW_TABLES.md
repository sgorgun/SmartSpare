# SmartSpare — The backend and frontend criteria, item by item

For the criteria's defence meetings after the expert reviews of 11 December 2026 (Backend 9/10, Frontend 8/10). Every
row names where the item is met on `main` and the evidence to open. The full matrices are
[BACKEND_REQUIREMENTS.md](../architecture/BACKEND_REQUIREMENTS.md) and [FRONTEND.md](../architecture/FRONTEND.md); the
night's work is STAGE_10_PLAN section 7, decisions 17–22, and the issues #55, #58, #576–#589.

## Backend (rubric `BackEND_Requrements.pdf`)

### Minimum

| Rubric item | Where it is met | Evidence |
|---|---|---|
| Modern framework | ASP.NET Core 10 on .NET 10 LTS | [ADR 0007](../adr/0007-dotnet-10-lts.md), `global.json` |
| Data state management (a database) | PostgreSQL 17, a schema per module | [DATABASE_DESIGN](../database/DATABASE_DESIGN.md) |
| ORM | EF Core 10 + Npgsql, a DbContext per module, migrations per module | [ADR 0004](../adr/0004-hybrid-ef-core-code-first.md) |
| Layered architecture | Domain / Features / Infrastructure / Contracts per module, the host composes | [CODE_DESIGN.md](../architecture/CODE_DESIGN.md) (diagram and the test behind each arrow) |
| SOLID | one real example per principle | [CODE_DESIGN.md](../architecture/CODE_DESIGN.md) (#62) |
| API description | OpenAPI 3.1 per module, committed and drift-checked, Scalar at `/scalar`, `docs/api` | [docs/api](../api/README.md); live: `/scalar/` on the [public URL](../../README.md#live-system) |
| Global error handling | ProblemDetails with a code and the trace id everywhere; `Result` instead of exceptions | `ResultHttpExtensions`, [errors](../api/concepts/errors.md) |
| Logging | structured `[LoggerMessage]` logs, OpenTelemetry to Loki | [TRACING.md](../operations/TRACING.md), ADR 0018 |
| Production deployment, shown to work for external users | Azure Container Apps; **README "Live system"** at the top: public URL, what opens without signing in, reviewer access, the deployed version (#579) | [README](../../README.md#live-system), `GET /bff/version` |
| Unit-test coverage ≥ 70 % | 78.1 % of business logic, gated at 77 % in CI | CI job "Coverage report" |
| No paid libraries; vulnerable packages checked; Git; JSON; no secrets in the repository; automatic deployment | all free/OSS; NuGet audit as errors; GitHub Flow; System.Text.Json; Key Vault and user-secrets; per-service deploy workflows and the gated daily deploy (#576) | [BACKEND_REQUIREMENTS 1](../architecture/BACKEND_REQUIREMENTS.md#1-minimum-requirements), [DEPLOYMENT.md](../operations/DEPLOYMENT.md) |
| No home-made crypto, no outdated libraries | ASP.NET Core Identity, ES256 with the framework's JWT handler; .NET 10 packages | ADR 0014, ADR 0016 |
| **No stub APIs** | the `/api/{module}/ping` endpoints were **removed** (#55); no endpoint returns hard-coded data | CHANGELOG "Removed"; `SmokeTests` reaches a real endpoint of every module |
| Modularity | six modules + building blocks, boundaries tested | `ModuleBoundaryTests` |

### Maximum

| Rubric item | Where it is met | Evidence |
|---|---|---|
| CI/CD: image, registry, automatic deploy, secrets injected | `ci.yml` gates every change; per-service images to ACR; deploy with OIDC and Key Vault references; the daily deploy on its own schedule behind a gate (#576) | README "CI/CD at a glance" with the latest green runs |
| Microservices, independently deployable | gateway + six services, one deploy workflow each | `DeployWorkflowTests`, topology test |
| Asynchronous communication | Outbox/Inbox over RabbitMQ (CloudAMQP in production) | ADR 0003, ADR 0017 |
| **Caching** | HybridCache in every service (L1 in memory; Redis as L2 locally, owner's decision); lookups, reference data, KPI figures, model series; invalidated by tag on writes and through integration events; 304 revalidation; hit/miss metrics and a Grafana panel (#58) | [ADR 0036](../adr/0036-caching-strategy.md), [caching and freshness](../api/concepts/caching.md), `ReadCacheTests`, `ReadCacheApiTests`, `ReadCacheRedisTests`; measured (CI 48689310663): KPI dashboard 26.1 → 0.9 ms median, lookups 1.5 → 0.7 ms |
| Monitoring | OpenTelemetry metrics, six Grafana dashboards | ADR 0018, `infra/observability/dashboards` |
| Log management | OTLP logs to Loki, searchable by service and trace id | ADR 0018 |
| Request tracing with a correlation id | W3C trace id through HTTP and RabbitMQ, in every log and every ProblemDetails | [TRACING.md](../operations/TRACING.md) |
| Alerting | 11 Grafana rules to Telegram and e-mail | `infra/grafana`, STAGE_10_PLAN R8 |
| Quality gates | SonarQube C# rules and analyzers as errors, duplication gate, unit/integration/E2E tests, coverage gate 77 %, deploy only after green CI | `tools/check.sh`, `tools/wait-for-ci.sh` |

### Deductions (none applies)

| Mistake (−1 each) | Why it does not apply |
|---|---|
| Insecure hashing; plain-text secrets; missing input validation | Identity V3 PBKDF2-HMAC-SHA512; Key Vault; FluentValidation on every command and query |
| Missing error handling; wrong status codes; database/docs mismatch | ProblemDetails everywhere; status mapping in one place; DDL and docs generated from the EF-built database, schema diff in CI |
| Missing API docs; poor code quality; inefficient queries; hardcoded configuration | `docs/api` + Scalar; analyzers as errors; every index justified (DATABASE_DESIGN 7); configuration and Key Vault |
| No modularity; magic strings; code duplication | modules with tests; constants for roles, claims, codes; jscpd gate at 3 % |
| No test coverage | 78.1 % of business logic, gated |
| Not following REST | `/api/v1`, plural resources, state transitions as POST sub-resources, 201 + Location ([versioning](../api/concepts/versioning.md)) |

## Frontend (rubric `Frontend_Requrements.pdf`)

### Direction 3, Performance

| Rubric bullet | Where it is met | Measured |
|---|---|---|
| Code splitting and lazy loading | seven area libraries (`SmartSpare.Web.Inventory` … `.Organisation`) loaded by `LazyAssemblyLoader` on their first route; the shell and `SmartSpare.Web.Shared` at start; deep links prerendered (#583, [ADR 0037](../adr/0037-lazy-loaded-areas-and-the-web-worker.md)) | download at start 4,013 → 3,843 KiB (Brotli); areas 7–68 KiB each, only when opened; `LazyAreasTests`, `CodeSplittingTest` (Playwright) |
| Component memoization | `RecommendationCard` with `ShouldRender` and `@key`; memoized driver bar and KPI cards (#585) | one explanation among 100 cards: 100 cards in 2.8 s → 1 card in 0.33 s (bUnit, `RenderingPerformanceTests`) |
| (Virtualization, rendering) | `<Virtualize>` on a model's series choices | 106 of 200 rows rendered |
| Web Workers | the CSV import's structure check in C# with `[JSExport]`, in a module worker on the app's own runtime, with a fallback (#586) | 50,002 rows in 416 ms with the UI thread free; `CsvCheckTests`, `MasterDataScenarioTest` |
| Bundle size reduction, performance analysis | MudBlazor served compressed (638 → 43 KiB, render-blocking), checked after every deploy; size per assembly before and after; InvariantGlobalization ruled out with the reason; the ICU shard as #589 (#584) | [FRONTEND.md 9.2–9.4](../architecture/FRONTEND.md#9-performance) |
| Lighthouse ≥ 90 desktop and mobile | baseline on production 11 December: desktop 72, mobile 40 (sign-in page); the same method after the daily deploy: `tools/lighthouse.sh`, `lighthouse.yml` (#582) | after (12 December, run 48968160002): sign-in desktop 71, mobile 68; recommendations desktop 63, mobile 65 (LCP 21.89 → 1.68 s simulated, 0.58 s observed); `/inventory` desktop 44, mobile 51 ([FRONTEND.md 9.9](../architecture/FRONTEND.md#99-simulated-and-observed-lcp-582-12-december-2026)). **90 is not reached**: blocking time from starting the .NET runtime (4.3–6.9 s on the emulated phone) remains |

### Direction 4, the theme

| Rubric bullet | Where it is met | Evidence |
|---|---|---|
| Dark/light theme | a dark palette, the toggle in the app bar, `prefers-color-scheme` as the default, the choice in localStorage (#587) | [FRONTEND.md 10](../architecture/FRONTEND.md#10-theming), `ThemeToggleTest` (Playwright) |
| Accessibility: contrast | 23 text/background pairs at AA in both themes | `ThemeContrastTests` |
