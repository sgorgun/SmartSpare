# Forecasting jobs

How the forecasting pipeline runs in operation: its jobs, when they run, how to run them again, and what happens when they
fail. The method and its results are in [ML_REPORT.md](../ml/ML_REPORT.md); the decisions in
[ADR 0034](../adr/0034-forecasting-pipeline.md).

## Jobs

| Job | Schedule (local `SmartSpare.Host`, Quartz) | What it does | The services |
|---|---|---|---|
| `inventory.demand-publish` | every 15 minutes (`0 5/15 * * * ?`) | publishes the demand weeks, demand keys and routes that changed to Forecasting's copies | `--job` from the Inventory image (Container Apps cron, #85) |
| `procurement.lead-time-publish` | daily 02:45 | publishes every part's primary supplier, lead time and order terms, so a future price reaches Forecasting when it takes effect | `--job` from the Procurement image |
| `forecasting.train` | weekly, Sunday 03:00 (`0 0 3 ? * SUN`) | trains and backtests the model with the chosen hyperparameters, registers a version per demand class, lets the gate decide per class on the served per-series policy (chosen on validation origins 1-4, judged on 5-6; ADR 0034 amendment 6), applies the retention of model files | `--job` from the Forecasting image; replica timeout ≥ 45 minutes |
| `forecasting.forecast-run` | weekly, Monday 05:00 (`0 0 5 ? * MON`) | stores a scheduler run unless one is pending or running, then claims and executes runs until none is left (ADR 0035): the planning snapshot, then the forecast of every hub and part (`demand_forecast`, `series_plan`) | `--job` from the Forecasting image (Container Apps cron, #85); it also resumes a run whose worker stopped |
| `forecasting.run-pending` | not scheduled: run by the Forecasting module's trigger after `POST /api/v1/forecasting/runs` and once when the host starts | claims and executes the waiting runs (pending, or running with an expired lease); never creates a run | in the Forecasting service while it is awake |
| `forecasting.planning-snapshot` | not scheduled: on demand | asks for a planning snapshot (`PlanningSnapshotRequested`) and waits until every active hub has answered with its stock positions (`StockPositionsCaptured`) and its maintenance projection (`MaintenanceDemandCaptured`); fails after 10 minutes naming the missing hubs (`forecast.planning_snapshot.missing`). The forecast run takes its own snapshot; this job checks the path across the services | `--job` from the Forecasting image once after a deployment (#85); seconds when every service is up |
| `forecasting.maintenance-backtest` | not scheduled: on demand | backtests the maintenance projection with and without the attach rate: a backtest snapshot at each of the 8 rolling origins (Fleet projects as of the origin), scored against the planned kits that followed (`forecast.maintenance_backtest`, per origin, hub and variant); fails like `forecasting.planning-snapshot` when Fleet does not answer | `--job` from the Forecasting image after the demand history and the fleet's service history are loaded; its figures stay in the database: planned kits are 0.04 % of E1's units, so they are not part of the E1 evaluation (ML_REPORT.md section 6) |
| `forecasting.tune` | not scheduled: on demand | the hyperparameter search: 24 seeded trials scored on the validation origins, the chosen set and its learning curve, stored in `forecast.hyperparameter_*` and `forecast.learning_curve`; uses every core; the chosen set reaches the training job through the code (`FastTreeSettings.Chosen`) after review | `--job` from the Forecasting image when the data changed much; about 20–40 minutes at 2,000 SKUs |

Every job runs through `JobRunner` as the system user, so its writes are attributed to `job:<name>` (ADR 0024).

## Forecast runs

A run is requested by the weekly job or by "Run now" (`POST /api/v1/forecasting/runs`, `Forecasting.Run.Start`), and follows
the asynchronous request-reply of ADR 0035:

- **States:** Pending, then Running once a worker claims it, then Succeeded or Failed. `GET /api/v1/forecasting/runs/{id}` shows
  them, with the attempts and, on failure, the reason in plain language.
- **One at a time:** at most one run is pending or running (a partial unique index); a request while one is active returns it.
- **Lease:** a worker holds a running run for 2 minutes and renews the lease every 30 seconds. When its container stops, the
  lease expires and the next trigger or the Monday job resumes the run from scratch; a run interrupted 3 times fails.
- **Typical failures:** no training yet ("run the training first"); Inventory or Fleet not answering the snapshot within 10
  minutes; anything unexpected ("see the service's log"). Start the run again once the cause is fixed.
- **Timing** (NFR02): on E1 at 2,000 SKUs a run takes 2.05 s with no series served by the model (read 1.02 s, plan
  0.06 s, write 0.97 s; budget 6 s, the CI backtest asserts 15 s). With the model on every series, the features take 43 ms (115
  ms when built per horizon) and the batched inference 628 ms (1,209 ms with a `PredictionEngine` row by row). Figures from the
  CI job "Forecast backtest at 2,000 SKUs", run 47675588038; the method is in ML_REPORT section 4, "Inference".
- **Run issues:** a series whose input is invalid or unknown to Forecasting's copies is skipped, never
  forecast, and listed in `forecast.run_issue` with a code; the run still succeeds with every other series. The codes:

  | Code | Found | What to do |
  |---|---|---|
  | `NEGATIVE_QUANTITY`, `MISSING_QUANTITY` | a week of the series is negative or not a number | nothing reaches the copy this way today (its CHECK refuses it); the check guards the run against a future loader or source |
  | `EMPTY_SERIES` | the series has no demand in the 104 weeks | nothing: it has no statistical forecast until demand arrives |
  | `UNKNOWN_HUB` | the hub is not in `forecast.warehouse_copy` | wait for `WarehouseCatalogChanged`, or run `inventory.warehouse-catalog-publish` |
  | `UNKNOWN_PART` | a part with demand is not in `forecast.part_snapshot` | wait for `PartCatalogChanged`, or run `inventory.part-catalog-publish` |
  | `UNKNOWN_KEY_PART` | the series' demand key points to a part not in `forecast.part_snapshot` | as `UNKNOWN_PART`, for the part the key names |
  | `MODEL_UNAVAILABLE` | the model file is missing or fails its hash check | one row per class: its series that would use the model took their best baseline; run the training again |

  The checks run on the run's side only; the training reads the same copies unchecked, so the training data never change.
- **Structured log records:** every training and every run writes one record of its inputs and one of its outputs, with
  their values as properties (Grafana, Loki: `EventId` 8001/8002 for the training, 8101/8102 for a run):
  - training inputs: window, series, hubs, weeks with demand, the demand-key revision, when the newest demand week was
    applied, the seed; outputs: the model and data hashes, training rows, trees, class versions, promotions, the series
    whose chosen method uses the model, removed files, the duration;
  - run inputs: window, series, hubs, parts, the snapshot, the training version, the copy revisions, the series skipped;
    outputs: series forecast, plans, weekly forecasts, series served by the model, skipped series, issues, whether the model
    was unavailable, and the timing of each phase (read, features, inference, plan, write). Each issue is also logged as a
    warning (8103), a missing or corrupt model file as an error (8104).
  - "try a series" (`POST /api/v1/forecasting/predictions`): inputs (8201: the number of weeks and of weeks with
    demand, the hub, the category, the lead time; never the values), outputs (8202: the class, the method served, whether
    the gate promoted it, whether the model was compared, the 12-week total); a model file it cannot load is a warning
    (8204), and the series is served by its class's baseline without a comparison.
- **Recommendations:** a run with a planning snapshot proposes, for every hub and part whose net
  position (available + in transit - (a + b + c + d)) is below zero, a transfer from another hub with surplus over a route of
  at most 24 hours, else a purchase from the primary supplier (at least the MOQ, whole packs); a part without a primary
  supplier is proposed as a purchase flagged "no supplier", to be given a supplier. The run expires the open proposals of
  earlier runs for the hubs and parts it planned, and a run computed again removes its own open proposals first. Logged as
  event 8105 (transfers, purchases, without a supplier, expired). `GET /api/v1/forecasting/recommendations/{id}/explanation`
  shows why. A run without a snapshot (tests) proposes nothing.
- **Try-a-series records:** each call is recorded in `forecast.prediction_try` (who, when, weeks, class, method; never
  the series). Every forecast run deletes the records older than 90 days (`forecast.purge_prediction_tries`, logged as
  "Try-a-series records older than 90 days deleted"), so with the weekly run a record lives at most 97 days.

## Running a job again

- **Local `SmartSpare.Host`:** `dotnet run --project src/Bootstrapper/SmartSpare.Host -- --job forecasting.train` (any job name above):
  one job through `JobRunner`, with the outbox dispatcher running and drained before the process exits, so its events are
  delivered in process (the forecast run's planning snapshot is answered). `-- --demo-pipeline` runs
  `inventory.demand-publish`, `forecasting.train` and `forecasting.forecast-run` in order, as "Load demo data" does after the
  demo dataset ([DEMO_REFRESH.md](DEMO_REFRESH.md)).
- **The services in Azure:** start the Container Apps job of the service once (`az containerapp job start`, owner only).
- **Exit code:** a job ends with exit code 1 when it fails. `forecasting.forecast-run` and `forecasting.run-pending` also
  fail when a run they executed ended Failed, with the run's id and error in the log. So a
  Container Apps job execution, `run-job.yml` and `--demo-pipeline` show the failure. Before, the job succeeded and only the
  run's status and the `ss-forecast-run-failed` alert did.
- Each job is safe to run again: the publishers send full state with revisions, so a repeated event changes nothing; a new
  training adds new versions and never changes an old one.

## Experiment tracking (MLflow)

Every `forecasting.train` run is mirrored to **MLflow 3.18** (ADR 0034 amendment 3) where a tracking URL is
configured. The database record stays the source of truth (versions, benchmark rows, choices, importance and the
reproducibility record), so production on Azure runs without MLflow and records nothing outside the database.

- **Locally:** the AppHost starts the container `mlflow` (`ghcr.io/mlflow/mlflow:v3.18.0`) with or without `--topology services`, with runs and
  artefacts in the volume `smartspare-mlflow-data`. Open its UI from the dashboard. The host (or the Forecasting service)
  gets `Forecasting__Tracking__MlflowUrl`. To use another server, set `Forecasting:Tracking:MlflowUrl`, and optionally
  `Forecasting:Tracking:Experiment` (default `smartspare-forecasting`).
- **Security:** MLflow runs only in local development and is never deployed. Its server has no authentication, so it must be
  reachable only from localhost or an internal network, never from a public one; the AppHost exposes it on its localhost
  endpoint only. The version is pinned at **3.18.0**, the current release (owner, 4 December 2026):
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
- **Evidence a reviewer can open without running it** (`.github/workflows/mlflow-evidence.yml`, manual or when it or its test
  changes): MLflow 3.18.0 in a container, ADR 0034's starting set (trial 0) and the final configuration (trial 21) trained on
  E1 by the real training and mirrored by the real tracker (`MlflowEvidenceTests`), then MLflow's store uploaded as the
  artefact `mlflow-evidence`. Its run [50622088760](https://github.com/sgorgun/SmartSpare/actions/runs/50622088760) gives
  trial 21 the recorded model hash `13abaeaf…` and a lower validation RMSSE than trial 0 in every class (intermittent 0.6546
  against 0.6992, lumpy 0.5874 against 0.6029). The screenshots are taken from that store with a local `mlflow server
  --backend-store-uri sqlite:///mlflow.db --artifacts-destination ./artifacts` (the runs carry E1's training date, 4 December
  2026):
  - [the runs list](../ml/figures/mlflow/01-runs.png);
  - [one run's metrics, tags and hashes](../ml/figures/mlflow/02-run-parameters-metrics.png);
  - [the two runs compared, parameters side by side](../ml/figures/mlflow/03-compare-runs.png);
  - [the model's RMSSE per origin for both runs](../ml/figures/mlflow/04-metric-chart.png), the stepped metric
    `origin/rmsse/intermittent/fast_tree` (steps 1–8 are the origins; trial 21 is below trial 0 at every origin).
- **When MLflow is down or refuses a value,** the training still succeeds. The job logs a warning, "Training not recorded in
  MLflow", with MLflow's error code. Nothing needs to be done: the next training records again. To fill a gap, run
  `--job forecasting.train` again; it adds a new version and never changes an old one.

## When a job fails

| Failure | What happens | What to do |
|---|---|---|
| `forecasting.train` finds no demand in the training window | the job fails with "nothing to train on"; no version is written | check that `inventory.demand-publish` runs and Forecasting's demand copy has weeks (`forecast.demand_week_copy`) |
| `forecasting.planning-snapshot` times out | the snapshot is `timed_out` with the hubs that did not answer in `missing`; a late answer is left out | check that the Inventory and Fleet services consume `inventory.planning-snapshot` and `fleet.planning-snapshot` (queue length, dead letters; `missing` names the source) and that the hub is active in Inventory, Fleet's and Forecasting's warehouse copies; run the job again |
| `forecasting.train` fails part-way | the versions of a training are written in one transaction, so nothing partial is kept; the previous active models keep serving | read the job's log (Grafana, `job:forecasting.train`), fix, run again |
| A stored model is missing or fails its hash check | it is never loaded (`ModelArtifactException`); each series the model would serve takes its best baseline, and the run records `MODEL_UNAVAILABLE` per class and still succeeds | retrain; investigate how the file changed |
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
4. **Watch.** A failed or missing weekly run alerts (see "Monitoring" below); a degradation against the previous version
   does not yet (#380): compare the versions' validation RMSSE in the models API after each run.

Parts or hubs without demand get no statistical forecast until they have history; a superseding part inherits its
predecessors' history through the demand keys.

## Monitoring

The pipeline's state is published as gauges on the `SmartSpare.Forecasting` meter (`ForecastingMonitor`), read from
`forecast.forecast_run` and `forecast.ml_model_version` every 5 minutes while the Forecasting service is awake, and by the
`forecasting.train` and `forecasting.forecast-run` jobs before they exit, so a service that scales to zero still reports at
least once a week. Grafana shows them on the dashboard **SmartSpare forecasting** with the run's duration per phase.

| Metric (Prometheus name) | Meaning | Alert |
|---|---|---|
| `smartspare_forecast_last_success_age_seconds` | seconds since the newest succeeded run finished | **Weekly forecast run missing** (`ss-forecast-run-missing`): the newest success is over 8 days old, or no report at all for 8 days |
| `smartspare_forecast_latest_run_failed` | 1 when the newest finished run failed, else 0 | **Forecast run failed** (`ss-forecast-run-failed`): 1 in the last hour; the next succeeded run clears it |
| `smartspare_forecast_promoted_classes` | demand classes whose model is active (the gate promoted it) | — |
| `smartspare_forecast_last_training_age_seconds` | seconds since the newest training | — |
| `smartspare_forecast_run_duration_seconds` | a run's duration per `phase` (read, features, inference, plan, write, total) | — |

**How the two ages are read.** Every service version and job reports its own series, and a version that was replaced keeps its
last value in an 8-day window. The largest age is therefore not the age of the newest run. The rule and the dashboard panels
"Since the last succeeded run" and "Since the last training" turn each sample into the time of the success (or training) it
reports, sample time minus age, and count from the newest one:

```promql
time() - max(max_over_time((timestamp(smartspare_forecast_last_success_age_seconds) - smartspare_forecast_last_success_age_seconds)[8d:1m]))
```

The result can be up to 5 minutes too small, because the service refreshes the age every 5 minutes and exports it more often.

When "Forecast run failed" fires, read the run's reason (`GET /api/v1/forecasting/runs/{id}`) and follow "When a job fails"
above; when "Weekly forecast run missing" fires, check the `forecasting-forecast-run` job's executions in Azure (or the single
host's Quartz log) and that the training has a version to serve. The rules are in
`infra/observability/grafana/provisioning/alerting/rules.json` and reach Grafana Cloud through `infra/grafana` (Terraform, run
by the owner).

## Models

- `GET /api/v1/forecasting/models` and `GET /api/v1/forecasting/models/{id}` list the versions with their status, validation
  figures, model hash and pin (`Forecasting.Model.View`).
- **Retention:** each training keeps the model file of the active version, of every pinned version and of the last five
  versions per demand class; older files are deleted, their versions and figures stay.
- **Pinning:** `POST …/models/{id}/pin` and `…/unpin` with a reason (`Forecasting.Model.Manage`, audited). The versions behind
  the figures of ML_REPORT.md are pinned and listed there with their hashes, so every figure can be reproduced.
