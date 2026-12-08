# ADR 0032: Demo refresh

- Status: Accepted; amended 8 December 2026 (the forecasting pipeline and the demo decisions after a refresh, amendment 1)
- Date: 2026-12-01
- Relates to: [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) sections 12.1 and 14.18, [ADR 0017](0017-rabbitmq-integration-event-transport.md), [ADR 0020](0020-database-migrations-through-the-migration-runner-job.md), [ADR 0030](0030-supplier-prices-currency-and-lead-times.md), #85, [Refreshing the demo](../operations/DEMO_REFRESH.md)

## Context

The demo dataset (T001) dates everything relative to the day it loads. On a database loaded once, the data ages: the Azure demo is deployed around 13–14 December 2026, so by the pre-defence (3 January 2027) it would be three weeks old, and by the defence (16 February 2027) two months. Due dates pass, reservations expire, expected receipts become overdue.

Shifting every date forward is not an option. The stock ledger, the audit trail and the price history are append-only by design: their triggers refuse UPDATE and DELETE, and a ledger whose dates move is no longer a ledger. The product owner decided on 1 December 2026: **rebuild, never shift.**

## Decision

1. **Wipe and reload.** `MigrationRunner refresh-demo-data --confirm` removes the demo data and loads T001 again, with the day it runs as "today". The date checks (`tools/demo_dates.sh`, STAGE_7_PLAN 14.18) prove T001 loads on any day.
2. **Safety.**
   - It is refused unless `SMARTSPARE_DEMO_ENVIRONMENT=true`. The variable is absent by default and is never set in production.
   - It needs `--confirm`.
   - Every run writes a row to `util.demo_refresh_log`: when it ran, who ran it (the job execution in Azure, user@machine locally), the environment, the size and the queues purged.
3. **Immutability and TRUNCATE.** The stock ledger, the audit trail and the price history are immutable for the application: no application role may change or remove a row. TRUNCATE bypasses the row triggers that guard them, so:
   - only the owner (`smartspare_owner`, which `smartspare_migrator` joins) holds TRUNCATE;
   - no application or service role ever does, and the database self-check `util.v_privilege_findings` reports any grant (finding "TRUNCATE privilege for an application role", `reporting/0010`);
   - the demo refresh is the one place that truncates, under the owner role and the demo mark.
