# Backups and restore

For operators. How the production database is backed up, how it is restored, and the drill that proves a backup restores
completely. Stage 10 (STAGE_10_PLAN); ADR 0009.

## What is backed up

| What | How | Kept | Where defined |
|---|---|---|---|
| The PostgreSQL Flexible Server (one database, a schema per module) | Azure's automatic backups: daily snapshots and the transaction log, so any moment of the retention window can be restored (point in time) | 7 days, locally redundant (no geo-redundancy: ADR 0009, cost) | `infra/modules/platform.bicep`, `backup.backupRetentionDays` |
| The application's code and the database schema | Git: every migration and its SQL (`db/sql`), the bootstrap (`db/bootstrap`) | for ever | the repository |
| Container images | Azure Container Registry: every image an app or job uses, plus the newest five tags per repository | until replaced | `tools/registry-cleanup.sh` |
| The demo dataset | rebuilt, not restored: `MigrationRunner refresh-demo-data` (DEMO_REFRESH.md) | — | `db/testdata/T001__demo_dataset.sql` |

Nothing else holds state: the broker's queues are transient (the outbox redelivers), and Grafana Cloud keeps telemetry for
14 days.

## Restoring production (the owner's terminal: `az` runs there only)

Azure restores a Flexible Server **into a new server**; the old one stays until it is deleted.

1. Pick the moment: the last good time before the fault, in UTC, within the last 7 days.
2. Restore into a new server in the same resource group:

   ```bash
   az postgres flexible-server restore --resource-group <resource group> --name <new server> \
     --source-server <current server> --restore-time "<yyyy-MM-ddTHH:mm:ssZ>"
   ```

3. Check the restored server before switching: connect with the migrator login, then
   `SELECT max(migration_id) FROM inventory.__ef_migrations_history;` and the row counts the drill compares (below).
4. Point the apps at it: each app's and job's connection string is a Key Vault secret (`db-<service>`, referenced by
   `ConnectionStrings__smartspare` in `infra/modules/apps.bicep`). Write the new host into them with `tools/azure-secrets.sh`
   (the owner's terminal), then redeploy every service (`gh workflow run daily-deploy.yml --ref main -f all=true`), so every
   app and job reconnects.
5. Run the smoke test of each service (the deploy does) and `GET /bff/version`.
6. Delete the old server only after a day of normal operation on the new one (it keeps costing until deleted).

Rolling back a deploy is not a database restore: migrations are forward-only and stay backward compatible, so the previous
image runs on the newer schema (DEPLOYMENT.md, "Rolling back").

## The restore drill (local, no Azure)

`tools/restore-drill.sh [parts]` proves on a scratch database that a logical backup restores completely:

1. A PostgreSQL 17 container; the MigrationRunner builds every module; T001 loads the demo dataset (200 SKUs by default).
2. `pg_dump --format=custom`, then `pg_restore` into an empty database.
3. It compares every table's row count before and after, counts the migration histories, and checks the ledger invariant
   (every `stock_balance` equals the sum of its ledger movements). Any difference fails the drill.

A restore into a **different** cluster needs the roles first: run `db/bootstrap` (the MigrationRunner does) before
`pg_restore`, because the dump references the application's roles in its grants.

**Last run:** 9 December 2026, on `main` after R7 (the night run): the dump (about 4 MB) restored 140 tables and 98,364 rows
identically, 7 migration histories, every stock balance equal to its ledger.
