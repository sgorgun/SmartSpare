# Refreshing the demo

The demo dataset dates everything relative to the day it loads, so a database loaded once grows old: due dates pass, reservations expire, expected receipts become overdue. The **demo refresh** wipes the demo data and loads it again with the day it runs as "today" ([ADR 0032](../adr/0032-demo-refresh.md)). It rebuilds; it never shifts dates, because the stock ledger, the audit trail and the price history are append-only.

## What a refresh does

1. It refuses to run unless the environment is marked as a demo (`SMARTSPARE_DEMO_ENVIRONMENT=true`) and the command has `--confirm`.
2. It purges every queue of the broker (services topology and Azure), so no message about the wiped data is delivered afterwards.
3. In one transaction, as the database owner, it truncates every application table (outbox and inbox included) and restarts their ids, then loads the data the migrations seed (`db/demo/migration_seed.sql`).
4. It loads the demo dataset (2,000 SKUs by default) and sets the demo users' passwords.
5. It writes a row to `util.demo_refresh_log` (when, who, where, size, queues purged) and fails unless `mart.v_data_quality` reports no failed row. That check has its own time limit of 10 minutes; if the log says "Loaded the demo dataset", the data is committed whatever happens to the check.

The demo dataset holds no forecasting output (STAGE_8_PLAN section 8, 15.37): the models, forecasts and recommendations
come from the real pipeline, and the demo users then decide the proposals. After a load or a refresh:

6. **The forecasting pipeline** runs the jobs that would otherwise run on their schedules, in order, each through
   `JobRunner`: `inventory.demand-publish` (Forecasting's demand copies), `forecasting.train` (the models per class and the
   gate), `forecasting.forecast-run` (the planning snapshot, the forecasts and the recommendations). About two minutes at
   2,000 SKUs on a developer machine.