4. **One transaction for the wipe.**
   - `TRUNCATE ... RESTART IDENTITY CASCADE` of every application table, outbox and inbox included. The exceptions are the migration histories, `iam.data_protection_keys` (the deployment's keys, so cookies stay readable) and the refresh log.
   - Then the seed snapshot: what the migrations seeded (`db/demo/migration_seed.sql`, generated from a freshly migrated database).
   - `lock_timeout` is 30 seconds, so a busy service makes the refresh fail clearly instead of waiting.
5. **Messages.** Before the wipe, the refresh purges every queue of the application's broker: RabbitMQ locally, CloudAMQP in Azure. Otherwise a message in flight about wiped data would fail in its consumer, be parked or dead-lettered, and raise an alert just before a demo. Queues, exchanges and bindings stay.
   - **Reaching the broker.** The refresh uses the same `ConnectionStrings:messaging` AMQP URL as the services (in Azure, from Key Vault through the job's managed identity). The queues are listed through the management API, which `BrokerManagementClient` derives from that URL (CloudAMQP serves it over HTTPS on the instance host), and purged over one AMQP connection.
   - The services should be idle during a refresh; the demo-day checklist runs it before the warm-up.
6. **Stable identities.** After every refresh, the same records exist with the same ids and codes: FT724KLP2024DEMO, CUST-000142, the document numbers and every catalogue record.
   - Identities restart, the seed snapshot keeps its ids, and T001 draws from a fixed seed.
   - T001 inserts in an explicit order. Without it, the planner's row order decided which row got which random value, and that order follows the table statistics, which TRUNCATE keeps (STAGE_7_PLAN 12.1).
   - `DemoRefreshTests` loads T001 with real psql, refreshes twice (a demo's changes in between) and compares every table and the named records.
7. **T001 without psql.** The MigrationRunner image is chiseled and has no psql. The runner executes T001 through `PsqlScript`, an interpreter of the psql subset T001 uses: `\set`, `\if :{?var}`/`\else`/`\endif`, `\gset [prefix]`, `:var` and `:'var'`. Any other meta-command fails the run. `DemoRefreshTests` keeps it equal to real psql.
8. **Where it runs.**
   - Locally, the AppHost command "Refresh demo data" on the postgres resource. In the services topology it also purges the broker.
   - Anywhere, the CLI form.
   - In Azure, a manually triggered Container Apps job from the MigrationRunner image, with `SMARTSPARE_DEMO_ENVIRONMENT=true` set only on the demo deployment's job (stage 10, #85).

## Consequences

- The demo's audit trail is wiped with the demo data; only the refresh log survives a refresh, and its rows are audited.
- A refresh during a demo would remove what the audience just saw; the checklist runs it before the talk.
- A migration that seeds or changes reference data makes the date-check step fail until the snapshot is regenerated (`UPDATE_SEED=1 tools/demo_dates.sh`), so a refresh never restores stale seed data.
- Two interpreters of T001 exist, psql and `PsqlScript`; the equivalence test runs in every PR. The older bootstrap interpreter (`BootstrapScript`) can merge into it (tech-debt issue).
- Applied SQL that inserts several rows in one statement now orders them where the ids are visible (`fleet/0024`: a drafted order's kit lines in part order). Import errors keep the order of the validation plan; nothing refers to their ids.

## Alternatives considered

- **Shift the dates.** Rejected: it rewrites append-only data, and the triggers that protect it would have to be bypassed for every table.
- **A "demo-tools" image (official PostgreSQL image with real psql plus a script).** Rejected at similar effort, with more risk:
  - The demo passwords are hashed by .NET (ASP.NET Core Identity), so the job would need a second step in the runner image anyway.
  - It would be the first image built from a Dockerfile in the pipeline: a new ACR repository, generated deploy workflows, scanning of a Debian base image, all in stage 10.
  - The safety checks, the broker purge and the log would be bash.
  - The interpreter's drift risk is covered by the equivalence test against real psql.
- **Drop the schemas and migrate again.** Rejected: it needs more rights than the owner role and loses the Data Protection keys and the refresh log, and running services would see their schemas disappear.
- **A refresh that does not wipe the audit trail.** Not possible without keeping rows about records that no longer exist; the refresh log keeps what matters about the refresh.

## Amendment 1 (8 December 2026, stage 8): forecasts, recommendations and decisions after a refresh

**Why.** Since stage 8 the demo dataset holds no forecasting output (STAGE_8_PLAN 14.1 Q5): no model versions, benchmarks,
forecasts, recommendations or decisions. The demo shows only what the system computes. A refresh therefore leaves the
forecasting screens empty until the pipeline has run.

**Decision.** A refresh is followed by the forecasting pipeline and then the demo decisions. Each step is a separate run, so
a failed step is seen and repeated on its own:
1. `inventory.demand-publish` fills Forecasting's weekly demand copy from the reloaded ledger;
2. `forecasting.train` trains and backtests the models (the gate decides per class, ADR 0034);
3. `forecasting.forecast-run` computes the forecasts, the stock policy and the recommendations;
4. `MigrationRunner demo-decisions --confirm` (T002) records the demo users' decisions on the latest run's proposals through
   the database's own decision function. It has the same safety as the refresh: refused without
   `SMARTSPARE_DEMO_ENVIRONMENT=true` and `--confirm`, and logged.

**Where it runs:**
- **Locally:** "Load demo data" runs all four after T001. The single host's `--demo-pipeline` runs steps 1–3 and stops at the
  first failing job.
- **In Azure:** `run-job.yml` runs `demo-refresh`, `inventory-demand-publish`, `forecasting-train`,
  `forecasting-forecast-run` and `demo-decisions` in that order (#454, `docs/operations/DEMO_REFRESH.md`).
  - A job process starts only its outbox dispatcher. The planning snapshot is answered by Fleet and Inventory, and applied
    by Forecasting, which wake on their event queues (STAGE_8_PLAN 12.1 F29).
  - The forecast-run job exits with code 1 when its run ends Failed (#473), so a failed step shows as a failed job.

**Consequences.**
- A refresh is complete only after the four steps. The demo-day checklist runs them before the warm-up.
- The demo story (STAGE_8_PLAN section 8) comes from the real pipeline on every refresh, and is checked in CI at 2,000 SKUs
  on today's date with T002 (`DECISIONS=1 tools/demo_dates.sh`, F30).
