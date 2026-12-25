# Load test: response time with 50 users and 20,000 SKUs

NFR01 (#308): the 95th percentile of catalogue searches, stock look-ups and maintenance updates is at most 2.0 seconds with 50
concurrent users across 20,000 SKUs in Azure. US03 asks the same limit for a catalogue update.

**Status: run against production on 25 December 2026** (first planned for 29 December). **NFR01 is met:** the slowest 95th
percentile is 562 ms against 2,000 ms. Of US03, the change of a single part is measured and met; the upload of a catalogue CSV is
not measured (#308). The demo was rebuilt the same afternoon. A repetition follows the steps below, and each step that touches
production needs the product owner's word on the day.

## Results of 25 December 2026

50 users for 10 minutes on 20,032 parts, one run, not repeated ([run 51777693129](https://github.com/sgorgun/SmartSpare/actions/runs/51777693129)). Times in milliseconds:

| Request | Count | p50 | p95 | p99 | Slowest | Errors | p95 ≤ 2,000 ms |
|---|---:|---:|---:|---:|---:|---:|---|
| Catalogue search | 4,933 | 172 | **302** | 537 | 2,315 | 0 % | met |
| Stock look-up | 3,513 | 228 | **562** | 911 | 2,483 | 0 % | met |
| Engine-hours reading | 920 | 182 | **250** | 443 | 1,611 | 0 % | met |
| Part edit (US03, one part) | 139 | 168 | **341** | 620 | 902 | 0 % | met |

| Circumstance | Value |
|---|---|
| Version | `9bc8832e` on the gateway, the six services and their jobs, the same revisions at 12:54, 13:23 and 14:13 and no deployment between; the three database jobs on their unchanged older image `54e4b6f2` |
| Load generator | GitHub-hosted runner in Azure `westus2`; the gateway is in North Europe. Median TCP connect time 137 ms, part of every new connection |
| CPU credits | 284 before, 283 at the lowest |
| Database during the test | CPU at most 52 %, 24 connections, 23.3 % of the storage |
| Service orders drafted by the readings | none |

- **Single slow answers:** a few requests took longer than 2 seconds. The limit applies to the 95th percentile.
- **Part edits:** when two planners change the same part, the second gets 409 by design. The test counts that as an answer, not
  as an error, and does not record how often it happened.
- **At the same time** the schedule watchdog, which every warm-up starts, was in its last seconds, before the 10 measured minutes began. It only reads run times.

**Cold start**, separately, at 14:09 with all seven apps at zero and 20,032 parts
([run 51782745034](https://github.com/sgorgun/SmartSpare/actions/runs/51782745034)). It has no limit and is no part of NFR01:

| Step | First time | Again, warm |
|---|---:|---:|
| First page | 30.7 s | not measured |
| The app asks who is signed in | 0.5 s | not measured |
| Sign-in | 16.9 s | not measured |
| Parts | 2.6 s | 0.5 s |
| Stock | 1.2 s | 0.8 s |
| Purchase orders | 3.2 s | 0.5 s |
| Service orders | 2.6 s | 0.5 s |
| Forecasting (no forecast at this size) | 1.6 s | 0.5 s |

An earlier attempt ([run 51780888580](https://github.com/sgorgun/SmartSpare/actions/runs/51780888580)) refused to start because Fleet was still awake; it timed nothing.

**The load job ended as failed, and the data was complete.** Execution `demo-refresh-4uluiwh` ([run 51773966213](https://github.com/sgorgun/SmartSpare/actions/runs/51773966213))
loaded the 20,000 SKUs in 20.5 minutes. Its last step, the data-quality query, then hit the driver's default command timeout of
30 seconds, and the job ended as failed.
- The dataset itself was committed: it is loaded in one transaction, the log says "Loaded the demo dataset with 20000 SKUs", and
  the measurement counted 20,032 parts before it started.
- **The data-quality check has no result for this load.** The product owner decided to measure on this data.
- The rehearsal could not show it: the same query was faster on the developer machine.
- The query now has its own limit of 10 minutes, with a test (`DemoRefreshTests`).

**The rebuild** ([run 51784007329](https://github.com/sgorgun/SmartSpare/actions/runs/51784007329)) took 25 minutes and passed every step, the data-quality check and the demo walk
included. Afterwards the demo had 2,032 parts (2,000 generated and 32 named), models for the four demand classes, a succeeded
forecast run of 7,179 series, the CP-4821 transfer of UC01 and working sign-ins of the demo users.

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
- **In production** the load raised the used storage from 4.4 to 7.9 GiB on 25 December.
- **CPU credits:** a B1ms has a 20 % baseline and about 288 credits (295 were read before the load of 25 December, 286 after it). `tools/response-time.sh`
  reads `cpu_credits_remaining` and refuses to start below 100; it records the credits before, the lowest during the test, the
  highest CPU, connections and storage.

## Steps on the day

| # | Step | Who |
|---|---|---|
| 1 | **Export** the decisions and measurements made since the last rebuild, read only: `python tools/demo_export.py <gateway-url> <end of the last rebuild, ISO time with offset> <directory>`. It fails if any part is incomplete. The ledger is read from the given time on: a time before the end of the last rebuild would also read everything the rebuild wrote | the owner, or on the owner's word |
| 2 | **The owner confirms the export.** Without it nothing below starts | the owner |
| 3 | Read-only checks: storage (above), no deployment or job running, one version everywhere (record it) | |
| 4 | **Pause demand publishing**, a change of an Azure job: the 20,000-SKU history would otherwise go through CloudAMQP (1 million messages a month). Wait until a publish run that has started is finished | on the owner's word |
| 5 | **Switch the scheduled demo walk off** right before the load (`gh workflow disable demo-walk.yml`): it would fail on this data. Then **load 20,000 SKUs:** `run-job.yml`, job `demo-refresh`, `parts` 20000. The number applies to that one execution; the job stays at 2,000 | on the owner's word |
| 6 | No training at this size: it needs 6.4 GB and the job has 4 GB. The forecast pages are empty until the rebuild | |
| 7 | Warm up (`warm-up.yml`), wait until the credits are at least 100 | |
| 8 | **Measure:** `response-time.yml`, with the confirmation text | on the owner's word |
| 9 | **Cold start**, separately, after the apps have gone to sleep: `cold-start.yml`. It refuses to measure while a service is awake; wait and start it again | |
| 10 | Check the version again. **Switch the demo walk on** (`gh workflow enable demo-walk.yml`) and see that its state is `active`: the rebuild calls the same workflow | |
| 11 | **Rebuild:** `demo-rebuild.yml` (2,000 SKUs; 24 minutes on 22 December, 25 on 25 December), which ends with the demo walk. **Demand publishing is still paused:** the rebuild starts the publish job itself and does not need its schedule | on the owner's word |
| 12 | **Resume demand publishing** when the rebuild's "Demand publish" has succeeded (2,000 SKUs are loaded then), and see that the old schedule is back | |
| 13 | Screenshots of the KPI page, only now | |

**Why publishing is resumed only after the refresh:** resumed earlier, a scheduled run could publish the 20,000-SKU history. Right
after the refresh the rebuild starts the same job, so its schedule is changed only when that run has finished.

**While publishing is paused** the schedule watchdog reports `inventory-demand-publish` as late and fails; it passes again after step 12.

Step 4 and 12, the cron expression of the one job (1 July, so not during the test; the deployed value is `5-59/15 * * * *`):

```bash
az containerapp job update --name inventory-demand-publish --resource-group <resource group> --cron-expression '0 0 1 7 *'
az containerapp job update --name inventory-demand-publish --resource-group <resource group> --cron-expression '5-59/15 * * * *'
```

## If something fails

| Failure | Way back |
|---|---|
| The export is incomplete | Nothing has changed. Repair and export again, or postpone the test |
| The load fails or exceeds its hour | The refresh wipes the old data and commits that **before** it loads the new data in one transaction. Read the job's log: without "Loaded the demo dataset" the demo has no data until the rebuild, so rebuild at once, as below. With it the data is complete and only a later step failed; the owner decides whether to measure |
| The measurement stops or misses the target | Report the figures as they are. Repeat once only for a technical failure. Then rebuild |
| **The test is abandoned** at any point after the load has started | Stop a running load (`az containerapp job stop --name demo-refresh --resource-group <resource group> --job-execution-name <name>`) or cancel the measurement's workflow run; switch the demo walk on; rebuild on the owner's word; resume publishing as in step 12 |
| The rebuild's refresh fails | Publishing stays paused until 2,000 SKUs are loaded |
| The rebuild fails | `gh run rerun <id> --failed` repeats the failed step and those after it. If the refresh itself fails twice: restore the database to the time before the load ([BACKUP_RESTORE.md](BACKUP_RESTORE.md)) |
| Demand publishing was not resumed | The rebuild itself succeeds, but later demand does not reach Forecasting. The schedule watchdog fails until it is resumed |

**Latest times on 25 December (Vilnius):** the load by 14:00 or not at all, the measurement's end by 16:00, the test **abandoned at
17:00** whatever its state, and the rebuild finished before 19:30 because of the evening deployment. As it went: load 12:57–13:18,
measurement 13:27–13:46, cold start 14:09, rebuild 14:19–14:45, publishing resumed 14:54.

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
| Read-only export | complete in 17 s; later found to miss records in lists above 500, corrected before the export of 25 December |
| A second sign-in from the same address during the setup | reached the limit (429) and stopped the test; the script now waits a minute and tries once more |

Not rehearsed, because it existed only in Azure: the single execution of the refresh job with another number of SKUs, the CPU
credit check, pausing demand publishing and the network path.
