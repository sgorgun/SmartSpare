# Forecasting jobs

How the forecasting pipeline runs in operation: its jobs, when they run, how to run them again, and what happens when they
fail. The method and its results are in [ML_REPORT.md](../ml/ML_REPORT.md); the decisions in
[ADR 0034](../adr/0034-forecasting-pipeline.md). Stage 8 adds the forecast run (8g2) to this page.

## Jobs

| Job | Schedule (single host, Quartz) | What it does | Services topology |
|---|---|---|---|
| `inventory.demand-publish` | every 15 minutes (`0 5/15 * * * ?`) | publishes the demand weeks, demand keys and routes that changed to Forecasting's copies (8c1, 8c2a, 8c2b) | `--job` from the Inventory image (Container Apps cron, #85) |
| `procurement.lead-time-publish` | daily 02:45 | publishes every part's primary supplier, lead time and order terms, so a future price reaches Forecasting when it takes effect (8c2b) | `--job` from the Procurement image |
| `forecasting.train` | weekly, Sunday 03:00 (`0 0 3 ? * SUN`) | trains and backtests the model with the chosen hyperparameters, registers a version per demand class, lets the gate decide per class on the served per-series policy (chosen on validation origins 1-4, judged on 5-6; ADR 0034 amendment 6), applies the retention of model files (8f1b) | `--job` from the Forecasting image; replica timeout ≥ 45 minutes |
| `forecasting.planning-snapshot` | not scheduled: on demand | asks for a planning snapshot (`PlanningSnapshotRequested`) and waits until every active hub has answered with its stock positions (`StockPositionsCaptured`, 8g1a2) and its maintenance projection (`MaintenanceDemandCaptured`, 8g1b1); fails after 10 minutes naming the missing hubs (`forecast.planning_snapshot.missing`). The forecast run (8g2) takes its own snapshot; this job checks the path across the services | `--job` from the Forecasting image once after a deployment (#85); seconds when every service is up |
| `forecasting.maintenance-backtest` | not scheduled: on demand | backtests the maintenance projection with and without the attach rate (8g1b2): a backtest snapshot at each of the 8 rolling origins (Fleet projects as of the origin), scored against the planned kits that followed (`forecast.maintenance_backtest`, per origin, hub and variant); fails like `forecasting.planning-snapshot` when Fleet does not answer | `--job` from the Forecasting image after the demand history and the fleet's service history are loaded; the figures feed ML_REPORT.md (8l) |
| `forecasting.tune` | not scheduled: on demand | the hyperparameter search: 24 seeded trials scored on the validation origins, the chosen set and its learning curve, stored in `forecast.hyperparameter_*` and `forecast.learning_curve` (8f2b1); uses every core; the chosen set reaches the training job through the code (`FastTreeSettings.Chosen`) after review | `--job` from the Forecasting image when the data changed much; about 20–40 minutes at 2,000 SKUs |

Every job runs through `JobRunner` as the system user, so its writes are attributed to `job:<name>` (ADR 0024).

## Running a job again

- **Single host:** `dotnet run --project src/Bootstrapper/SmartSpare.Host -- --job forecasting.train` (any job name above).
- **Services topology:** start the Container Apps job of the service once (`az containerapp job start`, owner only).
- Each job is safe to run again: the publishers send full state with revisions, so a repeated event changes nothing; a new
  training adds new versions and never changes an old one.

## Experiment tracking (MLflow)

Every `forecasting.train` run is mirrored to **MLflow 3.18** (STAGE_8_PLAN 15.2, ADR 0034 amendment 3) where a tracking URL is
configured. The database record stays the source of truth (versions, benchmark rows, choices, importance and the
reproducibility record of 15.7), so production on Azure runs without MLflow and records nothing outside the database.

- **Locally:** the AppHost starts the container `mlflow` (`ghcr.io/mlflow/mlflow:v3.18.0`) in both topologies, with runs and
  artefacts in the volume `smartspare-mlflow-data`. Open its UI from the dashboard. The host (or the Forecasting service)
  gets `Forecasting__Tracking__MlflowUrl`. To use another server, set `Forecasting:Tracking:MlflowUrl`, and optionally
  `Forecasting:Tracking:Experiment` (default `smartspare-forecasting`).
- **Security:** MLflow runs only in local development and is never deployed. Its server has no authentication, so it must be
  reachable only from localhost or an internal network, never from a public one; the AppHost exposes it on its localhost
  endpoint only. The version is pinned at **3.18.0**, the current release (owner, 4 December 2026, STAGE_8_PLAN 15.22 D1):
  CVE-2026-64849 (GHSA-7gwp-5pfp-969j, critical) is an unauthenticated full-read SSRF through the webhooks API of a default
  `mlflow server`, affecting 3.3.0 up to 3.14.x and fixed in 3.15.0. MLflow 3's server reads a request body only with a
  Content-Length (a chunked body arrives empty), so the client always sends one.
- **What a run holds:**

  | Kind | Content |
  |---|---|
  | Parameters | the hyperparameters and feature groups, the training window and the backtest design |
  | Tags | `git_commit`, `data_sha256`, `model_sha256`, and `model_version/<class>` (the version ids in `GET /api/v1/forecasting/models`) |
  | Metrics | `<set>/<rmsse\|mase\|bias>/<class>/<method>` per backtest set; `origin/rmsse/<class>/<method>` with one step per origin (1–8, so the stability across origins shows as a chart); `ml_share/<class>`, `promoted/<class>`, `group_importance/<class>/<group>`, `training/series` and `training/seconds` |
  | Files | `scores.json` (every score per set and per origin, the ML shares, the versions) and `importance.json` (per feature and per group) |
- **When MLflow is down or refuses a value,** the training still succeeds. The job logs a warning, "Training not recorded in
  MLflow", with MLflow's error code. Nothing needs to be done: the next training records again. To fill a gap, run
  `--job forecasting.train` again; it adds a new version and never changes an old one.

## When a job fails

| Failure | What happens | What to do |
|---|---|---|
| `forecasting.train` finds no demand in the training window | the job fails with "nothing to train on"; no version is written | check that `inventory.demand-publish` runs and Forecasting's demand copy has weeks (`forecast.demand_week_copy`) |
| `forecasting.planning-snapshot` times out | the snapshot is `timed_out` with the hubs that did not answer in `missing`; a late answer is left out | check that the Inventory and Fleet services consume `inventory.planning-snapshot` and `fleet.planning-snapshot` (queue length, dead letters; `missing` names the source) and that the hub is active in Inventory, Fleet's and Forecasting's warehouse copies; run the job again |
| `forecasting.train` fails part-way | the versions of a training are written in one transaction, so nothing partial is kept; the previous active models keep serving | read the job's log (Grafana, `job:forecasting.train`), fix, run again |
| A stored model fails its hash check | it is never loaded (`ModelArtifactException`); the run falls back to the class's best baseline (8g2) | retrain; investigate how the file changed |
| A publisher fails | the changes stay marked (dirty) and the next run publishes them | nothing, unless it keeps failing |

## Operating on real data

The jobs above need no change when real data replace the demo data (ML_REPORT.md section 9.1):

1. **Load the history.** Import the legacy demand as `HISTORICAL_DEMAND` (Inventory import); `inventory.demand-publish` sends
   the affected weeks to Forecasting within 15 minutes. Check `forecast.demand_week_copy` for the weeks and hubs expected.
2. **Train.** Wait for Sunday's `forecasting.train`, or run `--job forecasting.train` at once. It trains on the 104 complete
   weeks before the run, chooses the method per series, activates a class only when its served policy passes the 10 % gate (otherwise each series falls back to its best baseline) and versions every model
   (commit, data hash, seed); `GET /api/v1/forecasting/models` lists them.
3. **Optional: search.** `--job forecasting.tune` searches the hyperparameters on the live data (about 20-40 minutes at
   2,000 SKUs). Its result is evidence only: the training keeps `FastTreeSettings.Chosen` until the code changes (#379).
4. **Watch.** A failed or missing weekly run alerts (8m, #340); a degradation against the previous version does not yet
   (#380): compare the versions' validation RMSSE in the models API after each run.

Parts or hubs without demand get no statistical forecast until they have history; a superseding part inherits its
predecessors' history through the demand keys.

## Models

- `GET /api/v1/forecasting/models` and `GET /api/v1/forecasting/models/{id}` list the versions with their status, validation
  figures, model hash and pin (`Forecasting.Model.View`).
- **Retention:** each training keeps the model file of the active version, of every pinned version and of the last five
  versions per demand class; older files are deleted, their versions and figures stay.
- **Pinning:** `POST …/models/{id}/pin` and `…/unpin` with a reason (`Forecasting.Model.Manage`, audited). The versions behind
  the figures of ML_REPORT.md are pinned and listed there with their hashes, so every figure can be reproduced.
