# SmartSpare — Stage 10 Plan: Azure production

Status: **proposed** (9 December 2026, the owner's night run; to be confirmed by the owner). Stage 10 of the work plan
([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)), window 13–14 December 2026,
release target **v0.10.0** before the code freeze on 15 December. Most of the stage was pulled forward: the first deployment of
the services topology went live in stage 8 (#85, STAGE_8_PLAN 15.32–15.33), with the production cron jobs.

**Rule for this plan (owner, 9 December):** only what costs nothing and changes no Azure setting, secret or GitHub setting is
done without the owner; everything else is listed under "needs the owner".

## 1. Where production stands (verified 9 December 2026)

| Item (section 13 of the architecture) | State | Evidence |
|---|---|---|
| Infrastructure, all services through their pipelines | **done** (stage 8) | `infra/` (Bicep), `deploy-<service>.yml`; every deploy of 8–9 December green with its smoke test |
| Production cron jobs | **done and running** | Loki, last 26 h: `inventory-reservation-expiry` and `inventory-demand-publish` every 15 minutes; `outbox-retention-*` (5 services), `procurement-lead-time-publish`, `reporting-audit-purge` daily; last 8 days: `forecasting-train` (Sunday) and `forecasting-forecast-run` (Monday) |
| KEDA scaling, scale to zero, measured cold start | **done** (ADR 0009 amendments 4–5) | `cold-start.yml` run 47948656974 |
| Forwarded headers behind the ingress | **done** (stage 8, #48) | the gateway's sign-in and antiforgery work on the public URL |
| Deploy policy for the review and defence windows | **done** (#511, ADR 0009 amendment 6) | `daily-deploy.yml`, `release-deploy.yml`, `GET /bff/version` |
| Alerting live | **partly**: 3 of 4 rule groups and 5 of 6 dashboards are applied in Grafana Cloud (R8), and the broker alerts have no production data (R9) | the `smartspare-forecasting` group (4 rules: "Forecast run failed", "Weekly forecast run missing", …) and its dashboard are in the repository since 8m (7 December) but were never applied; the 7 live rules are normal and healthy (finding R8) |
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
| O1 | Apply the Grafana Terraform (`tools/grafana-cloud.sh`, plan then apply): adds the `smartspare-forecasting` rule group (4 rules) and its dashboard; check `terraform plan` shows only additions | Grafana Cloud changes are the owner's | 10 min |
| O2 | Confirm a restore point: `az postgres flexible-server backup list` (or the portal); optionally a point-in-time restore into a scratch server, deleted after | `az` runs in the owner's terminal; a scratch server costs money for its hours | 5 min (30 with the scratch restore) |
| O3 | Read the month's spend in Cost Management against the EUR 40 budget | billing access | 5 min |
| O4 | `DEPLOY_ON_PUSH=false` on the morning of 10 December (already planned) | GitHub settings | 1 min |
| O5 | #16: Entra logins per service and per-module roles | Azure and database role changes | 0.5–1 day |
| O6 | Key Vault keys and rotation | secrets | 0.5 day |
| O7 | Deploy the broker metrics job: `deployBrokerMetricsJob = true` in `infra/main.prod.bicepparam`, then `gh workflow run infra.yml` (R9); a 15-minute cron job of 0.25 vCPU within the Container Apps free grant | an Azure change | 10 min |

## 4. Cut order

Unchanged from the architecture: if the window is short, **per-module roles (#16) go first, then key rotation, then the rest;
never the cron jobs** (already running). Given that the expert reviews (2–10 December) and the stage 9 fixes come first, the
proposal is to move O5 and O6 to stage 11 or `future` unless the owner has the day for them on 13–14 December.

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
| R8 | 9 Dec, the night run's alerting check | **The forecasting alerts and dashboard were never applied to Grafana Cloud.** The repository defines 4 rule groups with 11 rules and 6 dashboards (`infra/grafana`, `infra/grafana/tests`); Grafana Cloud has 3 groups with 7 rules and 5 dashboards. The `smartspare-forecasting` group ("Forecast run failed", "Weekly forecast run missing" and two more, 8m, 7 December) and the "SmartSpare forecasting" dashboard are missing, so a failed or missing weekly run would not alert. The 7 live rules are normal and healthy. | Needs the owner (O1): `tools/grafana-cloud.sh` plan, then apply; the plan must show only these additions. |
| R9 | 9 Dec, the expert-review checklist (README's cloud table against `main`) | **The broker metrics job is not deployed in production, so two alerts can never fire.** `infra/main.prod.bicepparam` sets `deployBrokerMetricsJob = false` (infra/README says "off"), but SCHEDULES.md listed `broker-metrics` as a running production job. Its gauges (queue depth, dead letters, the monthly message count) feed the "Dead letters" and "Queued messages" alerts and the messaging dashboard, which therefore have no production data: a dead-lettered message would not alert. The 11 deployed cron jobs (the README's count) all run. | SCHEDULES.md corrected (this PR); deploying the job is an Azure change for the owner (O7). |
| R10 | 9 Dec, #527's CI | **A demo-story assertion is nondeterministic.** `DemoStoryTests.Showcase_series_served_by_the_model_rise_into_their_season` failed in run 48218846641 (0 model-served showcase series rose into their season) while `main`'s push run 48218743428 passed it at the same minute on the same code and data; the re-run of the failed jobs passed. T001, FastTree and the training read are seeded or ordered, so the source is elsewhere (candidates on the issue). | #528 (stage 11, before the next feature PR): find the source, make the run reproducible, never loosen the assertion. |
