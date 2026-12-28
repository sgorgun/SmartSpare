# Scheduled work: what runs when, how a missed run is noticed, and the manual fallback

For operators. SmartSpare has two kinds of scheduled work:

- **GitHub Actions workflows** with a `schedule` trigger: the nightly CI, the always-on setting, the warm-up and a few
  maintenance runs.
- **Container Apps cron jobs** in Azure: the production jobs (#85). They run on Azure's scheduler, not GitHub's.

**Why this page exists (STAGE_8_PLAN 12.1 F36).** GitHub documents that schedule events can be delayed or dropped when
Actions is under load, most often at the start of an hour. Between 6 and 8 December 2026 the scheduled runs started 5 to
12 hours late, and some never started:
- the nightly CI of 7 December ran 9 hours late;
- after 7 December 18:03 UTC no scheduled run started at all, so the 8 December always-on run never ran;
- the demo walk of 11 December 05:17 UTC never started; the manual run of the morning check replaced it (48721850470,
  green; STAGE_10_PLAN decision 27).
- the daily deploy's first scheduled run (17:43 UTC, #576) did not start on 11 December; a scheduled run (48955006061)
  started at **08:57 UTC on 12 December** instead, most likely GitHub's late delivery of 11 December's event. Its gate
  held (main's CI 48908801066 and the watchdog 48951212431 green), so it deployed `450b3ed2` correctly, only 15 hours late
  and in the morning. On 12 December the 17:43 UTC run did not start either: by 18:31 UTC no scheduled run existed, and
  the watchdog's 18:11 run was missing too. The daily deploy was dispatched by hand at 18:31 UTC (run 49010513683); its
  gate held (main's CI 48971289162 and the watchdog 49003041277 green), it deployed `b859666a` to the gateway, the six
  services and the migrations, and the demo walk after it (49011295463) was green. A late delivery of the scheduled event
  is harmless: its gate holds and `tools/deploy_changed.py` finds nothing changed since the last successful deploy.

Nothing fails when a run never starts, so the measures below make a dropped run harmless and a missed one visible.

## The schedules (UTC)

All GitHub crons are at odd minutes, off the top of the hour, and outside 00:00–08:00 UTC where the work allows.

| Workflow | When | Repeated? | Watchdog limit |
|---|---|---|---|
| CI (nightly full suite with the hyperparameter search) | 20:41 daily | no (66 minutes; a manual run replaces it) | 54 h |
| Always on (`always-on.yml`) | 00:17, 02:43, 05:23, 09:37, 14:13, 19:47 | yes: the first success of a UTC day applies the setting, the rest see it and do nothing | 12 h |
| Warm-up (`warm-up.yml`) | 08:53 and 16:17 daily | yes (`/warmup` is idempotent) | 30 h |
| Vulnerable packages | 09:23 Mondays and Thursdays | yes | 200 h |
| Registry cleanup | 10:41 Sundays and Wednesdays | yes (what is kept is decided afresh) | 340 h |
| Demo walk (`demo-walk.yml`), the morning check | 05:17 daily (07:17 in Vilnius) | yes (it reads only) | 30 h |
| Daily deploy (`daily-deploy.yml`), since 11 December 2026 (#576) | 17:43 daily (19:43 in Vilnius) | yes: its gate deploys only on main's green post-merge CI and a green or explained watchdog, and only the services changed since their last deployment ([DEPLOYMENT.md](DEPLOYMENT.md)) | 50 h (a gated skip counts as a run) |
| Database schedule (stop) | 20:47 and 23:13 daily, only once `DB_SCHEDULE_ENABLED` is `true` | yes (stopping a stopped server does nothing) | 54 h, once enabled |
| Schedule watchdog | after every CI, Always on and Warm-up run on `main`; also 10:29 and 18:11 | — | — |

Registry cleanup's limit is longer because it only controls cost: a week without it is acceptable.

**Always on has fixed times near midnight on purpose.** Its windows are whole UTC days (`infra/always-on-windows.txt`), so
the setting must change soon after 00:00. The repeats through the day make sure one of them applies it even if the first
events are dropped. A manual `on` or `off` still holds until the next day: the later repeats of the same day see that a
scheduled run already succeeded and leave the apps alone.

**Database schedule is skipped by design.** The scheduled stop acts only when the repository variable
`DB_SCHEDULE_ENABLED` is `true`. It is not set, so every scheduled run shows as "skipped" and the database server runs all
the time. Enabling it is the owner's decision (cost and availability), not a fault.

**The owner's decision (8 December 2026): `DB_SCHEDULE_ENABLED` stays unset.** The database must stay up through the
10–23 December window: the production cron jobs below and the watchdog depend on it. After 23 December the resource group
is torn down anyway, so a nightly stop would save little and risk the demo (STAGE_9_PLAN 7.1).

The production cron jobs (`infra/modules/apps.bicep`, `scheduledJobs`; Azure's scheduler):

| Job | When | Watchdog limit |
|---|---|---|
| `inventory-reservation-expiry` | every 15 minutes | 1 h |
| `inventory-demand-publish` | every 15 minutes (minute 5) | 1 h |
| `outbox-retention-<service>` (identity, inventory, fleet, procurement, forecasting) | daily 03:30–03:34 | 50 h |
| `procurement-lead-time-publish` | daily 02:45 | — |
| `reporting-audit-purge` | daily 04:00 | — |
| `forecasting-train` | Sundays 03:00 | the gauge "time since the last succeeded training" on the dashboard SmartSpare forecasting |
| `forecasting-forecast-run` | Mondays 05:00; **paused for the review window** (owner, 9 December 2026): no run on 14 and 21 December, set to run once on Monday 28 December by `forecast-run-schedule.yml` (`action=pause`) | Grafana alerts "Forecast run failed" and "Weekly forecast run missing" (silenced until 24 December 00:00 UTC) |
| `broker-metrics` | every 15 minutes (deployed 9 December, STAGE_10_PLAN R9) | 1 h; its gauges feed the "Dead letters" and "Queued messages" alerts |

### The review-window pause of the forecast run

Every forecast run supersedes the open recommendations, so a run on 14 or 21 December would change the demo the reviewers
walk ([DEMO_SCRIPT.md](../demo/DEMO_SCRIPT.md)) under them. `forecast-run-schedule.yml` (manual) sets the job's schedule:

- `action=pause`: once, Monday 28 December 05:00 UTC, the first Monday after the window, so a forgotten resume costs one
  week, not the rest of the year;
- `action=resume`: every Monday 05:00 UTC again, the schedule of `infra/modules/apps.bicep`.

An infrastructure deploy applies Bicep's weekly schedule again: run the pause again after one. The weekly training
(Sundays) keeps running; it changes the model versions, not the recommendations. "Weekly forecast run missing" is
silenced in Grafana Cloud until 24 December 00:00 UTC. Silence `7b9e3f92-746d-4735-937e-ab8096bd7d6b`, matchers
`alertname="Weekly forecast run missing"` and `__alert_rule_uid__="ss-forecast-run-missing"`, created 9 December, from 20:00 UTC. **After 23 December:** run `action=resume`, then the forecast run
once by hand (`run-job.yml`, `forecasting-forecast-run`), so the alert does not fire between the end of the silence and
the next Monday.

### The run of 28 December 2026

Run 2 started at 05:01 UTC and succeeded: 7,182 series, 1,217 transfers and 2,317 purchases proposed, and 696 open proposals
of earlier runs expired. The accepted CP-4821 card did not change (9 units from Klaipėda to Panevėžys, saves EUR 340), and no
CP-4821 card is open. KPI-03 went from 1.21 to 2.26 minutes, because it is the computing time of the newest run and so changes
with every run; KPI-01, KPI-02, KPI-04 and KPI-05 stayed the same. The demo walk of 14:12 UTC passed (52312526470).

### The pause before the defence

No forecast run on Monday 1 February 2027, the first possible day of the defence (owner, 27 December 2026; STAGE_10_PLAN
decision 38). After the run of 25 January, `action=pause` sets the job to run once, on Monday 8 February 05:00 UTC; it no
longer sets 28 December. After the run of 8 February, `action=resume` brings back every Monday. The pause names one date, so
without the resume no later run starts.

## The watchdog

`schedule-watchdog.yml` runs `tools/schedule-watchdog.sh`. For each workflow and job in the tables, it finds the newest
successful run and fails if that run is older than its limit. Any event counts, so a manual fallback run satisfies the
check. It also fails while **main's latest finished CI run** (any event; cancelled runs skipped) is not green, so a red
`main` notifies as soon as its CI finishes (STAGE_10_PLAN R15: on 10 December main stayed red for hours because the
watchdog only asked whether the nightly CI had run).

- **What starts it:** every CI, Always on and Warm-up run that finishes on `main`, through `workflow_run`. Those runs come
  from pushes and other events, so the watchdog does not depend on the schedule it watches. Its own two schedule events
  are a second chance.
- **The limits:** each one is a little more than twice the longest gap between two scheduled runs, so a single dropped
  run passes and a second one fails.
- **On failure:** the run is red and GitHub notifies the repository owner. The log names every late run with its manual
  fallback.

Run it by hand at any time:

```bash
gh workflow run schedule-watchdog.yml --ref main
```

## Manual fallbacks

| Missed | Command |
|---|---|
| Nightly CI (also needed before a release tag, `tools/release-gate.sh`) | `gh workflow run ci.yml --ref main` |
| Always on | `gh workflow run always-on.yml --ref main` (`-f mode=on` or `-f mode=off` to hold a setting until the next day) |
| Warm-up, or any session outside the always-on windows | `gh workflow run warm-up.yml --ref main` |
| Demo walk (the morning check) | `gh workflow run demo-walk.yml --ref main` |
| Daily deploy | `gh workflow run daily-deploy.yml --ref main` (add `-f watchdog_explanation='...'` when a red watchdog does not concern the deploy) |
| Vulnerable packages | `gh workflow run vulnerabilities.yml --ref main` |
| Registry cleanup | `gh workflow run registry-cleanup.yml --ref main -f mode=delete` |
| Database stop or start | `gh workflow run db-schedule.yml --ref main -f action=stop` (or `start`) |
| A production cron job | `gh workflow run run-job.yml --ref main -f job=<name>`, for example `-f job=inventory-reservation-expiry` or `-f job=outbox-retention-inventory` |

**Before a review session or a demo:** run the watchdog and the warm-up by hand. If the watchdog names a late run, start
its fallback first.
