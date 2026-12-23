# Architecture Decision Records

| ADR | Title | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [0002](0002-modular-monolith.md) | Microservice-ready modular monolith | Superseded by 0015 (24 November 2026); the module boundaries and a schema per module remain valid |
| [0003](0003-module-boundaries-and-integration-events.md) | Module boundaries and integration events | Accepted, amended by 0017, 0024 |
| [0004](0004-hybrid-ef-core-code-first.md) | Hybrid EF Core code-first | Accepted, amended by 0020 |
| [0005](0005-own-handlers-instead-of-mediatr.md) | Own handlers instead of MediatR | Accepted |
| [0006](0006-frontend-blazor-wasm-mudblazor-bff.md) | Frontend: Blazor WebAssembly, MudBlazor and BFF | Accepted, amended by 0015, 0016 |
| [0007](0007-dotnet-10-lts.md) | .NET 10 LTS as the platform | Accepted |
| [0008](0008-mlnet-demand-forecasting.md) | ML.NET for demand forecasting | Accepted; amended by 0034 (SSA dropped, method per series by backtest) |
| [0009](0009-azure-hosting-and-delivery.md) | Azure hosting and delivery | Accepted, amended by 0015, 0017, 0018, 0020, 0022 |
| [0010](0010-english-only-repository.md) | English-only repository | Accepted |
| [0011](0011-database-ownership-per-module.md) | Database ownership per module | Accepted |
| [0012](0012-evolvability-principles.md) | Evolvability principles | Accepted, amended by 0019 |
| [0013](0013-domain-model-and-persistence.md) | Domain model and persistence | Accepted |
| [0014](0014-browser-sign-in-through-bff-endpoints.md) | Browser sign-in through BFF endpoints | Accepted, amended by 0016, 0026; implemented in stage 3 |
| [0015](0015-deployment-topology-microservices-behind-yarp-gateway.md) | Deployment topology: microservices behind a YARP gateway | Accepted, amended by 0020 |
| [0016](0016-authentication-behind-the-gateway.md) | Authentication behind the gateway | Accepted, amended by 0026; single-host part implemented in stage 3 |
| [0017](0017-rabbitmq-integration-event-transport.md) | RabbitMQ as the integration-event transport | Accepted, amended by 0021, 0023, 0024 |
| [0018](0018-observability-with-the-grafana-stack.md) | Observability with the Grafana stack | Accepted, amended by 0023 |
| [0019](0019-public-api-documentation.md) | Public API documentation | Accepted, amended 26 Nov 2026 (the `/bff` document) |
| [0020](0020-database-migrations-through-the-migration-runner-job.md) | Database migrations in Azure through the MigrationRunner job | Accepted |
| [0021](0021-queue-per-consumer-name.md) | One queue per consumer name | Accepted |
| [0022](0022-azure-region-north-europe.md) | Azure region North Europe | Accepted |
| [0023](0023-message-quota-watched-by-cloudamqp.md) | Message quota watched by CloudAMQP | Accepted |
| [0024](0024-acting-user-of-integration-events-and-jobs.md) | The acting user of integration events and background jobs | Accepted |
| [0025](0025-generic-master-data-mechanism.md) | Generic master-data mechanism | Accepted; mechanism and first catalogue in stage 7 (PR 7f1) |
| [0026](0026-employee-derived-authorization.md) | Employee-derived authorization | Accepted; roles from positions in stage 7 (7c), assignments in 7d |
| [0027](0027-part-analogue-model.md) | Part analogue model: typed links, interchangeability groups, supersession chains | Accepted; stage 7 (PR 7i2) |
| [0028](0028-permissions-model.md) | Permissions model: permissions in code, roles as data, scope unchanged | Accepted; catalogue and permission checks in stage 7 (PR 7x1) |
| [0029](0029-warehouse-copies-and-fleet-hub-references.md) | Warehouse copies in Fleet and Identity, Fleet hub references in Inventory, the event-lag window | Accepted; stage 7 (PR 7j) |
| [0030](0030-supplier-prices-currency-and-lead-times.md) | Supplier prices as an append-only history, ISO 4217 currency, one primary supplier, lead times as copies, supplier contacts as personal data | Accepted; stage 7 (PR 7k) |
| [0031](0031-goods-receipt-as-a-final-document.md) | Goods receipt as a final document: one SECURITY DEFINER write path, no over-receipt, no receipt against an unreleased order, corrections by stock adjustment, one movement per receipt line | Accepted; stage 7 (PRs 7q1, 7q2) |
| [0032](0032-demo-refresh.md) | Demo refresh: rebuild the demo data with today as "today", never shift dates in append-only data; only the owner may truncate, under the demo mark; broker queues purged; stable ids and codes | Accepted; stage 7 (demo refresh PR) |
| [0033](0033-named-customers-with-masking.md) | Named customers with masking: an individual's name is personal data, shown only with `Fleet.Customer.ViewPersonalData`, masked everywhere it leaves, kept out of audit and events, anonymised on request; supersedes BA 2.8 "pseudonymised ids only" for customers | Accepted; records the stage 7 decision (PRs 7l1b, 7l2b) |
| [0034](0034-forecasting-pipeline.md) | Forecasting pipeline: inputs as event-fed copies and a planning snapshot per run, baselines and one global ML.NET model, the method per series by rolling-origin backtest, RMSSE/MASE/bias, additive maintenance demand, safety stock and reorder point, the NFR08 decomposition, brand-scoped decisions as events | Accepted; stage 8 (PRs 8c–8i) |
| [0035](0035-forecast-runs-as-asynchronous-request-reply.md) | Forecast runs as asynchronous request-reply: 202 and a status endpoint, a claim only one worker wins, a lease renewed by a heartbeat, one active run per scope in the database, execution as a job | Accepted; stage 8 (PR 8g2b2) |
| [0036](0036-caching-strategy.md) | Caching strategy: HybridCache in every service (L1 in memory, Redis as L2 only when configured: locally), invalidation by tag on every write and through integration events, short stated bounds otherwise, 304 revalidation of versioned records; stock never cached | Accepted; stage 10 (expert review of the Backend criterion) |
| [0037](0037-lazy-loaded-areas-and-the-web-worker.md) | Lazy-loaded areas of the web client: one Razor class library per area loaded on its first route, a shared library at start, the client's namespaces kept, every area registered on the server for prerendering and deep links; the Web Worker | Accepted; stage 10 (expert review of the Frontend criterion) |

New ADRs use the next free number and the same Context / Decision / Consequences format.

**Amendments.** An accepted ADR is not rewritten. When a later decision changes part of it:
- its status line says "amended by" the new ADR;
- an "Amendment" section at the end summarises the change;
- sentences that describe the current target are corrected, with the original meaning kept in the amendment section.

A decision that is replaced as a whole gets a new ADR that supersedes it.

**Stage numbers.** ADR 0015 inserted the topology stage as stage 4 of the work plan. Stage numbers 4–10 in ADRs written before 24 November 2026 (0001–0014) refer to the old plan: add one to get the current stage (for example "stage 9" in ADR 0011 is now stage 10).
