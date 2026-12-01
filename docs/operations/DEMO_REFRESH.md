# Refreshing the demo

The demo dataset dates everything relative to the day it loads, so a database loaded once grows old: due dates pass, reservations expire, expected receipts become overdue. The **demo refresh** wipes the demo data and loads it again with the day it runs as "today" ([ADR 0032](../adr/0032-demo-refresh.md)). It rebuilds; it never shifts dates, because the stock ledger, the audit trail and the price history are append-only.

## What a refresh does

1. It refuses to run unless the environment is marked as a demo (`SMARTSPARE_DEMO_ENVIRONMENT=true`) and the command has `--confirm`.
2. It purges every queue of the broker (services topology and Azure), so no message about the wiped data is delivered afterwards.
3. In one transaction, as the database owner, it truncates every application table (outbox and inbox included) and restarts their ids, then loads the data the migrations seed (`db/demo/migration_seed.sql`).
4. It loads the demo dataset (2,000 SKUs by default) and sets the demo users' passwords.
5. It writes a row to `util.demo_refresh_log` (when, who, where, size, queues purged) and fails unless `mart.v_data_quality` reports no failed row.

**Kept:** the migration histories, the Data Protection keys (sign-in cookies stay readable) and the refresh log. **Wiped:** everything else, including the demo's audit trail and anything changed during a demo (new records, changed thresholds, renamed brands).

**Same ids and codes after every refresh.** FT724KLP2024DEMO, CUST-000142, the document numbers and every catalogue record keep their ids and codes, so a rehearsed demo path, the docs and the E2E scenarios still find them. `DemoRefreshTests` checks this in every PR.

The services should be idle while it runs. A service holding a lock on a table makes the refresh stop after 30 seconds with a lock timeout; run it again once the service is idle.

## Running it

### Locally (Aspire)

In the Aspire dashboard, open the **postgres** resource's menu and choose **Refresh demo data**. The command sets the demo mark itself, since a local stack is always a demo environment. In the services topology (`--topology services`) it also purges the local RabbitMQ, or CloudAMQP when `ConnectionStrings:messaging` is set for the AppHost.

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

### In Azure (stage 10)

The refresh runs as a manually triggered Container Apps job from the MigrationRunner image. It sets `SMARTSPARE_DEMO_ENVIRONMENT=true` only in the demo deployment, and it reaches the database and CloudAMQP with the same Key Vault secrets as the services. The job and its one start command are part of the first deployment (#85):

```bash
az containerapp job start --name <demo refresh job> --resource-group <resource group>
```

The execution name is logged as "who ran it" in `util.demo_refresh_log`.

## After a refresh

```sql
SELECT * FROM util.demo_refresh_log ORDER BY id DESC LIMIT 1;      -- the run just made
SELECT * FROM mart.v_data_quality WHERE failed_rows > 0;           -- no rows
```

Every demo user signs in with the demo password. The module copies (brand, part, warehouse and employee snapshots) are filled by the dataset itself, as their publish jobs would fill them.

## Demo-day checklist

1. **Refresh** the demo data (the dashboard command locally, the job in Azure). Do it before the warm-up, not during the talk: a refresh removes whatever the audience has just seen.
2. **Warm up every service.** In Azure the apps scale to zero; open the gateway and one page of each module (stock, fleet, purchase orders, forecasts, reports) so no first request waits for a cold start.
3. **10 minutes before the talk, sign in once as each demo user** you will show, and open their start page.

## If a refresh was forgotten

A database loaded on 14 December 2026 and used on 3 January or 16 February 2027 still has to work, only with older dates. That check (data quality, due list, reservations and expected receipts on aged data, with the accepted bands) is part of stage 10, before the first Azure deployment (#85).
