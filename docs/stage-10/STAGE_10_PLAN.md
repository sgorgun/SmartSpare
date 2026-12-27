# SmartSpare — Stage 10 Plan: Azure production

Status: **accepted by the owner** (proposed 9 December 2026 in the owner's night run, accepted the same day; decisions in section 7). Stage 10 of the work plan
([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)), window 13–14 December 2026,
release target **v0.10.0** before the code freeze on 15 December, tracked in #533. Most of the stage was pulled forward: the first deployment of
the services topology went live in stage 8 (#85, STAGE_8_PLAN 15.32–15.33), with the production cron jobs.

**Rule for this plan (owner, 9 December):** only what costs nothing and changes no Azure setting, secret or GitHub setting is
done without the owner; everything else is listed under "needs the owner".

## 0. Handoff (12 December 2026, morning, after the night run)

The handoffs of 10 and 11 December are in the history of this file; their rules (deploy, forecast-run pause, demo
rebuild) are kept below.

**State.** `main` is at `450b3ed2`, and its post-merge CI (run 48908801066) is green. Coverage of business logic is
77.8 % (gate 77 %). Merged overnight:
- #612: decisions 32–33 (section 7), the #558 demo-story claims; closes #558 and #602.
- #615: the final UI design specification, 35 pages; closes #604.
- #616: the recommendations page's introduction is in the prerender (#582); FRONTEND.md 9.9 explains simulated and
  observed LCP, and `tools/lighthouse.sh` reports both.

No pull request is open. No session job or timer is running.

**Production is already at `450b3ed2`.**
- `GET /bff/version` returns `450b3ed2d70dba7e7833fd5ed1d8c3a68e2320c5`.
- The first scheduled run of `daily-deploy.yml` (48955006061) started at **08:57 UTC on 12 December**, not at 17:43. It
  was most likely GitHub's late delivery of 11 December's schedule; no scheduled run appeared on 11 December.
- Its gate passed: CI 48908801066 green, watchdog 48951212431 green.
- It deployed the gateway (48955041706) and the migrations (48955043496); both succeeded.
- So #612 and #616 are live. Tonight's 17:43 UTC run deploys only what merges after `450b3ed2`; with nothing merged it
  finds no changes. Check that it fires on time.
- Earlier deploys: 11 December 22:22 UTC, 48888378349 (gateway 48888453633, `9debec0f`, demo walk 48889103082 green). No
  rollback was needed.

**What must run next (the new session).** No demo walk has run since the 08:57 deploy. Run, in order:
1. `gh workflow run demo-rebuild.yml --ref main`. It refreshes the demo with #612's data and ends with the demo walk,
   which must be green. The owner asked for this (item 3d).
2. `gh workflow run lighthouse.yml --ref main` for #582.
   - Read the recommendations page's simulated and observed LCP, mobile and desktop (FRONTEND.md 9.9).
   - Compare them with run 48824912895: mobile 21.9 s simulated, 4.2–4.4 s observed.
   - Record the figures in #582. Close it only if the figures show the fix works.

**Open issues.**
- #533: stage 10 and the running log.
- #582: the Lighthouse after-figures.
- #608: search fields drop the search when left within the debounce.
- #589: the en-US ICU shard.
- #566 (`Idempotency-Key`, `future`) and #568 (SS503 status): known limitations, documented in `docs/api/concepts`.
- The v0.11.0 and `future` lists are otherwise unchanged since 11 December; #558 and #604 are closed.

**Adaptive UI (#604, closed).**
- The specification is `docs/ui/UI_DESIGN_SPECIFICATION.pdf`: 35 pages, production screenshots at `b859666a`
  (12 December, `ui-screenshots.yml` 49020677586, the spanned Duo with the hinge), 164 shots on 11 devices including
  Galaxy Z Fold5 (folded and unfolded), Surface Duo (single and spanned), ultrawide and 4K.
- The minimum is met. Three of the four maximum items are met: device detection, display settings, and one-hand use with
  the bottom navigation.
- "Any screen type" stays **partly met** only because smartwatches are out of scope by decision: the spanned Duo is
  hinge-aware since #620 (nothing on the hinge, checked by `AdaptiveUiTest` and shown in the PDF).

**Owner items (section 3).**
- Open: O2 (restore point), O3 (the month's spend), O6 (Key Vault keys and rotation), O8 (the production restore drill,
  #310).
- O4 is done (`DEPLOY_ON_PUSH=false`). O1, O7 and O9 are done, and O5 (#16) is in `future`.
- #558 was answered on 12 December (decisions 32–33).

**Deploy rules (ADR 0009 amendment 6, [DEPLOYMENT.md](../operations/DEPLOYMENT.md)):**
- `DEPLOY_ON_PUSH=false`: a merge to `main` deploys nothing. Production changes only through `daily-deploy.yml` and the
  release deploy.
- One batched deploy a day: `daily-deploy.yml` on its own schedule at 17:43 UTC (19:43 Vilnius; decision 17, #576).
  - It deploys **only when main's latest post-merge CI is green** and the schedule watchdog is green or explained;
    otherwise its gate skips that day and gives the reasons in the summary.
  - `gh workflow run daily-deploy.yml --ref main` runs the same gate by hand.
  - Afterwards: the smoke tests, `GET /bff/version`, and `demo-walk.yml` green.
  - While a session runs the deploy, nobody merges between 19:30 and 21:00 Vilnius until it says the deploy is done
    (decision 15).
- "All checks green" means main's post-merge CI run, not the pull request's run.
- The release deploy (`release-deploy.yml`) is mandatory at every stage end. Roll back by redeploying the last green
  commit or tag (`gh workflow run release-deploy.yml --ref main -f tag=<previous tag>`), or roll forward with a revert;
  never move a tag.
- Only security package updates in the review window (#532).

**Forecast-run pause and the Grafana silence (section 7, decision 11).**
- No weekly forecast run on 14 and 21 December. `forecast-run-schedule.yml` (run 48391928279) set the job to run once on
  28 December; `action=resume` undoes it.
- The Grafana silence 7b9e3f92-746d-4735-937e-ab8096bd7d6b mutes "Weekly forecast run missing"
  (`ss-forecast-run-missing`) until 24 December 00:00 UTC.
- The watchdog does not check the forecast run, so the pause cannot read as late.

**Demo rebuild:** `gh workflow run demo-rebuild.yml --ref main`. It runs the refresh, the demand publish, training, the
forecast run, the demo decisions and the demo walk, each only after the previous one succeeded. The production demo is the
API sandbox ([docs/api/guides/sandbox.md](../api/guides/sandbox.md)); it is reset only at the owner's request.

**What's next:**
1. The demo rebuild and Lighthouse above.
2. The remaining expert-review fixes.
3. Stage 10's items that need nothing from the owner (section 4).
4. `v0.10.0` with its release deploy.
5. The code freeze on 15 December (section 5).

## 1. Where production stands (verified 9 December 2026)

| Item (section 13 of the architecture) | State | Evidence |
|---|---|---|
| Infrastructure, all services through their pipelines | **done** (stage 8) | `infra/` (Bicep), `deploy-<service>.yml`; every deploy of 8–9 December green with its smoke test |
| Production cron jobs | **done and running** | Loki, last 26 h: `inventory-reservation-expiry` and `inventory-demand-publish` every 15 minutes; `outbox-retention-*` (5 services), `procurement-lead-time-publish`, `reporting-audit-purge` daily; last 8 days: `forecasting-train` (Sunday) and `forecasting-forecast-run` (Monday) |
| KEDA scaling, scale to zero, measured cold start | **done** (ADR 0009 amendments 4–5) | `cold-start.yml` run 47948656974 |
| Forwarded headers behind the ingress | **done** (stage 8, #48) | the gateway's sign-in and antiforgery work on the public URL |
| Deploy policy for the review and defence windows | **done** (#511, ADR 0009 amendment 6) | `daily-deploy.yml`, `release-deploy.yml`, `GET /bff/version` |
| Alerting live | **yes**: all 4 rule groups (11 rules) and all 6 dashboards are applied in Grafana Cloud since 9 December (R8 closed), and the broker alerts have production data since the same day (R9 closed) | 9 December, after the owner's apply (O1): 11 of 11 rules normal and healthy, last evaluated at 11:52 UTC; "Weekly forecast run missing" evaluates real data (`smartspare_forecast_last_success_age_seconds`, newest 0.1 s after the run job, oldest live series 33 h, threshold 8 days), not its no-data state; 6 dashboards in the SmartSpare folder. After O7, 15:16 UTC: "Dead letters" and "Queued messages" read "Normal" with data instead of "Normal (NoData)"; `smartspare_broker_*` has the 5 dead-letter queues (all 0), the consumer queues (all 0), 5 connections and 3,387 published messages |
| Backups | **configured; procedure documented; drill passed** | `platform.bicep`: 7-day point-in-time restore; [BACKUP_RESTORE.md](../operations/BACKUP_RESTORE.md); `tools/restore-drill.sh` on a scratch database: 140 tables, 98,364 rows restored identically, every balance equal to its ledger. That a restore point exists in Azure needs the owner (`az`) |
| Cost monitoring | **configured** | `infra/modules/budget.bicep`: monthly budget EUR 40 with alerts to the owner (ADR 0009 amendment 3); the actual spend needs the owner (Cost Management) |
| Entra logins per service, per-module roles (#16) | **not done** | needs Azure changes |
| Key Vault keys and rotation | **not done** | needs Azure changes and secrets |

## 2. Done without the owner (this stage)

1. **Restore drill and procedure** (`tools/restore-drill.sh`, BACKUP_RESTORE.md): local, no Azure.
2. **Verification record** (section 1) from Loki, Grafana (read-only) and the repository.
3. **The coverage gate to 77** (#63), in its own PR, since `main`'s figure allows it: 77.8 % at v0.9.0 (#527).

## 3. Needs the owner

| # | Step | Why the owner | Effort |
|---|---|---|---|
| O1 | Apply the Grafana Terraform (`tools/grafana-cloud.sh`, plan then apply): adds the `smartspare-forecasting` rule group (2 rules), the 2 parked-event rules of `smartspare-messaging` and the forecasting dashboard. **Done 9 December:** 2 added, 2 changed, 0 destroyed; 11 of 11 rules live and healthy (R8) | Grafana Cloud changes are the owner's | 10 min |
| O2 | Confirm a restore point: `az postgres flexible-server backup list` (or the portal); optionally a point-in-time restore into a scratch server, deleted after | `az` runs in the owner's terminal; a scratch server costs money for its hours | 5 min (30 with the scratch restore) |
| O3 | Read the month's spend in Cost Management against the EUR 40 budget | billing access | 5 min |
| O4 | `DEPLOY_ON_PUSH=false` on the morning of 10 December (already planned) | GitHub settings | 1 min |
| O5 | #16: Entra logins per service and per-module roles. **Cut to `future`** (9 December, section 7, point 8) | Azure and database role changes | 0.5–1 day |
| O6 | Key Vault keys and rotation | secrets | 0.5 day |
| O7 | Deploy the broker metrics job (R9); a 15-minute cron job of 0.25 vCPU within the Container Apps free grant. `deployBrokerMetricsJob = true` is on `main` since #536. Phase "apps" of `infra.yml` deploys every app and job at the commit it runs on, so the images of that commit must exist first: (1) `gh workflow run images.yml --ref main` and wait for it to succeed; (2) `gh workflow run infra.yml --ref main -f mode=what-if -f phase=apps`: expect the new job `broker-metrics` and the image tags of the apps and jobs moving to that commit, nothing deleted; (3) `gh workflow run infra.yml --ref main -f mode=deploy -f phase=apps`. Steps 1–3 run at the same commit of `main` (no merge in between). Afterwards I check that "Dead letters" and "Queued messages" get data and update SCHEDULES.md and the README's cloud table | an Azure change | 45–60 min, mostly waiting |
| O8 | Run the production restore drill, `tools/restore-drill-azure.sh rg-smartspare-prod --confirm` (#310, [BACKUP_RESTORE.md](../operations/BACKUP_RESTORE.md)). It restores production to a point in time into a temporary server, verifies it against production and deletes it in the same run, also on failure | costs money (about EUR 0.02–0.05) and changes Azure for the length of the run | 30–45 min |

## 4. Cut order

Unchanged from the architecture: if the window is short, **per-module roles (#16) go first, then key rotation, then the rest;
never the cron jobs** (already running). Given that the expert reviews (2–10 December) and the stage 9 fixes come first, the
proposal is to move O5 and O6 to stage 11 or `future` unless the owner has the day for them on 13–14 December.

**As decided (9 December):** #16 (O5) is cut to `future`. It is first in the cut order and needs the owner's Azure and role
changes, while the expert-review fixes come first. O6 stays listed for the owner. Stage 10's remaining work is what needs
nothing from the owner, in this order. The cron jobs are never cut.

## 5. The code freeze on 15 December (proposal)

**In the freeze (merged and green before 15 December, 00:00 Vilnius):**
- v0.9.0 and everything on `main` at that time; stage 10's PRs (this plan, the restore drill, the gate at 77);
- the expert-review fixes of 10 December that are merged by then;
- the last daily deploy of 14 December, and a release deploy of the freeze tag (`v0.10.0`), so production runs exactly the
  frozen code (`GET /bff/version`).

**After the freeze (stage 11, fixes only):** findings of the full review after the freeze and of the expert reviews; #520's
remaining tables; #516-style SDK servicing updates; #504, #513 and other `future` items stay after the defence.

**The coverage gate:** raised from 74 to **77** after v0.9.0 (#527; the figure was 77.8 %, above the 77.5 % kept as
headroom against noise). It never goes down.

## 6. Found during the stage

| # | Found | Finding | Fix |
|---|---|---|---|
| R8 | 9 Dec, the night run's alerting check | **The forecasting alerts and dashboard were never applied to Grafana Cloud.** The repository defines 4 rule groups with 11 rules and 6 dashboards (`infra/grafana`, `infra/grafana/tests`); Grafana Cloud had 3 groups with 7 rules and 5 dashboards. Missing were the `smartspare-forecasting` group ("Forecast run failed", "Weekly forecast run missing", 8m, 7 December), the two parked-event rules of `smartspare-messaging` ("Archived hub in use", "Expected receipt refused") and the "SmartSpare forecasting" dashboard, so a failed or missing weekly run would not alert. The 7 live rules were normal and healthy. | **Closed 9 December.** The owner applied `tools/grafana-cloud.sh` (O1): 2 added, 2 changed, 0 destroyed; rule groups forecasting 2, http 2, messaging 5, platform 2. Checked afterwards: 11 of 11 rules normal and healthy, "Weekly forecast run missing" evaluates data, not its no-data state (section 1, "Alerting live"); 6 dashboards. The owner's second run timed out starting the provider from the Windows bind mount; `tools/grafana-cloud.sh` now keeps the provider in named Docker volumes. |
| R9 | 9 Dec, the expert-review checklist (README's cloud table against `main`) | **The broker metrics job is not deployed in production, so two alerts can never fire.** `infra/main.prod.bicepparam` sets `deployBrokerMetricsJob = false` (infra/README says "off"), but SCHEDULES.md listed `broker-metrics` as a running production job. Its gauges (queue depth, dead letters, the monthly message count) feed the "Dead letters" and "Queued messages" alerts and the messaging dashboard, which therefore have no production data: a dead-lettered message would not alert. The 11 deployed cron jobs (the README's count) all run. | SCHEDULES.md corrected (#526). **Closed 9 December** (O7): `deployBrokerMetricsJob = true` (#536); images 48305935343, what-if 48309165416 and infra deploy 48316408739 at `26f12b2` (an earlier what-if, 48301223772 at `cdc60b0`, stopped on R11); the job's first executions failed (R12, fixed in #539, deployed by the six service deploys at `c43e2c1`); since 15:15 UTC the broker gauges arrive and both alerts evaluate data. The job is in SCHEDULES.md, the watchdog (1 h) and `run-job.yml` (#540). |
| R10 | 9 Dec, #527's CI | **A demo-story assertion is nondeterministic.** `DemoStoryTests.Showcase_series_served_by_the_model_rise_into_their_season` failed in run 48218846641 (0 model-served showcase series rose into their season) while `main`'s push run 48218743428 passed it at the same minute on the same code and data; the re-run of the failed jobs passed. T001, FastTree and the training read are seeded or ordered, so the source is elsewhere (candidates on the issue). | **Fixed** (#528). **Cause:** `OutboxDispatcher.DrainAsync` stopped at the first pass that claimed nothing, but the single host's background dispatcher runs during the demo pipeline too and delivers a batch inside the transaction that claimed it (`FOR UPDATE SKIP LOCKED`). When that loop held the last batch of `inventory.demand-publish`'s events, the drain saw nothing to claim and returned, and `forecasting.train` read incomplete demand copies: other series, other class gates, and on 9 December no model-served showcase series. **Fix:** the background pass and a drain take turns (one semaphore), so a drain starts after the loop's batch is committed and returns only when every due message has reached its consumers. `OutboxDrainConcurrencyTests` holds the loop's batch open: it fails on the old dispatcher and passes on the new one. **Ruled out:** order dependence and shared data (the demo collection's other tests write no forecast run, series plan or forecast; the API tests that create runs use other databases); time (both runs started in the same minute of the same day, so with the same horizon and week boundaries); a parallel `float8` sum (the training and inference reads sum `numeric` exactly and cast afterwards); T001, FastTree and the training read (seeded, single-threaded, ordered). The assertion is unchanged. **Recurred on 10 December, second source found the same day:** main's push run 48435502739 (125f3b5) failed the assertion twice while the PR's run 48433332042 had passed it on the identical tree. The PR's shard started at 23:47 UTC on 9 December and main's at 00:36 UTC on 10 December, so the two loaded T001 on different days; "same minute, same day" no longer held. T001 drew the live counter sales after go-live day by day for the days up to today, in scan order, so each new day shifted the draws of every later series: the two complete live weeks the model trains on, and with them the model, changed with the weekday, and on 10 December #554's data had no model-served showcase series rising into its season. **Fix (demo data only):** every series draws the same 21 days (today is at most 20 days after go-live) and keeps those before today, so the training data is the same on every day of a week. `tools/demo_dates.sh` now requires two dates of one ISO week (2 and 3 January 2027, both 2026-W53, in both demo-dates jobs) to give identical complete weeks of sale + repair demand (`inventory.demand_week_lines`); it fails on the old T001. Forecasting, the model and the assertion are unchanged; no retry. **Left:** from one week to the next the calendar moves under the seasonal profiles, so the assertion can still change with the week; that is a date-proof question for the demo-dates jobs, not nondeterminism (tracked in #558). |
| R11 | 9 Dec, the what-if before O7 | **An infrastructure deploy would have removed the deployed version.** The deploy workflows set `SMARTSPARE_VERSION` and `SMARTSPARE_COMMIT` on each app's new revision, but Bicep did not, so phase "apps" of `infra.yml` would have removed both, and `GET /bff/version` would have answered "development" (what-if run 48301223772). Audit of everything the deploy workflows (`deploy-*.yml`, `daily-deploy.yml` and `release-deploy.yml`, which start them), `update-jobs.sh`, `always-on.yml`, `run-migration-job.sh` and `fault-tolerance.sh` set on apps and jobs that Bicep does not: (1) the two version variables on the 7 apps: **now set by Bicep** from the image tag, with the release tag at the commit as the version, the same values the deploy workflows set; (2) the jobs' image (`update-jobs.sh`): Bicep sets the same image, because phase "apps" requires `images.yml` at the same commit; safe; (3) `minReplicas` of the gateway and Identity and the services' `cooldownPeriod` (`always-on.yml`): Bicep computes them from the same `tools/always-on.sh`, so they agree. Only a manual `always-on.yml -f mode=on|off` override is reset to the schedule; run it again after an infrastructure deploy; (4) a revision suffix (`fault-tolerance.sh`, scenario 4) and the per-execution template of `run-migration-job.sh` and `run-job.yml`: they do not persist, so nothing to keep; (5) secret references, scale rules, probes, resources, revision mode, ingress and registries: no workflow sets them, so Bicep is their only source. The reverse drift, the deploy workflows leaving the telemetry label `service.version` at the last infrastructure deploy's commit (a label only), is #537, fixed in #541: the deploy workflows and `update-jobs.sh` set `OTEL_RESOURCE_ATTRIBUTES` with the deployed commit too. | Fixed in #538: `apps.bicep` sets both variables, `infra.yml` passes the version (`APP_VERSION`). O7's second what-if, at the new commit, is the check. |
| R12 | 9 Dec, O7's check after the deploy | **The broker metrics job ran but published no gauges.** Its first executions after O7 (infra deploy 48316408739) failed with "The broker's management API answered 404 Not Found for api/queues": the job takes `RabbitMq__ManagementUrl` from the Key Vault secret `rabbitmq-management`, which is in KEDA's form with the vhost as its last path segment, so it called `https://<host>/<vhost>/api/queues`. The job had never run in production, and the local topology passes a URL without a vhost, so no test saw it. | Fixed in #539: `BrokerManagementClient.ManagementBase` drops a last segment equal to the vhost and any credentials, with unit tests of the production form; deployed by Reporting's deploy workflow, which moves the job to the new image (`update-jobs.sh`). |
| R13 | 9 Dec, the first runs of `demo-walk.yml` (48364591483, 48367517955) | **The showcase card cannot be found in the UI.** The demo data accepts the CP-4821 KLP→PNV card, and decided cards never expire, so in production it sits among at least 500 accepted, 393 overridden and 261 rejected cards of earlier runs. The recommendations page filters only by status and kind; the API's hub and brand filters are not offered, and there is no part search. The rest of the walk passed: version, `/warmup`, six sign-ins, the walkthrough machine, run 2 (7,171 series, 3,311 proposals), models, purchase orders, CP-4821 stock at KLP, the KPIs and the audit ledger. | The demo script shows an accepted transfer card for the explanation and CP-4821 through its series (#546). The page filter is a feature change: #545, for the owner to schedule. **Then the fourth walk (48371190829, #547) showed the showcase is absent, not hidden:** production's newest run (run 2, 8 December) proposed no KLP→PNV transfer for CP-4821. It proposed a purchase at PNV and transfers to VLN, MRJ and KNS, all open, so T002 had nothing to accept and PNV received no transfer; the KLP→PNV transfers of 7 December are dispatched or approved, none received. CI's DemoStoryTests passes on fresh data; production's state moved on with the decisions' transfers and a second run, and the weekly run (Mondays 05:00, next 14 December) moves it again. **Needs the owner (O9):** rebuild the demo on production before the review sessions with `run-job.yml` in order: `demo-refresh`, `inventory-demand-publish`, `forecasting-train`, `forecasting-forecast-run`, `demo-decisions` (infra/README step 8), then `demo-walk.yml` must be green; and decide whether the weekly forecast run pauses in the review window, since each run supersedes the open cards. **O9 run on 9 December (owner approved):** demo-refresh 48380567244, inventory-demand-publish 48381410308, forecasting-train 48382021986, forecasting-forecast-run 48385064842, demo-decisions 48385856527, all succeeded. The demo walk afterwards (48386442756) **still fails step 4:** the fresh run 1 (7,173 series, 5,001 proposals) again proposes a purchase of CP-4821 at PNV and transfers to VLN, MRJ and KNS, no KLP→PNV transfer, so the cause is in production's pipeline, not drifted data. Open; reported to the owner. **Closed (10 December):** the cause was R14 (fixed by #555, rebuilt, walk 48506715010 green), and #545 adds the hub and part filters to the page and the API, so step 4 of the demo script finds the card directly (hub PNV, part CP-4821). |
| R14 | 9 Dec, the O9 rebuild (R13) | **Cause found (10 December): the showcase depended on the dataset size.** CI's `DemoStoryTests` loads T001 at 200 parts; the demo refresh loads 2,000. T001 fixes CP-4821's stock at every hub (KLP 38, PNV 6, the others 3), but its demand at the six hubs other than PNV was a random draw, and the draw moves with the number of parts. Measured on production (demo-walk.yml run 48430354577, read only, run 1): the stock is exactly T001's at every hub, so the refresh restores it; KNS is short by 14.4 and MRJ by 13.8 (their drawn series), PNV by 5.4, and the engine serves the most short first, so KLP's surplus went to KNS (15) and MRJ (14) and PNV got a purchase. PNV's maintenance driver is 0: the repair order T001 seeds is not maintenance demand (#553, the owner's question, not changed). Earlier hypothesis, disproved: training and the forecast run may start on an incomplete demand copy in the cloud topology. In the services topology `inventory-demand-publish` ends once its events are in the broker; Forecasting applies them afterwards, and nothing waited before `forecasting-train` (started about 3 minutes later). The broker gauge (every 15 minutes) showed the demand queue empty at 19:01, 19:16 and 19:31, and the publish job's outbox pending at 19:06, so the gauge cannot tell. Same class as R10, in the cloud topology: CI's demo test runs in the single host, where the drain waits for every event. | Measuring first (owner, 9 December): `demand-copies` (MigrationRunner, read only) compares `inventory.demand_week_publication` with `forecast.demand_week_revision` per hub-week and counts the weeks applied after a moment; `demand-copies.yml` runs it in the migrations job. **Measured 9 December, 21:07 UTC** (demand-copies.yml run 48405351332, about 2 hours after the publish): published 749 hub-weeks, applied 749, missing 0, unpublished changes 0, copy rows 208,456, **last applied 19:05:42 UTC**, applied after 19:07:00 (the training's start) 0. **The demand copy was complete before training: the hypothesis is disproved for the demand weeks.** The other event-fed inputs (demand keys, parts, warehouses and routes, supplier terms, the planning snapshot) were not measured. Stopped there as the owner asked. The `demand-copies` check stays as a tool and as a cheap guard in the rebuild steps. **Fix (demo data only, owner's rule of 10 December: no change to forecasting, the policy, the model or the gate):** the first fix (#554) lowered CP-4821's demand at the other six hubs; the demo-dates job proved the transfer at 2,000 parts, but `main`'s push run then failed `DemoStoryTests.Showcase_series_served_by_the_model_rise_into_their_season` twice (run 48435502739 and its re-run) on the tree the PR's run had passed: the changed series reached training, and the R10 nondeterminism (#528, reopened) decides a margin the change had made thin. Replaced the same night by a stock-side fix: T001's draws are exactly as before, and the other five hubs keep CP-4821 at a planner's maximum of 3, so the engine sends them none and Klaipėda's surplus reaches Panevėžys. `tools/demo_dates.sh` requires the KLP→PNV transfer after the pipeline and T002 at 2,000 parts in CI (#555, run 48443709779). **Rebuilt on production 10 December** at dac9916: demo-refresh 48456518910, inventory-demand-publish 48457438482, demand-copies 48460735199 (749 of 749 hub-weeks applied after the publish, last at 02:35:26 UTC, complete before training), forecasting-train 48463314221, forecasting-forecast-run 48465271298 (run 1: 7,165 series, 5,061 proposals), demo-decisions 48467099672; **demo-walk.yml 48506715010 green**: the CP-4821 KLP→PNV card is accepted (recommendation 5025, 6 units, saving 186 EUR) and PNV has received the transfer. **Closed.** |
| R15 | 10 Dec, main's CI on 6b8b51f (48507201132) and the 09:00 UTC schedule (48510093711) | **Main turned red without a change of ours, and the morning check missed it.** The 10.0.16 security release published high advisories against Microsoft.Bcl.Cryptography <= 10.0.15 (GHSA-jhxf-6qff-p2jg; 10.0.2 arrives through Microsoft.IdentityModel.Tokens) and Microsoft.Extensions.Validation < 10.0.16 (GHSA-rqwp-67g9-2w53, through the 10.0.15 ASP.NET Core packages). `tools/check.sh vulnerabilities` stopped "Build and test" before the build, "Coverage report" then had no test results, and the E2E job's locked restore failed with NU1903. The 10:40 check looked at the deploys and Grafana, not at main's CI. | Every 10.0.15 package pin moves to 10.0.16 and Microsoft.Bcl.Cryptography 10.0.16 is pinned and referenced directly by Infrastructure and Bff; the lock files are regenerated. The morning check and every report now include the conclusion of main's latest CI run. |
| R16 | 10 Dec, the overnight R14 rebuild | **The rebuild chain stopped silently, and the morning check never ran.** The chain (refresh, demand publish, copies wait, training, forecast run, demo decisions, walk) ran as a script in a local session. It ended with exit code 4 after the demo decisions (05:51 Vilnius) without starting the walk, and nobody noticed until 10:39; the 07:17 morning check depended on the same session and did not run, so the walk went green only at 10:45 (run 48506715010) instead of by 07:00. | `demo-rebuild.yml` runs the whole rebuild as one GitHub run: each step is a job that starts only after the one before it succeeded (`run-job.yml`, `demand-copies.yml` and `demo-walk.yml` are callable), it ends with the demo walk, and the first failure fails the run and notifies. The morning check is `demo-walk.yml` on a schedule (05:17 UTC), and the schedule watchdog fails when no walk has succeeded for 30 hours or when main's latest CI is red (R15). Nothing that must happen depends on a session's timer. |
| R17 | 10 Dec, main's CI on ef15d00 (48540604588) | **Main turned red again, from a frozen release.** The upgrade test builds the v0.6.0 MigrationRunner from its tag, with that release's lock files. Between 11:29 UTC (48535814665, no NU1903) and 12:01 UTC the advisory data NuGet serves began to flag Microsoft.Bcl.Cryptography 10.0.2 (GHSA-jhxf-6qff-p2jg), which v0.6.0 locks, so the old runner's restore failed with NU1903 in "Upgrade from v0.6.0 with demo data". PR runs did not show it: the advisory arrived after #561's PR run. The tag cannot change; one rerun of the failed job was recorded. | `tools/upgrade_test.sh` builds the old runner with `NuGetAudit=false`: it only builds a throwaway database. The working tree's runner, every image and `tools/check.sh vulnerabilities` keep the audit as an error. |
| R18 | 10 Dec, the API documentation review (decision 14) | **The documentation did not match the code everywhere.** Cross-checking the reference rows against the generated documents found 17 rows with other statuses (the CSV imports' 429, the import dry run's 200, missing 400s) and one code under the wrong status (`Fleet.CompletionHoursTooLow` is 400, the page said 422). The recorded exchanges found answers the documents did not declare: catalogue creates 422, creating a position 422, changing or archiving a built-in position 422 `Identity.PositionLocked`, deactivating or anonymising the last superadministrator 409, and `SS501`'s `reasons` missing from the ProblemDetails schema. The first Redocly lint found 279 errors (no security requirement on any operation, no tag description). | Fixed in #564 and #565, annotations and pages only; `tools/api_reference_check.py`, `tools/api_examples.py check`, `ApiSpecificationFileTests` and the lint keep them in step. |
| R19 | 10 Dec, the lifecycle test of #565 | **Archiving an employee without a body answers 500** (CI run 48593422712), where a missing required body should be a 400. | **Fixed** (#570): the endpoint takes the body as optional and answers 400 `Validation` naming `LeftOn` without it; `EmployeeArchiveBodyTests` sends no body (500 before, 400 now). Owner, 10 December: small safe fixes ship before the freeze with the daily deploy. |
| R20 | 10 Dec, writing the concepts (decision 14) | **Inconsistencies documented as known limitations:** the single host counts the module rate limits per IP before authentication and the services per user, and a service's 429 has no `Retry-After` (#567, shown by `UnauthenticatedOperationTests`); `SS503` answers 422 or 409, and gateway proxy failures carry no code (#568); three paged orders can tie (#569); no `Idempotency-Key` (#566, `future`). | #567 and #569 **fixed** before the freeze (decision 16): one `Retry-After` handler for every host (`RateLimitRejection`), the limiter after authentication in the BFF hosts (`RateLimitPartitionTests`, `ServiceStartTests`), and an id as the last sort key (`MaintenanceFeatureTests`, `StockApiTests`, `OwnDatabaseLifecycleTests`). #566 and #568 stay known limitations with client guidance. |
| R21 | 11 Dec, the Lighthouse baseline (4a) | **MudBlazor's stylesheet and script were served uncompressed** on production (638 KiB and 75 KiB, render-blocking): the static-assets manifest gives a package's fingerprinted routes no Brotli or gzip variant, while its plain routes have them. | Fixed in #591: both hosts reference MudBlazor by its plain route (43 KiB Brotli, revalidated by ETag); `tools/static-assets-check.sh` in the gateway's smoke test fails on any uncompressed stylesheet or script. |
| R22 | 11 Dec, #581's CI (48680420460) | **HybridCache may run the factory without the caller's `ExecutionContext`**, so the KPI read lost the request's user and `mart.kpi_dashboard()` refused it (500). | Fixed in #581: `ReadCache` runs the load in the caller's context; `ReadCacheTests.The_load_runs_in_the_callers_execution_context` fails without it. |
| R23 | 11 Dec, #581's measurement (48686493509: 0 hits) | **HybridCache takes its clock from DI**: under the test host's frozen `FakeTimeProvider`, an entry created after a tag or wildcard removal counts as removed, so nothing ever hit. Production runs on the system clock. | The measurement runs on the system clock and requires every second-loop request to be a hit (48689310663: 15 of 15); a unit test documents the frozen-clock behaviour. |
| R24 | 11 Dec, #590's E2E (48691731005) | **A non-published build fetches every assembly's `.pdb` at start**, lazy areas included, which looked like the areas loading eagerly; their `.wasm` files were not fetched (reproduced locally). Production publishes no `.pdb`. | `CodeSplittingTest` counts the `.wasm` files (#590). |
| R25 | 11 Dec, main's CI on f5407a8 (48696000386) | **Main turned red on `ReadCacheRedisTests`**: HybridCache writes L2 after it answers, so another host could read before the entry reached Redis (passed in the PR runs). | Fixed in #596: the test waits for the entry in Redis before each read from another host; assertions unchanged. |
| R26 | 11 Dec, 01:05 UTC, the Grafana check | **"Active series" has been firing since 00:27 UTC**: the instance's active series peaked at 8,939 in 30 hours (threshold 8,000 of the free tier's 10,000). The 11 rules are otherwise normal and healthy. The read cache adds a few dozen series once deployed. | **Fixed in #599** (owner's request of 11 Dec, item 2): the 30-minute peak was in fact **12,353** (10 Dec ~20:30 UTC). Most series came from instruments no panel or rule reads (Blazor component metrics on the prerendering gateway 3,078, HTTP client and DNS histograms 3,750, Kestrel connection duration 1,380, authentication, routing, runtime). Only what a dashboard or rule reads is exported now (`MetricSelection`, ADR 0018 §5): request duration with 10 buckets and 5 attributes, active requests, Kestrel active connections, the SmartSpare meters; health probes are left out of the request metrics. `TelemetryContractTests` proves every panel and all 11 rules keep their data. Projected peak about 4,500 including Grafana's derived `asserts:*`/`traces_spanmetrics_*` series; measured after the deploy on #599. |
| R27 | 11 Dec, the CI run of #601 | **The seasonal showcase does not hold at 2,000 SKUs**: `db/demo/showcase_season.sql` gave 0 on today's date in the full-size job, while `DemoStoryTests` (200 SKUs) passes; UC01 holds at both sizes. | **Investigated (owner's option c, read only):** at 2,000 SKUs the gate promotes no demand class (every class improves less than 10 % on the best benchmark: −3.3 %, 2.8 %, 2.3 %, 0.6 %), so no series is served by the model and the claim, which counts model-served series, finds none: the same verdict as on E1, Car Parts and 20,000 SKUs. At 200 SKUs one class of about ten Erratic series passed by chance (21 % today, 7.6 % on 16 February, which failed). Separately, on 3 January no CP-4821 proposal: Panevėžys' series chose a 3-week moving average over three weeks without demand, forecast 0, and 6 on hand covered the safety floor of 4. **Resolved by the owner's decisions 28–31:** the claim is withdrawn and replaced; Panevėžys holds 3. |
| R28 | 12 Dec, `demo-rebuild.yml` 48965859786 | **A transient error of Azure's management API failed a job that succeeded.** 20 s after starting `forecasting-forecast-run`, one `az containerapp job execution show` got 503 Service Unavailable, and the poll in `run-job.yml` stops at the first failed call (`set -e`), so the rebuild stopped before the demo decisions and the walk. Loki showed the execution (`kpqnets`) finished: run 1, 7,170 series, 2,102 transfers, 3,016 purchases. The chain was finished by hand: `run-job.yml` demo-decisions 48967748123, `demo-walk.yml` 48968012238 green (CP-4821 KLP→PNV, recommendation 5089). `tools/run-migration-job.sh` (the deploys' migrations and `demand-copies.yml`) had the same poll. | #619: both polls try a failed status read again and fail only after five failed reads in a row, on a final status or at their time limit; the start is never repeated. Checked with a stub `az` (two failed reads then Succeeded: exit 0; five failed reads: exit 1; a failed read then Failed: exit 1). |
| R29 | 12 Dec, `ui-screenshots.yml` 49011429847 | **The spanned Duo screenshots were taken without the hinge.** After the deploy of #620 every spanned shot showed one 1114 px screen (the drawer at 240 px, the content across the 540–574 px hinge) while the manifest recorded the hinge. Production serves the rules and `AdaptiveUiTest` (which measures the page, not a picture) passed. The first fix (#623: check for two segments before the shot) showed the page saw the hinge until the capture: run 49014119333 passed the check and still took one-screen shots. The cause is `page.screenshot()`, which sets Playwright's own device metrics again and so drops the display feature just before capturing (reproduced locally: two segments before, one after, a `change` event on the media query). | #622: the hinge shots are captured through the DevTools session that holds the override (`Page.captureScreenshot`, the same physical resolution), and the page must see two segments before and after the capture or the shot fails. The spanned shots and the PDF change only from a run where every spanned shot passed that check. |
| R30 | 20 Dec, main's CI on 723d944 (50621125691), the date check | **The demo's trained weeks still changed with the weekday.** On Sunday 20 December the check of R10 compared +1 day (Monday 21) with +7 days (Sunday 27), both in week 2026-52, and the complete weeks differed. T001 flagged exceptional demand from mean and sigma over every demand line of the 24 months before *now*: on a later day of the week those statistics took in more of the current week's live sales, a window start moved across a weekly history row, and the service history's kits moved with the exact date, so a different line was flagged and left a complete week. 2 and 3 January, one day apart, never showed it. | T001 flags outliers of the imported ERP history only, before go-live, over the 24 months before this week's Monday (the rule of `find_exceptional_demand_candidates`); `tools/demo_dates.sh` now prints the lines that differ. Fixed in #635, the PR that was open when main turned red (red main: one PR). |
| R31 | 20 Dec, main's nightly CI (50696926877), the demo story at 2,000 SKUs | **The UC01 transfer came from Kaunas instead of Klaipėda.** **Trigger:** the +0d case loaded T001 at about 23:55 UTC on Sunday 20 December and its pipeline ran past midnight, so the data belonged to one ISO week and the forecast to the next. The same night replayed on the old T001 gives the same single proposal, 1 unit from Kaunas; the same T001 loaded and forecast at 10:00 on 21 or 22 December gives 10 units from Klaipėda. **Cause:** two thin margins in T001's stock levels met. Panevėžys holds 3 against a planner's safety stock of 4; when its series chooses a method that forecasts zero (the 3-week moving average after weeks without demand) it is short by only 1, otherwise by about 10. Kaunas holds 3 and its safety stock was computed (1.74), so it had 1 to spare on many dates. The engine rightly takes the cheapest donor that covers the whole shortage, and Kaunas (110 km) is nearer than Klaipėda (210 km). Klaipėda gave only while the shortage was larger than Kaunas' spare unit. | **T001, stock levels only (disclosed as decision 31 was):** the safety stock of CP-4821 at the five hubs outside the story is 3, "set by planner", equal to their stock and maximum. Their surplus, stock - (demand + safety), can then never be above zero, whatever the forecast, and Klaipėda is the only possible donor at 2,000 SKUs. No demand series, training input, model, gate, E1 or pre-registered element changes. **Proof, one CI job per date on a throwaway branch (the workflow is not merged):** every date from 23 December to 10 January and one in each later week to 16 February, at 2,000 and 200 SKUs ([51041167095](https://github.com/sgorgun/SmartSpare/actions/runs/51041167095)); every Sunday from 27 December to 14 February loaded at 23:54 and at 23:58:30 with the pipeline running into Monday, at 2,000 SKUs ([51045757275](https://github.com/sgorgun/SmartSpare/actions/runs/51045757275)); the failing night of 20 December before and after the fix ([51051451464](https://github.com/sgorgun/SmartSpare/actions/runs/51051451464)). Klaipėda gives on every one at 2,000 SKUs. Jobs dated 20–22 December are red there only because the story tests' `FakeTimeProvider` refuses a clock behind the real time; 22 December is covered by the +0d case of the PR's CI. At 200 SKUs the donor is Šiauliai (1 unit) from 28 December to 3 January, as decision 33 accepts. The first two attempts at the fixed night (in 51045757275) stopped 13 seconds into the pipeline, before any forecast; the same code passed the pipeline in the repeat, and the script's filter had hidden the error, so that stop is unexplained. The nightly check is unchanged. |
| R32 | 22 Dec, the nightly CI (50953539544) | **A new high advisory in a transitive package turned main red.** YamlDotNet 18.1.0 ([GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h), uncontrolled recursion, fixed in 18.1.2) failed `tools/check.sh vulnerabilities` in "Build and test". The step stops the job before the unit tests, so "Coverage report" failed too, with no unit results to read; it was not a coverage drop. Only `SmartSpare.AppHost` resolves the package, through `Aspire.Hosting`: it is local development only, and no runtime image contains it. | Aspire 17.0.2, the newest release, still asks for 18.1.0, so YamlDotNet 18.1.2 is pinned in `Directory.Packages.props` and the AppHost alone turns transitive pinning on. No lock file changes. Drop both when Aspire requires 18.1.2 or later. |
| R33 | 27 Dec, the firing alert (#668) | **"Weekly forecast run missing" fired although the runs succeeded.** The rule took `max(last_over_time(…[8d]))` over the ages of every service version. The version `b859666a` stopped reporting on 20 December at an age of 725,438 s (8.4 days), over the threshold of 691,200 s, and kept the maximum there after the succeeded run of 28 December. | The rule counts from the newest success any series reported: sample time minus age, the maximum over 8 days, subtracted from now. On production on 28 December at 15:44 UTC the old expression gives 725,438 s and the new one 38,186 s (10.6 h). The dashboard's two age panels use the same form. Threshold and no-data state unchanged; live after the owner's Terraform apply. |

## 7. Owner's decisions (9 December 2026)

The owner's answers to the night report and the handoff of section 0.

1. **Confirmed:** every overnight decision: R7 fixed at once, the triggers ordered after the archive checks, #515 rebuilt as
   #521, the 9e/9e2 split, #58 to `future`, the coverage gate at 77 % now, and `tools/restore-drill.sh`. This plan is
   accepted.
2. **Dependabot:** #523 is not merged before the defence; it is closed with the reason. Version updates are paused until
   16 February 2027 (`open-pull-requests-limit: 0` for `nuget` and `github-actions` in `.github/dependabot.yml`). #532
   restores them. Security updates are separate and keep coming.
3. **R10 (#528) first,** before any other code change: find the cause, never weaken the assertion, no retries. Done in
   #531 (section 6).
4. **O7:** the owner deploys the broker metrics job. Afterwards, check that "Dead letters" and "Queued messages" get data,
   and update SCHEDULES.md and the README's cloud table. Done 9 December; the owner approved that I run the deploy
   (R9 row; run ids in #533).
5. **O1:** the owner applies the Grafana Terraform. Afterwards, verify that 11 of 11 rules are live and healthy, and record
   it here. Done 9 December: 11 of 11 live and healthy (R8 row).
6. **Then stage 10:** the items that need nothing from the owner, in the cut order of section 4; never the cron jobs.
7. **Deploys:** until the owner sets `DEPLOY_ON_PUSH=false` (10 December), merge and move on, and check the previous
   commit's deploys before the next merge. From then on, one `daily-deploy.yml` run at about 20:00 Vilnius after `main`'s CI
   is green. The release deploy at the end of a stage stays mandatory. Expert-review findings take priority over
   everything.
8. **#16 (O5):** `v0.10.0` if it stays in the cut order, otherwise `future` with the reason. It went to `future`
   (section 4).
9. **#310, the production half of the restore drill:** prepare (not run) a one-command point-in-time restore drill to a
   temporary server, verified and deleted in the same run, with its expected cost and duration. Running it costs money, so
   it is the owner's to approve (O8). **Prepared:** `tools/restore-drill-azure.sh`, documented in BACKUP_RESTORE.md; not
   run.

**Decisions of the evening of 9 December 2026:**

10. **O9:** I rebuild the demo on production (`run-job.yml`: `demo-refresh`, `inventory-demand-publish`,
    `forecasting-train`, `forecasting-forecast-run`, `demo-decisions`, each after the previous succeeded), then
    `demo-walk.yml` must be green; the run ids go under R13.
11. **The weekly forecast run pauses for the review window:** no run on 14 and 21 December, resumed after 23 December.
    `forecast-run-schedule.yml` sets the job to run once on 28 December (undone with one command, `action=resume`);
    "Weekly forecast run missing" is silenced until 24 December 00:00 UTC. Recorded in SCHEDULES.md, the demo script and
    the teardown steps of infra/README.
12. **#545:** built if the hub and part filters fit in half a day with tests and docs, deployed with the daily deploy of
    10 December; otherwise to `future`, with the demo script opening the card by a direct link.
13. **Evidence gaps:** the README's first cold-start table and the load-test figures get their run ids, or a new
    measurement. O2, O6 and O8 stay the owner's.

**Decisions of 10 December 2026 (evening), the expert review of the API documentation:**

14. **The API documentation review** (rubric: the API requirements of the diploma; remarks (a) one long file, (b) no
    version-controlled specification, (c) pagination only as parameters, idempotency and API-wide rate limits not
    documented; the owner's own check adds a Getting Started guide, an integration tutorial, examples per endpoint and a
    written versioning strategy). **Documentation and CI only; no new API behaviour before the freeze.** Three pull
    requests: (1) the `docs/api/` structure, the committed OpenAPI files with the drift check and the Redocly lint;
    (2) examples and guides; (3) the concepts. A missing capability (for example an `Idempotency-Key`) is written up under
    "Known limitations" with a `future` issue, not built.
15. **No merge between 19:30 and 21:00 Vilnius** while another session runs the daily deploy, until the owner says it is
    done; branches and pull requests may be prepared.
16. **The rubric's remaining maximum items (owner, 10 December, evening),** after the concepts and #570, docs and tooling
    first: a one-command mock server from the committed files with a CI job that checks recorded examples against it (or
    the reason it cannot run); the existing contract tests documented as such, with what Pact-style tests would add (no
    Pact now); the production demo documented as the sandbox, without secrets. Then small fixes with tests and docs,
    shipped with the daily deploy: a stable id tiebreaker on the three paged lists (#569); `Retry-After` on every 429 of
    the services and one partition key in both topologies if that is configuration only (#567). #566 and #568 stay known
    limitations with their issues. The rubric table below records the final state.

**Decisions of 11 December 2026 (night), the expert reviews of the Backend (9/10) and Frontend (8/10) criteria:**

17. **The daily deploy's own schedule** (#576): cron at 17:43 UTC, off the hour; it deploys only when main's latest
    post-merge CI is green and the watchdog is green or explained, otherwise it skips with a clear summary; manual dispatch
    stays; documented in DEPLOYMENT.md and SCHEDULES.md and checked by the watchdog (50 h).
18. **Backend review, remark 1: the leftover `/ping` endpoints** (#55, moved to v0.10.0): removed from all six modules with
    their queries and handlers; nothing used them (probes, `/warmup` and the gateway's wake-up call `/health/ready`;
    `tools/smoke-test.sh`, `demo-walk.sh`, KEDA and the Blazor client never call them). The tests that used them as an
    authenticated target call a real endpoint of each module (`SmokeTests`: 401 without a session and 403 without the
    permission for one endpoint per module; `InternalTokenTests`: 200 with the permission). CHANGELOG "Removed" and
    "Breaking changes"; the OpenAPI documents never listed them, so `docs/api/schemas` is unchanged.
19. **Backend review, remark 2: show the deployed system** (#579): README starts with "Live system" (the public URL; the
    sign-in page, `/bff/version`, `/scalar` and an OpenAPI document open without signing in; demo accounts are sent to
    reviewers privately; the deployed version) and "CI/CD at a glance" (build, tests, gates, image, deploy with Key Vault
    secrets, smoke tests, the latest green deploy runs, the screenshots). Every production link checked on 11 December,
    00:15 UTC: 200.
20. **Backend review, remark 3: caching** (#58, ADR 0036; owner: in memory in production, Redis only locally).
    HybridCache in every host (`ReadCache`): L1 in memory, Redis as L2 when `ConnectionStrings:redis` is set (the AppHost's
    Redis container in both local topologies). Cached: catalogue lookups (tag removed by every write through the
    mechanism, 2 min bound otherwise), reference lists (1 h), the KPI figures (30 s: no event reaches Reporting), model
    series choices (tag removed by the part and warehouse copy consumers: invalidation through the integration events,
    10 min bound); the BFF's role map stays as it was (30 s, ADR 0026) and now reports hits and misses. 304 on
    `If-None-Match` for every versioned record read; the static assets' `Cache-Control` checked on production. Metrics
    `smartspare.cache.requests` / `smartspare.cache.invalidations` and a "Read cache" row on the overview dashboard
    (**owner applies the Grafana Terraform**). Measurement: `CacheLatencyMeasurementTests` in the PR's CI run (artifact
    `integration-test-results-*`, `cache-latency.md`): CI run 48689310663, KPI dashboard 26.1 → 0.9 ms median, lookups
    and reference lists 1.3–1.6 → 0.6–0.7 ms, 15 of 15 hits counted.
21. **Frontend review (Direction 3 and the theme), items 4a–4h** (#582–#588). 4a, the baseline on production's sign-in
    page (Lighthouse 12, three runs each): desktop 72, mobile 40; 4,013 KiB Brotli at start (FRONTEND.md 9.2). The
    signed-in pages were not measured: the demo passwords are the owner's. **Finding R21:** MudBlazor's fingerprinted
    stylesheet and script are served uncompressed (638 KiB and 75 KiB; the static-assets manifest gives their
    fingerprinted routes no Brotli or gzip variant, unlike the app's own files), render-blocking (#584). 4b, code
    splitting: seven area libraries loaded on their first route and `SmartSpare.Web.Shared` at start (ADR 0037), 3,843
    KiB at start. 4c, bundle size (#584): R21 fixed (MudBlazor by its plain, compressed path; `tools/static-assets-check.sh`
    in the gateway's smoke test); `InvariantGlobalization` verified impossible (en-US `d`/`g` formats); the ICU shard
    deferred to #589 (needs a start script under the CSP); trimming stays partial (FRONTEND.md 9.4). **Decided overnight,
    confirmed by the owner on 11 December (decision 26):** MudBlazor's two files are revalidated by ETag instead of cached as immutable
    (alternative: keep `@Assets` and accept 638 KiB uncompressed; or serve MudBlazor from our own fingerprinted copy).
    4d, rendering (#585): `RecommendationCard` with `ShouldRender` and `@key` (one explanation among 100 cards: 100 cards
    in 2.8 s before, 1 card in 0.33 s after, bUnit), `<Virtualize>` on a model's series choices (106 of 200 rows), the
    drivers and the KPI cards' text memoized (FRONTEND.md 9.5). 4e, the Web Worker (#586): the CSV import's structure
    check in C# with `[JSExport]`, run in a module worker on the app's own runtime (the .NET 10 DotNetOnWebWorkers
    pattern), with a fallback to the page; 50,002 rows in 416 ms with the UI thread free (ADR 0037). 4f, the theme
    (#587): a dark palette with AA contrast on 23 checked pairs, a toggle in the app bar, the system's preference as the
    default, the choice in localStorage (FRONTEND.md 10). 4g: `tools/lighthouse.sh` and `lighthouse.yml` (manual, read
    only) repeat the baseline's method on production after the daily deploy (FRONTEND.md 9.7).
22. **Item 5, the meeting tables:** [REVIEW_TABLES.md](../thesis/REVIEW_TABLES.md) (every backend rubric item, minimum,
    maximum and deductions, with where it is met; Direction 3 and the theme with the measured numbers) and
    [CODE_DESIGN.md](../architecture/CODE_DESIGN.md) for the SOLID row, which the matrix still marked as a gap (#62).

**Decisions of 11 December 2026 (morning), the owner's review of the night:**

23. **Deploy now, not at 17:43 UTC:** first the exact rollback command to `2c60b08` in DEPLOYMENT.md (#598), then
    `daily-deploy.yml` by hand at main's latest green commit under its usual gate; nothing merged while it runs. Afterwards
    the smoke tests, `/bff/version`, `demo-walk.yml`, the cache metrics in Grafana and `lighthouse.yml` (#582). A failed
    demo walk or smoke test without a clear cause within 30 minutes means a rollback to `2c60b08`. The 17:43 UTC run then
    finds nothing new, as expected.
24. **R26, active series, before tonight's peak** (#599, #600): cut to about 6,000 or less with every dashboard panel and
    all 11 rules still fed, proved; the count before and after recorded. It ships by hand once main is green when the
    count is close to the threshold, otherwise with the 17:43 UTC deploy.
25. **#558: yes.** The seasonal showcase must hold on 3 January and 16 February 2027 (pre-defence and defence). The
    demo-dates job runs the pipeline, the decisions, UC01 and the claim on today and both dates at 200 SKUs, the size
    `DemoStoryTests` claims it, with the .NET clock moved by libfaketime like the database's (`PIPELINE_DATES`).
    **Found on the way (R27, #602):** at 2,000 SKUs, the size production loads, the claim gave 0 even today, and on
    3 January no CP-4821 transfer was proposed; the pipeline is pre-registered, so the owner decided (28–31).
26. **Confirmed:** MudBlazor by its plain path, compressed and revalidated by ETag (decision 21, R21).
27. **The 05:17 UTC demo walk of 11 December did not start:** recorded with the other dropped schedules
    ([SCHEDULES.md](../operations/SCHEDULES.md)); the documented manual run replaced it (48721850470, green).

**Decisions of 11 December 2026 (evening), #558 after the read-only investigation (R27):**

28. **A, the production demo's claim:** the full pipeline runs, the model is trained and scored on every run, and the
    gate, fixed in advance, decides what is served; on this data it promotes no class, the verdict of E1, Car Parts and
    20,000 SKUs. The claim "series served by the model rise into their season" is **withdrawn**, not loosened: it held
    only where a class of about ten series crossed the gate by chance.
29. **B, where the seasonal showcase is shown:** the Models screen (the gate table) and "Try a series" on a showcase part,
    whose model forecast appears beside the served one labelled "not promoted by the gate — for comparison". Verified
    before it is claimed: the comparison forecast rises into the season on today, 3 January and 16 February 2027, at 200
    and 2,000 SKUs (the CI run of this PR). The check's first wording, at least 1.5 times higher in season for one series,
    failed on the key dates at 2,000 SKUs and is withdrawn; decision 32 replaced it.
30. **`DemoStoryTests`:** the showcase test is replaced by B's check
    (now `Try_a_series_shows_the_model_higher_in_season_for_most_showcase_series_labelled_by_the_gate`, decision 32) and by a check that
    the gate's verdict is reported as its rule decides and that only a promoted class serves the model
    (`The_gate_verdict_is_reported_as_its_rule_decides_and_only_a_promoted_class_serves_the_model`), which holds whatever
    the verdict. The reason: the old claim is withdrawn (28), so `main` no longer depends on the date. The same tests run
    on the key dates at both sizes (`tools/demo_dates.sh`, `STORY=1`, `DemoDatabaseFixture`'s external mode).
31. **C, CP-4821 on 3 January:** T001 sets Panevėžys' CP-4821 stock to 3 instead of 6, below its safety stock of 4, so it
    is short whatever method its series chooses. Stock only: no series, no training input and no gate figure changes; E1
    is unchanged. Proved by the UC01 test on today, 3 January and 16 February at 200 and 2,000 SKUs, as decision 33 words
    it. Disclosed in
    [DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md) and the ML report's demo-data section; DEMO_SCRIPT.md follows.
    Production is rebuilt with `demo-rebuild.yml` after the daily deploy that carries it.

**Decisions of 12 December 2026, #558 after the key-date run of #612 (48864099329):**

32. **B's rule, worded as observed.** At 2,000 SKUs on 3 January and 16 February 2027 the comparison forecast was higher in
    season than out of season for 17 of the 18 showcase series tried (8 of 9 and 9 of 9), but at most 1.42 and 1.26 times
    higher, so the first wording (at least 1.5 times for one series) failed and is **withdrawn**; it stays in the history of
    #612. No new multiplier is chosen after seeing the data. The rule is now: **for at least two thirds of the showcase
    series tried (6 of 9), the model's comparison forecast averages higher over the horizon's weeks inside the part's season
    than over those outside it.** It was chosen after observation and is **descriptive, not a hypothesis test**; the same
    words are in the test, [ML_REPORT.md](../ml/ML_REPORT.md) and [DEMO_SCRIPT.md](../demo/DEMO_SCRIPT.md).
33. **C at 200 SKUs.** With Panevėžys at 3, on 3 January 2027 at 200 SKUs it is short by one unit, and Šiauliai, nearer
    and with one unit over its need, is the donor the engine picks. Below the production size the UC01 test therefore
    accepts a transfer to Panevėžys from any hub with a surplus; at 2,000 SKUs, the size production loads, it requires
    Klaipėda on every date. No further stock change.

**Decisions of 27 December 2026, the new dates of the pre-defence and the defence:**

34. **Dates:** the pre-defence is on Saturday 9 January 2027, the defence on one day between 1 and 6 February 2027. They
    replace 3 January and 16 February wherever a plan or a check still used them; earlier decisions keep the dates they
    were made for. The always-on windows are 8–9 January and 1–6 February (ADR 0009 amendment 7), and the date checks use
    9 January and 1 and 6 February.
35. **Forecast run:** the run of 28 December goes ahead. If it succeeds, the weekly schedule is resumed, so that the next
    run is on 4 January.
36. **Demo rebuild:** none before the pre-defence. For the defence it is planned on Monday 25 January, after that morning's
    forecast run, which leaves a week to check the figures, the script and the pictures. It needs the owner's separate
    approval.
37. **Proof for the new dates:** run 52108288250 of 27 December 2026 (one job per date and size, from a throwaway branch,
    never merged) loaded the demo on 9 and 25 January and on each day from 1 to 6 February 2027, at 200 and 2,000 SKUs, and
    ran the pipeline, the decisions and the demo story's tests: all 16 jobs passed. At 2,000 SKUs the CP-4821 card moves
    10 units from Klaipėda to Panevėžys on 9 January and 9 units on the other seven dates. This proves a demo loaded on
    those dates. The production demo of 25 December, which the pre-defence uses, is checked by the daily demo walk.
38. **No forecast run on 1 February 2027,** the first possible day of the defence; the next one is on 8 February.
    `forecast-run-schedule.yml` (`action=pause`) is applied after the run of 25 January, `action=resume` after the run of
    8 February.
39. **No training on 31 January either;** the next one is on 7 February. The workflow sets only the forecast run's
    schedule, so the change for the training job is proposed to the owner first.
40. **The services stay as they are:** in the windows only the gateway and Identity are always on. The demo script has a
    step to open every section about 15 minutes before the talk.
41. **The defence window is narrowed** to the day of the defence and the day before it, once the owner confirms the day.

**The API documentation against the rubric** (decision 14; `API_Requrements.pdf`), final state after #564, #565, #571, #572, #573 and the fixes of #567 and #569 (10 December 2026):

| Rubric item | Where it is met |
|---|---|
| Min 1: a structured documentation set | [docs/api](../api/README.md): entry page with contents and "how to read", `reference/` per document, `guides/`, `examples/`, `schemas/`, `concepts/` |
| Min 2: a validated, version-controlled specification | `docs/api/schemas/*.json` (OpenAPI 3.1), drift check `ApiSpecificationFileTests`, Redocly lint at zero problems |
| Min 3: examples per endpoint (requests, responses, statuses, errors, data models; typical and edge cases) | `docs/api/examples` and the spec files' named examples, recorded from the tests for every operation; field descriptions in the schemas |
| Min 4: getting started and an integration tutorial | `guides/getting-started.md`, `guides/integration-tutorial.md` (run by `IntegrationTutorialTests`) |
| Min 5: architecture overview (context, request flow, modules) | `concepts/architecture-overview.md` |
| Min 6: a developer-accessible format | the Markdown repository, Scalar at `/scalar`, static Redoc pages (CI artifact `api-reference`) |
| Min 7: documentation strategy and known gaps | `concepts/documentation-strategy.md`, linked from the thesis evidence index |
| Min 8: consistent formatting and folder structure | `/reference`, `/guides`, `/examples`, `/schemas`, `/concepts`; the conventions in the strategy page |
| Max 1: a comprehensive system | concepts, best practices, tutorials, onboarding (getting started), release notes (CHANGELOG, releases), versioning |
| Max 2: advanced topics | `concepts/`: request flows, pagination (an id ends every paged order, #569), rate limits (`Retry-After` on every 429, per-user partitions in both topologies, #567), authentication and authorization, errors, idempotency, versioning |
| Max 3: diagrams and cross-service contracts | sequence diagrams (sign-in, gateway, forecast run, transfer, purchase order, request life), the component diagram and dependency map linked, `concepts/asynchronous-operations.md`, `concepts/contract-tests.md` |
| Max 4: quality tooling | Redocly lint, schema validation of every example, recorded (generated) examples, drift checks; a Prism mock server from the committed files (`tools/api-mock.sh`, `guides/mock-server.md`) checked in CI against 20 recorded examples; the existing contract tests documented (`concepts/contract-tests.md`); the production demo as the sandbox (`guides/sandbox.md`). Known gaps: no Pact consumer-driven tests; no `Idempotency-Key` (#566); SS503 answers 422 or 409 by origin (#568) |
