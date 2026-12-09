# Deploying to production: the daily batched deploy

For operators. How changes on `main` reach production from 10 December 2026, and how a bad deployment is rolled back.
The decision is the product owner's of 8 December 2026 ([ADR 0009 amendment 6](../adr/0009-azure-hosting-and-delivery.md),
STAGE_9_PLAN 7.2). How a deployment runs is described in the README, section "Cloud (Azure)".

## The policy

| Period | How `main` reaches production |
|---|---|
| Until 9 December 2026 | Every push deploys the services it changed (`DEPLOY_ON_PUSH=true`). Merges do not wait for their deploys; before the next merge, the previous commit's deploys and smoke tests must be green, and a red one is fixed first. |
| From 10 December 2026 (the expert review and defence windows) | The owner sets `DEPLOY_ON_PUSH=false` on the morning of 10 December. Pushes no longer deploy; **one batched deploy a day** deploys everything that changed since the last deployment. |

Why: during the reviews the live application should change at a known time, once a day, after the day's work is merged
and main's CI is green, not with every merge.

## The daily deploy

**When:** once a day, around **20:00 Vilnius time** (18:00 UTC), after main's CI is green on its newest commit. Skip it on a
day with no merge, or when main's CI is red (fix main first).

**How (one command):**

```bash
gh workflow run daily-deploy.yml --ref main                 # deploy every service changed since its last deployment
gh workflow run daily-deploy.yml --ref main -f dry_run=true # only list what would be deployed
gh workflow run daily-deploy.yml --ref main -f all=true     # deploy every service
```

`daily-deploy.yml` runs `tools/deploy_changed.py`. For each generated `deploy-<service>.yml`, it:
- finds the newest run on `main` whose deploy job ran and succeeded (a push run skipped by `DEPLOY_ON_PUSH` does not count);
- diffs that commit with `main` against the workflow's own path filter;
- dispatches the workflow on `main` if anything changed.

The plan, one line per service, is in the run's summary. Each dispatched deploy then works as on a push:
1. waits for main's green CI on its commit;
2. builds the images;
3. runs the module's migrations;
4. deploys the new revision;
5. smoke-tests it through the gateway (`tools/smoke-test.sh`);
6. moves the service's jobs to the new image.

**Checking it:** `gh run list --workflow daily-deploy.yml --limit 1` for the plan, then each `Deploy <service>` run. A red
deploy or smoke test is fixed before the next merge. The schedule watchdog (`SCHEDULES.md`) keeps watching the cron
jobs; nobody needs to watch a deploy to the end.

## The release deploy (every stage's release)

**Mandatory, independent of `DEPLOY_ON_PUSH`** (owner, 8 December 2026). When a stage's release is published, production
must run exactly that release. First use: v0.9.0.

- **Trigger:** publishing the GitHub release starts `release-deploy.yml`. By hand, or when the release was published by a
  token that starts no workflows: `gh workflow run release-deploy.yml --ref main -f tag=v0.9.0`.
- **What it does** (`tools/release-deploy.sh`):
  - It resolves the tag to its commit and refuses a commit that is not on `main`.
  - It deploys `deploy-migrations.yml`, then **every** service's deploy workflow in parallel, changed or not, each with
    `commit=<tagged commit>` and `version=<tag>`. Each run stays on `main`, because the production environment accepts
    `main` only.
  - Each run waits for the commit's green CI, builds, migrates, deploys, runs `tools/smoke-test.sh` and moves its jobs.
  - It waits for every run and appends their ids to the release notes ("Production deploy").
- **Done:** the release counts as done only when the release deploy run is green, so every smoke test passed. The stage's
  release evidence (as on #329) names the run.
- **The version is visible:** every deploy sets `SMARTSPARE_VERSION` (the tag on a release deploy, otherwise the commit) and
  `SMARTSPARE_COMMIT` on the app. An infrastructure deploy (`infra.yml`, phase "apps") sets the same two from Bicep, the release
  tag at its commit or else the commit, so it keeps the version (STAGE_10_PLAN R11). The telemetry label `service.version`
  (`OTEL_RESOURCE_ATTRIBUTES`) follows the deployed commit in both, on the apps and their jobs (#537). `GET /bff/version` returns them, anonymously, and the web app shows "Version v0.9.0" in its
  footer.
- **If it fails:** fix forward (a fix on `main`, then the next release or the daily deploy), or roll back to the previous
  tag with `gh workflow run release-deploy.yml --ref main -f tag=<previous tag>`. **The tag itself is never moved.**

## Rolling back

Container Apps runs one revision at a time and moves traffic only to a revision that became ready. A revision that never
starts therefore serves nothing: the previous one keeps the traffic, and the deploy fails at its smoke test. A rollback is
needed only for a revision that started but behaves wrongly.

1. **Roll forward (preferred):** revert the bad commit with a pull request, merge it on green CI, then run the daily deploy
   (`gh workflow run daily-deploy.yml --ref main`). The reverted service deploys again; nothing else changes.
2. **Back to the previous image (urgent, the owner's terminal, since `az` runs there only):**

   ```bash
   az containerapp update --name <service> --resource-group <resource group> \
     --image <registry>/smartspare/<service>:<previous commit sha>
   tools/update-jobs.sh <resource group> <service> <registry>/smartspare/<service>:<previous commit sha>
   ```

   The previous commit is the head of that service's last green deploy before the bad one
   (`gh run list --workflow deploy-<service>.yml --branch main --status success`). The registry keeps every image an app
   or job uses plus the newest five tags per repository (`tools/registry-cleanup.sh`), so the previous image is there.
   Then fix forward on `main` as in 1.

**Migrations are forward-only.** A rollback never reverses a migration. Stage 9's migrations stay backward compatible
(the owner's decision P5, STAGE_9_PLAN 7), so the previous image runs on the newer schema. A migration that cannot stay
compatible needs its own plan before it is merged.