7. **The demo decisions** (`db/testdata/T002__demo_decisions.sql`): the demo users decide the latest run's proposals as
   people would (KPI-04: about 80 % accepted or overridden with a reason, some rejected, some left open; the KPI dashboard
   labels KPI-02, KPI-04 and KPI-05 "Demo data" while T001 is loaded, `mart.holds_demo_data`), each through
   `forecast.record_recommendation_decision` with their real brand scope, with the effect the consumers would apply (the
   transfer created and approved, the line added to the supplier's draft order). Tomas accepts the UC01 transfer of CP-4821
   from Klaipėda to Panevėžys; Eglė dispatches it and Lukas receives it.

**Kept:** the migration histories, the Data Protection keys (sign-in cookies stay readable) and the refresh log. **Wiped:** everything else, including the demo's audit trail and anything changed during a demo (new records, changed thresholds, renamed brands).

**Same ids and codes after every refresh.** FT724KLP2024DEMO, CUST-000142, the document numbers and every catalogue record keep their ids and codes, so a rehearsed demo path, the docs and the E2E scenarios still find them. `DemoRefreshTests` checks this in every PR.

The services should be idle while it runs. A service holding a lock on a table makes the refresh stop after 30 seconds with a lock timeout; run it again once the service is idle.

## Running it

### Locally (Aspire)

In the Aspire dashboard, open the **postgres** resource's menu and choose **Refresh demo data**. The command sets the demo mark itself, since a local stack is always a demo environment. In the services topology (`--topology services`) it also purges the local RabbitMQ, or CloudAMQP when `ConnectionStrings:messaging` is set for the AppHost. It ends with the pipeline and the decisions (steps 6 and 7), run as `SmartSpare.Host --demo-pipeline` and `MigrationRunner demo-decisions`; the local `SmartSpare.Host` must be built (`dotnet build SmartSpare.slnx`). **Load demo data** ends the same way.

### From a terminal

Build the runner first (`dotnet build src/Bootstrapper/SmartSpare.MigrationRunner`), then:

```bash
SMARTSPARE_DEMO_ENVIRONMENT=true \
SMARTSPARE_DEMO_USER_PASSWORD='<demo user password>' \
Migrations__ConnectionString='Host=<host>;Port=<port>;Database=smartspare;Username=smartspare_migrator;Password=<migrator password>' \
  dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner --no-build -- refresh-demo-data --parts 2000 --confirm
```

- `SMARTSPARE_SUPERADMIN_PASSWORD` sets the Superadministrator's password too, as "Load demo data" does.
- `ConnectionStrings__messaging='<AMQP URL>'` adds the broker purge. `RabbitMq__ManagementUrl` is needed only when the management API is not at the URL's host (a local RabbitMQ on another port).
- `--parts` is the number of SKUs (default 2,000).

Then the pipeline and the decisions (build the local `SmartSpare.Host` first):

```bash
env 'ConnectionStrings__smartspare=Host=<host>;Port=<port>;Database=smartspare;Username=smartspare_api;Password=<api password>'     'ConnectionStrings__smartspare-jobs=Host=<host>;Port=<port>;Database=smartspare;Username=smartspare_jobs;Password=<jobs password>'   dotnet run --project src/Bootstrapper/SmartSpare.Host --no-build -- --demo-pipeline
SMARTSPARE_DEMO_ENVIRONMENT=true Migrations__ConnectionString='Host=<host>;Port=<port>;Database=smartspare;Username=smartspare_migrator;Password=<migrator password>'   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner --no-build -- demo-decisions --confirm
```

`db/scripts/load_testdata.sh` does the same after loading T001 into the local database.

### In Azure (stage 10)

The refresh runs as a manually triggered Container Apps job from the MigrationRunner image. It sets `SMARTSPARE_DEMO_ENVIRONMENT=true` only in the demo deployment, and it reaches the database and CloudAMQP with the same Key Vault secrets as the services. The job and its one start command are part of the first deployment (#85):

```bash
az containerapp job start --name <demo refresh job> --resource-group <resource group>
```

The execution name is logged as "who ran it" in `util.demo_refresh_log`.

Then the pipeline, with the services' own jobs, one after the other (each to its end; `az containerapp job execution list`):

```bash
az containerapp job start --name <inventory-demand-publish job> --resource-group <resource group>
az containerapp job start --name <forecasting-train job> --resource-group <resource group>
az containerapp job start --name <forecasting-forecast-run job> --resource-group <resource group>
```

Then the demo decisions, once the forecast run has succeeded (#454): a manually triggered job from the MigrationRunner
image with `demo-decisions --confirm`, the demo mark set on it alone, connecting as `smartspare_migrator`:

```bash
az containerapp job start --name demo-decisions --resource-group <resource group>
```

In the services topology the demand reaches Forecasting by events, after `inventory-demand-publish` has ended. Before the
training, wait until Forecasting's copy matches what Inventory published: `demand-copies.yml` with `wait=900` (the
MigrationRunner's `demand-copies` command, read only; it fails if the copy is still incomplete after 15 minutes;
STAGE_10_PLAN R14).

From GitHub, `run-job.yml` starts each of the five and waits for its result: `demo-refresh`, `inventory-demand-publish`,
`forecasting-train`, `forecasting-forecast-run`, `demo-decisions`. Without the decisions the demo shows the run's proposals,
all open.

**The whole rebuild in one run:** `gh workflow run demo-rebuild.yml --ref main` runs the five jobs and the copies wait in
that order, each only after the one before it succeeded, and ends with the demo walk (`demo-walk.yml`). The first step
that fails stops the run, which fails and notifies like any failed workflow. Use it rather than starting the steps from a
terminal session: on 10 December 2026 such a session stopped after the demo decisions and nobody noticed for five hours
(STAGE_10_PLAN R16).

## After a refresh

```sql
SELECT * FROM util.demo_refresh_log ORDER BY id DESC LIMIT 1;      -- the run just made
SELECT * FROM mart.v_data_quality WHERE failed_rows > 0;           -- no rows
```

Every demo user signs in with the demo password. The module copies (brand, part, warehouse and employee snapshots) are filled by the dataset itself, as their publish jobs would fill them; Forecasting's demand copies by the pipeline.

```sql
SELECT status, count(*) FROM forecast.recommendation
 WHERE forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded') GROUP BY 1;   -- decided
```

## Demo-day checklist

1. **Refresh** the demo data (the dashboard command locally, the job in Azure). Do it before the warm-up, not during the talk: a refresh removes whatever the audience has just seen.
2. **Warm up every service.** In Azure the apps scale to zero; open the gateway and one page of each module (stock, fleet, purchase orders, forecasts, reports) so no first request waits for a cold start.
3. **10 minutes before the talk, sign in once as each demo user** you will show, and open their start page.

## The planned rebuild for the defence

The pre-defence (9 January 2027) uses the demo as it was rebuilt on 25 December 2026. For the defence (1–6 February 2027)
one rebuild is planned: **Monday 25 January 2027, after that morning's forecast run** (05:00 UTC), with `demo-rebuild.yml`, and
only with the owner's approval on the day. It draws new data, so afterwards compare the CP-4821 card's quantity and saving,
the KPI figures and the screenshots with the documents that quote them.

## If a refresh was forgotten

A database loaded on 14 December 2026 and used weeks later still has to work, only with older dates. That check (data quality, due list, reservations and expected receipts on aged data, with the accepted bands) is part of stage 10, before the first Azure deployment (#85).
