# Load test: response time with 50 users and 20,000 SKUs

NFR01 (#308): the 95th percentile of catalogue searches, stock look-ups and maintenance updates is at most 2.0 seconds with 50
concurrent users across 20,000 SKUs in Azure. US03 asks the same limit for a catalogue update.

**Status: prepared, not run against production.** Every step below that touches production needs the product owner's word on the
day. The planned day is 29 December 2026, 09:00–14:00 in Vilnius (provisional).

## What is measured

| Request | Share | Who | Limit |
|---|---:|---|---|
| Catalogue search (`GET /inventory/parts?search=`) | 50 % | all 50 users | p95 ≤ 2.0 s |
| Stock look-up (one part at every hub, or a hub's list) | 38 % | all 50 users | p95 ≤ 2.0 s |
| Engine-hours reading (`POST /fleet/machines/{id}/readings`) | 10 % | 15 service engineers | p95 ≤ 2.0 s |
| Part edit (`PUT /inventory/parts/{id}`), US03, reported separately | 2 % | 5 planners | p95 ≤ 2.0 s |

- **Load:** 2 minutes from 0 to 50 users, not measured, then 10 minutes with 50 users, with 1 to 5 seconds between requests.
- **Reported per request type:** count, p50, p95, p99, maximum and error rate (at most 1 %).
- **Fixed number of users:** slow answers also lower the load, so the number of requests is part of the result.
- **Unchanged for the test:** the sign-in limit, one replica per service, the connection pools and the database size.
- **The test stops itself** at more than 20 % errors or a p95 above 10 seconds. By hand: cancel the workflow run.
- **Cold start** is measured separately with `cold-start.yml` and never mixed with these figures.

Readings cannot be deleted. They repeat the machine's last hours, on 15 machines more than 100 hours from any service, so they
draft no service order; the test fails if one is drafted. The machines of the demo story are left out.

## Where the load comes from

A GitHub-hosted runner. Its network distance to the gateway is **part of every measured time**, as it is for a user. The
workflow records the runner's Azure region and the median TCP connect time to the gateway next to the result.

## Password and sessions

- The demo password is a secret of the production environment. It reaches k6 as an environment variable; GitHub masks it in logs.
- The scripts never print the password, a cookie or a token, and k6 runs without request logging.
- k6 hands its summary function the return value of the sign-in step, the 50 sessions included. The script therefore writes only
  the figures it names, and the workflow uploads only those files.
- The rehearsal checks this: neither the password nor a session cookie may be found in the output or the result files.

## Database storage and CPU credits

- **Storage:** 32 GiB, `autoGrow: 'Disabled'` (`infra/modules/platform.bicep`). It **cannot grow by itself**, so neither the
  size nor the cost changes. If it were enlarged by hand, it **could never be reduced**
  ([Azure limits](https://learn.microsoft.com/azure/postgresql/configure-maintain/concepts-limits)): that needs a new server.
- The server becomes read-only when less than 5 GiB are free. In the rehearsal 20,000 SKUs took **1.6 GB** and 1 GB of
  transaction log; the refresh empties the old tables before it loads, so the two sizes do not add up. Before the load, read the
  `storage_used` metric: at least 10 GiB must be free, or the load is not started.
- **CPU credits:** a B1ms has a 20 % baseline and at most 288 credits. The load of the data uses them. `tools/response-time.sh`
  reads `cpu_credits_remaining` and refuses to start below 100; it records the credits before, the lowest during the test, the
  highest CPU, connections and storage.

## Steps on the day

| # | Step | Who |
|---|---|---|
| 1 | **Export** the decisions and measurements of 28 December, read only: `python tools/demo_export.py <gateway-url> 2026-12-28T00:00:00+02:00 <directory>`. It fails if any part is incomplete. The ledger is read from the given time on: a time before the last rebuild would also read everything the rebuild wrote | the owner, or on the owner's word |
| 2 | **The owner confirms the export.** Without it nothing below starts | the owner |
| 3 | Storage check (above) | |
| 4 | **Pause demand publishing**, a change of an Azure job: the 20,000-SKU history would otherwise go through CloudAMQP (1 million messages a month) | on the owner's word |
| 5 | **Load 20,000 SKUs:** `run-job.yml`, job `demo-refresh`, `parts` 20000. The number applies to that one execution; the job stays at 2,000 | on the owner's word |
| 6 | No training at this size: it needs 6.4 GB and the job has 4 GB. The forecast pages are empty until the rebuild | |
| 7 | Warm up (`warm-up.yml`), wait until the credits are at least 100 | |
| 8 | **Measure:** `response-time.yml`, with the confirmation text | on the owner's word |
| 9 | Resume demand publishing | |
| 10 | **Rebuild:** `demo-rebuild.yml` (2,000 SKUs; 24 minutes on 22 December), which ends with the demo walk | on the owner's word |
| 11 | Screenshots of the KPI page, only now | |

Step 4 and 9, the cron expression of the one job (1 July, so not during the test; the deployed value is `5-59/15 * * * *`):

```bash
az containerapp job update --name inventory-demand-publish --resource-group <resource group> --cron-expression '0 0 1 7 *'
az containerapp job update --name inventory-demand-publish --resource-group <resource group> --cron-expression '5-59/15 * * * *'
```

## If something fails

| Failure | Way back |
|---|---|
| The export is incomplete | Nothing has changed. Repair and export again, or postpone the test |
| The load fails or exceeds its hour | The refresh wipes the old data and commits that **before** it loads, so the demo has no data, or only part of it, until the rebuild. Resume publishing, then rebuild at once |
| The measurement stops or misses the target | Report the figures as they are. Repeat once only for a technical failure. Then rebuild |
| The rebuild fails | `gh run rerun <id> --failed` repeats the failed step and those after it. If the refresh itself fails twice: restore the database to the time before the load ([BACKUP_RESTORE.md](BACKUP_RESTORE.md)) |
| Demand publishing was not resumed | The rebuild waits for complete demand copies and fails after 15 minutes; resume it and repeat |

**Latest times on 29 December (Vilnius):** the load starts by 11:00 or not at all; the measurement ends by 13:00; the test is
**abandoned at 14:00** whatever its state, and the rebuild starts. That leaves the afternoon for a second rebuild and a restore,
so the demo is ready on 30 December.

## Rehearsal

On a developer machine, with the gateway and the six services, a separate database (1 CPU, 2 GB) and a separate RabbitMQ:

```bash
CONFIRM_WRITES=yes DEMO_USER_PASSWORD='<demo user password>' INSECURE=true STEADY=3m \
  tools/response-time.sh https://host.docker.internal:<gateway port> 20000
```

**Done on 24 December 2026.** Its response times say nothing about Azure and are not a result of NFR01.

| Checked | Result |
|---|---|
| Load of 20,000 SKUs | 3 min 49 s; 20,032 parts, 2.1 million stock movements, 1.6 GB |
| 50 sign-ins under the unchanged limit | all succeeded, 5 min 47 s |
| 50 users for 3 minutes | 2,924 requests of the four types, no error, every threshold held |
| Service orders drafted by the readings | none (838 before and after) |
| Password, session cookies, tokens in the output, the results and the export | none found |
| Read-only export | complete in 17 s |
| A second sign-in from the same address during the setup | reached the limit (429) and stopped the test; the script now waits a minute and tries once more |

Not rehearsed, because it exists only in Azure: the single execution of the refresh job with another number of SKUs, the CPU
credit check, pausing demand publishing and the network path.
