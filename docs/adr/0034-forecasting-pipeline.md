# ADR 0034: Forecasting pipeline

- Status: Accepted; amended 2 December 2026 (decisions 2 and 8, see the amendment; decision 2 again and the maintenance projection, see amendment 2; hyperparameters, validation and tracking, see amendment 3; reproducibility, CI cost and model storage, see amendment 4); amended 3 December 2026 (a frozen evaluation dataset, amendment 5) and 4 December 2026 (the gate judges the served policy, amendment 6; test-period data in the choices, amendment 7) and 5 December 2026 (a numerical defect and the configuration chosen without it, amendment 8) and 7 December 2026 (the H1 comparison, amendment 9) and 8 December 2026 (the Car Parts protocol, amendment 10); the run's execution in [ADR 0035](0035-forecast-runs-as-asynchronous-request-reply.md)
- Date: 2026-12-01
- Relates to: [STAGE_8_PLAN.md](../stage-8/STAGE_8_PLAN.md) sections 0–7 and 14 (questions Q1–Q7, approved by the product owner on 1 December 2026), [ADR 0008](0008-mlnet-demand-forecasting.md) (amended by this ADR), [ADR 0024](0024-acting-user-of-integration-events-and-jobs.md), [ADR 0027](0027-part-analogue-model.md), [ADR 0029](0029-warehouse-copies-and-fleet-hub-references.md) amendments 2 and 4, [ADR 0030](0030-supplier-prices-currency-and-lead-times.md), [ADR 0031](0031-goods-receipt-as-a-final-document.md), MODULE_MAPPING X15–X17 and X21

## Context

Stage 8 builds the core of the diploma topic: spare-parts demand forecasting coupled with maintenance planning (BA UC01, US07, US09, US10, US13, NFR02, NFR08, KPI-02). Four facts shape the design.

1. **Demand is intermittent.** On the 2,000-SKU demo:
   - 76 % of all hub × part weeks are zero;
   - 73 % of the series are intermittent and 26 % lumpy (Syntetos–Boylan), with a mean ADI of 16 for the intermittent ones.

   Methods built for smooth demand, and error measures that divide by the actual value (MAPE), fail on such series.
2. **No synchronous reads between modules.** ADR 0029 amendment 2 rules them out. Stage 2 had planned that Forecasting reads stock, open maintenance demand and lead times through Contracts queries (X15), and the training data through `Reporting.Contracts.ITrainingDataQueries` (X21). Neither is allowed now. The stock ledger, the analogue links, the fleet and the supplier terms belong to Inventory, Fleet and Procurement.
3. **The BA prescribes the evaluation:**
   - ML.NET FastTree, scored by RMSSE against five benchmarks: zero, MA(3), SES, Croston and SBA;
   - promoted per demand class only at a ≥ 10 % lower RMSSE (`forecast.promote_model` exists);
   - every proposal explained by (a) base demand, (b) maintenance reserve, (c) lead-time buffer and (d) safety stock (`ck_recommendation_net_position` exists).
4. **Maintenance demand is known in advance.** The maintenance plans and the due calculation (MAINTENANCE_PLANNING.md) say which kits will be needed when. Before go-live there is no history of what was due.

The product owner asked for baselines before the ML model, the method per part chosen by a backtest rather than by assumption, metrics that work with zeros, and stored results that the thesis can show.

## Decision

1. **Inputs are event-fed copies in `forecast`, plus a planning snapshot per run.**
   - Nothing in `forecast` reads another schema, and no job or run calls another module.
   - Each copy is written only by a SECURITY DEFINER apply function that applies an event only when its revision is newer (full state, as ADR 0031 and STAGE_7_PLAN 14.14).
   - A publish job fills each copy the first time and is its repair tool.

   | Copy | Event (publisher) | Unit of full state |
   |---|---|---|
   | `demand_week_copy` (hub, part, week, `sale_qty`, `service_qty`) | `DemandWeekChanged` (Inventory) | one hub × ISO week |
   | `demand_key_copy`, non-trivial rows of `catalog.v_part_demand_key` | `PartDemandKeysChanged` (Inventory) | the whole non-trivial set |
   | `part_snapshot` | `PartCatalogChanged` (exists; `PartSnapshot` gains `BrandId`) | per part |
   | `warehouse_copy`, `route_copy` | `WarehouseCatalogChanged` (exists; gains the routes from each warehouse) | per warehouse |
   | `primary_supplier_copy` | `PrimarySupplierChanged` (exists; gains MOQ, pack size, price in effect, currency) | per part |
   | `lead_time_default_copy` | `LeadTimeDefaultChanged` (exists) | single row |

   - **Demand weeks.** Inventory queues a hub × week as dirty when a demand movement is posted, or when a demand exception is flagged or unflagged (US08). The job `inventory.demand-publish` sends the dirty weeks every 15 minutes.
   - **Demand keys.** Inventory computes the non-trivial keys inside each analogue write's transaction. That costs about 60 ms at 20,000 parts (STAGE_8_PLAN section 1, #218). *As built (8c2a, STAGE_8_PLAN 14.4 item 4): a trigger on `catalog.part_analogue` marks the key set dirty and the existing `inventory.demand-publish` sends it within 15 minutes, so the API, the CSV import, T001 and any direct write share one path and no job is added.*
   - **Snapshot.** Stock positions and maintenance demand change all day, so each forecast run asks for them. It writes `PlanningSnapshotRequested` and waits for the answers. *As built (8g1a2, 8g2b2): the snapshot is its own record (`forecast.planning_snapshot`) and the run waits on it while `running` under a lease, so there is no `awaiting_inputs` status ([ADR 0035](0035-forecast-runs-as-asynchronous-request-reply.md)).*
     - Inventory answers per hub with `StockPositionsCaptured`: available, configured safety stock, in transit including expected receipts.
     - Fleet answers per hub with `MaintenanceDemandCaptured`: kit demand by part and week, projected or from open orders, with machine counts and never customers.
     - The answers are stored with the run, so an explanation shows the inputs as of the run.
     - A run without every answer within 10 minutes fails and names the missing hubs.
     - A stale snapshot is safe: Inventory validates the donor's stock again when a transfer is requested.
   - Additive fields keep the existing consumers of the three changed events working.
   - **This changes X21.** The training data is the demand copy, not a Contracts query on the Reporting mart, and `DemandMartRefreshed` is not introduced. X15 is resolved by the snapshot and the lead-time copies, and X17 by `part_snapshot` and `warehouse_copy`.
2. **Maintenance demand is an additive, deterministic component.**
   - `MaintenanceDueCalculator.ProjectOccurrences` projects every threshold a machine will cross inside the horizon, by hours and by calendar. The plan kit's quantities fall in the week of each occurrence.
   - An occurrence already covered by an open service order is not projected; that order's unreserved kit quantity is sent instead.
   - The stochastic **base** is trained and evaluated on sales and repairs: `ISSUE_SALE`, `HISTORICAL_DEMAND`, and service issues of repair orders and of parts added beyond a plan's kit. Only the part of a service issue that the plan's kit prescribes is left out (see the amendment). Total demand = base + maintenance, and nothing is counted twice.
   - `HISTORICAL_DEMAND` is taken to be counter and field sales of the legacy ERP. This is a stated assumption that the synthetic data follows (CMP-4).
   - The forecast uses the OEM intervals and never changes them (CMP-2).
3. **Baselines in pure C#:** zero, naive, seasonal naive (52 weeks), MA(3), SES (α by grid search on the training window), Croston, SBA and TSB. They are pure Domain code with hand-computed unit tests. **The BA's five (zero, MA(3), SES, Croston, SBA) remain the reference of the KPI-02 gate.** `forecast.forecast_method` gains `naive`, `snaive` and `tsb`.
4. **One global ML.NET model.**
   - FastTree with the Tweedie loss (`Microsoft.ML.FastTree`), trained on all series together.
   - **Direct multi-horizon:** a row is (series, origin week t, horizon h ∈ 1…12) with target y(t + h). One horizon is drawn per series-week with a fixed seed, so training stays at the size of series × weeks.
   - Features use weeks ≤ t only:
     - lags 1, 2, 4, 13 and 52;
     - rolling means over 4, 13 and 52 weeks;
     - non-zero rates over 13 and 52 weeks;
     - weeks since the last demand;
     - mean demand size;
     - the ISO week of t + h (sine and cosine) and its `ref.agro_calendar_week` weight;
     - part category, brand, hub, demand class and h.
   - Starting hyperparameters, stored in `ml_model_version.hyperparameters`: 300 trees, 31 leaves, at least 20 examples per leaf, learning rate 0.05, Tweedie index 1.5, seed 2026. They are changed only by an amendment of this ADR and are never tuned on the scoring origins.
   - The model file goes to Blob Storage through `IModelStore` (Azurite locally, a temporary directory in tests), with its SHA-256. *Superseded by amendment 4: the model is stored in the database.*
   - The training job registers **one candidate per demand class**. Each candidate points to the same file and carries its class's benchmark rows, and `forecast.promote_model` is called per class. The model serves only the classes where it passed the gate; elsewhere the baselines serve. *Superseded by amendment 6: the gate judges the served per-series policy through `forecast.promote_policy`; `promote_model`'s verdict is information only.*
5. **The method per series is chosen by a rolling-origin backtest.**
   - **Series.** A series is a hub × demand key (ADR 0027 decision 5):
     - superseded history moves to the end of its chain, scaled by the chain's factor;
     - interchangeable groups are pooled, and a group forecast is split back to its members by their 52-week share.
   - **Origins.** History is 104 weeks. There are 8 origins, 4 weeks apart, at weeks 64–92, each with a 12-week horizon. Every method is refit at every origin, and the ML model is retrained at every origin.
   - **Selection.** A series uses the method with the lowest mean RMSSE on origins 1–6. Only the classes where the ML model is active offer it as a candidate. *Amended (amendment 6): every series chooses among all methods; a class that fails the gate on the served policy serves each series' best baseline.*
   - **Scoring.** The chosen methods are scored on origins 7–8, which the selection never saw.
   - **Short history.** A series with fewer than 4 non-zero weeks before the selection origins takes its class's best method. A series with no demand gets zero.
   - **Pooling.** A group is pooled only where pooling beat the per-member forecasts in its backtest.
6. **Metrics.**
   - **RMSSE** is primary: squared error scaled by the in-sample naive one-step squared error, counted from the first non-zero week, as in M5.
   - **MASE** uses the same scale with absolute errors.
   - **Scaled bias** is Σ(ŷ − y)/H divided by the in-sample mean |yₜ − yₜ₋₁|.
   - Series without a scale are counted and listed, never dropped silently.
   - Aggregates are series-weighted per class, as the gate uses them.
   - **MAPE is not used.**
   - **Storage:** `benchmark_result` (gains `bias`) per model version × method × class; `backtest_series` per series × method; `backtest_point` only for the demo's showcase series.
7. **Forecast, interval, safety stock and reorder point.**
   - **Forecast:** each run produces per hub × part 12 weekly quantities (base, maintenance and total).
   - **Interval:** an 80 % interval from the 10 % and 90 % quantiles of the selected method's backtest errors, per class and horizon band (1–4, 5–8, 9–12), floored at zero.
   - **σ:** the series' backtest RMSE of one-week-ahead errors, never below its class median.
   - **L:** in weeks, the primary supplier's lead time, else the default (ADR 0030).
   - **Policy:** `forecast.planning_policy` holds the service level (default 95 %, z = 1.645), the review period R (1 week) and the horizon.
   - **Formulas:** **SS = z · σ · √(L + R)** and **ROP = d̄ · L + SS**, with d̄ the mean weekly total forecast over L. With R = 0 these are the formulas of STAGE_7_PLAN section 8. The independence assumption behind √(L + R) is stated and checked by the fill-rate check on the holdout.
8. **The NFR08 decomposition over the cover period R + L.**

   | Driver | Definition |
   |---|---|
   | (a) base | base forecast over R |
   | (b) maintenance | projected kit demand over R + L, plus the unreserved quantity of open orders |
   | (c) lead-time buffer | base forecast over L |
   | (d) safety stock | z · σ · √(L + R) |

   - **Net position** = available + in transit − (a + b + c + d), as the existing CHECK requires.
   - **The engine** is pure C#:
     - a shortage is ⌈−net⌉;
     - a **transfer** comes from a donor whose available stock exceeds its own (a + b + c + d), over a route of at most 24 hours, the cheapest first;
     - otherwise a **purchase** goes to the primary supplier, rounded up to MOQ and pack size, at an estimated cost from the copy;
     - with no primary supplier, the purchase is flagged "no supplier" and kept.
   - **Stored and shown:** every proposal records its drivers, inputs, run, model version, method, class, σ, z, L and its source, pooling group, and route or supplier terms.
   - **Safety stock:** a level the planner set (marked "set by planner") wins; otherwise the engine uses the computed safety stock. `max_stock_qty` caps the order-up-to level whenever it is set (see the amendment). Inventory validates its own level when a transfer arrives (SS201).
9. **Decisions are brand-scoped and travel as events.**
   - **API:** accept, override (quantity and reason) and reject need `Forecasting.Recommendation.Decide` and the part's brand in the user's brand scope, unless the user holds `DecideAnyBrand`.
   - **Database twin:** `forecast.record_recommendation_decision` (SECURITY DEFINER) checks the same through `util.require_permission` and `util.require_brand_scope`, with the brand taken from `part_snapshot`. It writes the decision and the outbox row in one transaction.
   - **Transfer flow:**
     1. Accept or override writes `TransferRequested`, carrying the decision (ADR 0024: Inventory's consumer acts as the user for attribution only).
     2. Inventory creates and approves the transfer.
     3. It answers `TransferApproved`, or `TransferRejected` on SS200/SS201, and the recommendation then returns to open.
     4. Inventory writes `TransferCancelled` from now on.
   - **Purchase flow:** `PurchaseRequested` goes to Procurement, which adds a line to the consolidated draft order of the supplier and hub. It answers **`PurchaseRequestAnswered`** (accepted with the order, or rejected with code and message). This one event replaces the two planned in MODULE_MAPPING 3.4.
   - **"Awaiting fulfilment"** is an accepted recommendation without a document id yet: a label, not a status.
   - **Removed:** `forecast.decide_recommendation`, `forecast.fn_stock_position` and the transitional `forecast.v_recommendation_explained`. A local view over `part_snapshot` and `warehouse_copy` replaces the last one.
10. **NFR02 is the forecast run, timed per phase.**
    - The run covers reading the inputs, features, inference, intervals, safety stock and reorder point, recommendations and writing. Training and the backtest are a separate weekly job.
    - Budgets: ≤ 6 s at 2,000 SKUs (CI asserts ≤ 15 s for runner noise) and ≤ 60 s at 20,000 SKUs. The 20,000 figure is measured by a manual CI job now, and on a Container Apps job of B2s size in stage 10.
    - Every run records `forecast_run.timings` and the histogram `smartspare.forecast.run.duration`.

## Consequences

- **Subscriptions.** Forecasting gains 10, Inventory 2, Fleet 1 and Procurement 1: 42 of the 45 the broker budget allows (`TopologyBoundaryTests`); 43 with the planned-kit backfill of amendment 2. Folding the routes, the brand id and the purchase answer into existing or single events is what keeps it under the limit.
- **Jobs.** The new jobs (`forecasting.train`, `forecasting.forecast-run`, `inventory.demand-publish`) run through `JobRunner`; as built, the demand keys travel with `inventory.demand-publish` (no `inventory.demand-key-publish`), and the jobs added later (`forecasting.tune`, `forecasting.run-pending`, `forecasting.maintenance-backtest`, `forecasting.planning-snapshot`, `fleet.planned-kit-publish`, `procurement.lead-time-publish`) are listed in docs/operations/FORECASTING_JOBS.md. Their Container Apps cron entries belong to the first deployment (#85).
- **Copy size.** The demand copy holds about 190,000 rows at 2,000 SKUs and about 1.9 million at 20,000. The backfill is 728 events (7 hubs × 104 weeks).
- **Packages and image.** ML.NET enters as `Microsoft.ML` and `Microsoft.ML.FastTree` only, inside Forecasting (`EvolvabilityTests`). Without SSA, the image needs no Intel MKL.
- **Results.** The thesis gets the same figures the system uses: per class and method, selected against single, pooled against per part, and the ML gain against the best of the BA's five. KPI-02 is reported whatever the result. A class in which the model does not pass the gate is a finding, not a failure.
- **Demo data.** T001 stops writing ML outputs. The demo's forecasts and recommendations come from the pipeline after loading (STAGE_8_PLAN section 8).
- **Breaking changes.** Removing the transitional SQL objects and changing `demand_forecast` and `recommendation` are listed in CHANGELOG under "Breaking changes" by the PRs that make them.

## Considered and rejected

- **Contracts queries for the job and the run** (an amendment of ADR 0029). It is less work, but the weekly run would depend on Inventory, Fleet and Reporting being awake under scale to zero, and it would reverse a rule made four days earlier.
- **Copying stock and open orders movement by movement.** It is too chatty for the broker's monthly message budget (ADR 0017 §5) and still needs a point-in-time view for explanations.
- **Pooling in Inventory before publishing.** A link change would then require republishing the history, which works against ADR 0027's "links are used at forecast time only".
- **Maintenance as a model feature.** Without a pre-go-live due list, the feature would be zero in almost every training row.
- **Recursive multi-step forecasting.** Feeding predictions back as lags compounds error on zero-heavy series.
- **SSA** (`ForecastBySsa`). It is weak on intermittent series and brings the Intel MKL dependency.
- **One method per demand class only.** The owner asked for evidence per part. The class remains the fallback for short histories and the unit of the promotion gate.
- **A materialized demand key** (#218). The views measure 4–6 ms at 2,000 and 65–80 ms at 20,000 parts.

## Amendment (product owner, 2 December 2026)

STAGE_8_PLAN 14.2 changes two decisions before the first SQL of stage 8:

1. **Decision 2, the base series.** The original text trained the base on non-service demand only (`ISSUE_SALE` and `HISTORICAL_DEMAND`), so repair demand was dropped with the planned kits. Now only **planned maintenance kits** are left out:
   - `ServiceOrderKitLine.PlannedQuantity` (additive) carries the part of a completed line that the plan's kit prescribes: at most the kit's quantity of the part, 0 for a repair order and for parts added beyond the kit; quantities already issued count as planned first;
   - Inventory keeps it per line (`inventory.service_line_plan`) and splits a week's demand into `sale_qty`, `repair_qty` and `planned_kit_qty` (`DemandWeekChanged`, `forecast.demand_week_copy`);
   - the base series is sale + repair; planned kits come from the maintenance projection.
2. **Decision 8, safety stock.** The original text used the computed safety stock in the engine and kept Inventory's configured level for its donor rule only. Now **the planner's manual level wins**:
   - `inventory.warehouse_part` gains a "set by planner" marker (who, when), set whenever a planner saves the level; a "Revert to computed" action clears it, with the same permission as saving the level, audited, in the API and the database;
   - the levels (safety stock, maximum stock and the marker) reach Forecasting in `StockPositionsCaptured`;
   - marked → the manual safety stock; unmarked → z · σ · √(L + R); `max_stock_qty` caps the order-up-to level whenever it is set;
   - the explanation names the level used, and by whom and when for a manual one.

   Publishing the computed value back to Inventory stays a future issue (#343).

## Amendment 2 (product owner, 2 December 2026, before 8c2)

STAGE_8_PLAN 12.1 (finding F1) and 14.3 change decision 2 again, before any training code:

1. **Planned kits of orders completed before PR 8c1 leave the series too.** An older `ServiceOrderCompleted` carries no share, so its planned kit had counted as repair demand, in the demo history as well. Now:
   - Fleet keeps the share on the line (`fleet.service_order_line.qty_planned`), set by a trigger when an order is completed, with `fleet.planned_kit_share`, the rule of `PlannedKitShare`;
   - the migration `PlannedKitBackfill` sets it for orders completed before (`fleet.backfill_planned_kit`, same rule: a kit is issued only on completion, so nothing was issued before it);
   - the manual job `fleet.planned-kit-publish` sends the shares to Inventory as `PlannedKitSharesStated` (one more subscription, `inventory.planned-kit-shares`: 30 of 45 today, 43 planned for the stage), which records them and republishes the weeks of those issues;
   - `ServiceOrderKitLine.PlannedQuantity` becomes nullable: an older message reads as unknown, and Inventory records nothing for it rather than 0;
   - T001 records the share of every demo completion before the kit is issued.
2. **Limitation: `HISTORICAL_DEMAND` cannot be split.** The legacy ERP export has no order type, so any planned kits it contains stay in the statistical series, and for that period the maintenance projection may count them a second time. The demo data follows the stated assumption (decision 2: counter and field sales), so it is not affected; on real data the effect shows as positive scaled bias for kit parts over the legacy period, which the stored backtest reports per class. The thesis states the limitation.
3. **The maintenance projection is calibrated with an attach rate.** Not every due service becomes an order at the dealer (the customer services the machine elsewhere, or postpones it). Fleet computes, as of the snapshot, over the 52 weeks before it, per brand × machine type:
   - attach rate = completed planned orders / due events, capped at 1;
   - fallback to the overall rate when a group has fewer than 20 due events, and to 1 (uncalibrated) when the whole fleet has fewer than 20;
   - projection = due occurrences × kit × attach rate. `MaintenanceDemandCaptured` lines carry the uncalibrated quantity and the rate, so both variants are known; open orders keep rate 1.

   The projection is backtested with and without the rate on the same rolling origins as the base (planned kits of the demand copy as actuals), and both figures are stored for the thesis.

## Amendment 3 (product owner, 2 December 2026): the university's ML assessment criteria

STAGE_8_PLAN section 15 maps the criteria to PRs. It changes these decisions:

1. **Hyperparameters are searched, not fixed.** The starting values of decision 4 (300 trees, 31 leaves, at least 20 examples per leaf, learning rate 0.05, Tweedie index 1.5, seed 2026) become trial 0 of a seeded random search of 24 trials on the validation origins 1–6. The chosen set and every trial are stored with the model; the search never sees the test origins.
2. **Train / validation / test.** Origins 1–6 are the validation set: hyperparameter search, method selection per series, promotion per class through `promote_model` (the gate on the served policy through `promote_policy` since amendment 6), and the ablations. Origins 7–8 are the held-out test set, used for reporting only. (Decision 4 had promotion scored on origins 7–8; it now runs on validation so the test set stays untouched.)
3. **Every model is reproducible and explained:** git commit, data-snapshot hash and seed on `ml_model_version`; Permutation Feature Importance and a learning curve per trained model.
4. **Experiment tracking** mirrors each training run to MLflow through its REST API where a tracking URL is configured (the AppHost, the evaluation CI job); the database record stays the source of truth, so production needs no MLflow service.
5. **Real data.** The same pipeline runs, frequency-aware (monthly, period 12), on the public Car Parts dataset (Zenodo, doi:10.5281/zenodo.4656022), fetched by a script and not stored in the repository unless its licence allows; its results are reported next to the synthetic data's.

## Amendment 4 (product owner, 2 December 2026, before 8f1): reproducibility, CI cost, model storage

1. **Reproducible training.** FastTree can build different trees from the same data and seed when it trains on several
   threads. Every model that is stored or reported trains **single-threaded** (`NumberOfThreads = 1`) with the seed of
   `MLContext` and of the trainer, and the rows enter training in a fixed order (series key, then week). The model's hash
   is the SHA-256 over the names and contents of the entries of the saved model, in name order, not over the zip container,
   whose timestamps change. A test trains twice on the same data and seed and requires the same model hash and the same
   metrics.
2. **CI cost.** Unit and integration tests train on a small slice (a few dozen synthetic series). The full backtest
   (2,000 SKUs, 8 origins) runs as **its own CI job** with a time budget, after loading T001 at 2,000 SKUs as the date
   check does, and uploads its results as an artefact. It never runs on a developer's machine.
3. **Model storage: the database.** Container Apps have no persistent disk and scale to zero, so the model cannot live
   on a local file. The trained model (the ML.NET zip, a few MB) is stored in `forecast.ml_model_artifact`
   (`model_version_id`, `content bytea`, `sha256`, `size_bytes`, `created_at`), one row per trained model, next to its
   `ml_model_version` rows and the reproducibility record of amendment 3 (git commit, data-snapshot hash, seed). It is
   written in the training job's transaction with the version rows, so a model can never be registered without its file,
   and it is backed up and restored with the database (point-in-time restore). `IModelStore` stays the seam, with a
   database implementation; a file that fails its hash check is never loaded (15.8). Retention: the active model and the
   last five candidates per class keep their artefact; older ones are deleted by the training job. This replaces Blob
   Storage for model files (decision 4, the plan's 3.2): one durable store fewer to secure, configure and back up in
   stage 10, and the same behaviour in the single host, the services topology and CI.
4. **Pinned models** (owner, 2 December 2026). `ml_model_version` gains `is_pinned` with who and when. A pinned model's
   artefact is never deleted by the retention rule. Pinning and unpinning need `Forecasting.Model.Manage` (the
   model-management permission, introduced with the models endpoints in 8f1; also the permission to train on demand), in
   the API and in the database, and are audited. The models behind the figures of `docs/ml/ML_REPORT.md` are pinned, and
   the report lists their ids and model hashes, so every figure stays reproducible after later retraining.

## Amendment 5 (product owner, 3 December 2026, after 8g1b3): a frozen evaluation dataset

The demo dataset T001 dates everything from the day it is loaded (STAGE_7_PLAN 14.18), so the backtest's data, and with
them every figure, change from day to day: the 8g1b3 search chose a different set than 8f2b1 on a near tie (STAGE_8_PLAN
15.20). A figure in the thesis must reproduce exactly on any later run, so the figures and the demo get separate datasets.

1. **Evaluation dataset E1**, the source of every figure in `docs/ml/ML_REPORT.md` and the thesis: the validation table,
   the hyperparameter search, the ablations, the importance tables and the final test (8l1). It is what the training reads,
   exported once: Forecasting's `demand_week_copy`, `demand_key_copy` (with its revision), `warehouse_copy` and
   `part_snapshot` after T001 at 2,000 SKUs was loaded with the database clock at **2026-12-04** (`tools/eval_dataset.sh`,
   the date check's faketime image) and the copies filled as the consumers fill them. The files are sorted, gzipped without
   timestamps and committed under `db/evaluation/E1/` with a SHA-256 manifest and a dataset card (what it is, the as-of
   date, the generating commit, row and series counts, columns and formats; synthetic, no personal data, no licence
   question). **It is never regenerated**: a different dataset is E2, with its own card and figures.
2. **Loading**: `tools/ml_backtest.sh` verifies every file against the manifest and refuses a changed one, loads E1 into a
   freshly migrated database (the demand-key revision restored, so the data hash of amendment 3 is the recorded one), and
   the training and search run with their clock fixed at the as-of date, so the window is the same on every run.
3. **Reproduction check**: the tables the report quotes are recorded next to E1 (`db/evaluation/E1/results/`). The CI job
   "Forecast backtest at 2,000 SKUs" trains on E1 on every pull request, which is also the guard against a broken
   training, and fails on any difference in a reported figure or in the data hash; "Hyperparameter search at 2,000 SKUs"
   does the same for the trial table when it runs. The model file's hash is recorded and printed as well. When E1 or its
   recorded results are missing, the job writes them as an artefact and fails, asking for them to be committed: that is
   how they are produced once, in CI. A deliberate change of a recorded figure (a fixed defect) updates the recorded files
   in the same pull request, and the report says so (amendment 3's rule for the final test).
4. **The demo dataset** stays relative to the load day, for the application only (the refresh, the date checks). Training
   on it is a **smoke and robustness check**: it must train and score every class within a sane band (validation RMSSE
   between 0.3 and 1.5), and it runs weekly and on demand. No figure in the report or the thesis comes from it.

## Amendment 6 (product owner, 4 December 2026, before 8g2b and before the test set is opened): the gate judges what is served

Decisions 4 and 5 said that the model serves only the classes where it passed the 10 % gate, and that only those classes offer
it as a candidate. But what a class serves is the per-series choice: each series uses the method that won its own validation
origins, and on E1 the model is part of that choice for 59 % of the series, mostly through the TSB + model mean, while the
standalone model passes the gate in no class. Gating the standalone model therefore judged something that is never served on
its own. From now on the gate judges the served policy.

1. **The policy is scored without selection optimism.** Each series chooses its method on validation origins 1-4 (a series
   too short to choose takes its class's best there, as before); that choice is scored on validation origins 5-6. The class's
   policy RMSSE is the series-weighted mean on 5-6, compared with the best of the BA's five benchmarks on the same origins at
   the unchanged threshold: at least 10 % lower. The test origins 7-8 are never used.
2. **What is served.** A class that passes serves each series' own choice on origins 1-6 (the model, the TSB + model mean or a
   baseline). A class that fails serves each series' best of the eight baselines on origins 1-6 (`backtest_series.fallback_method`),
   never the model.
3. **The database decides.** `forecast.promote_policy` reads the stored policy score (`forecast.policy_gate`) and the nested
   benchmark rows (`benchmark_result.origin_set = 'nested'`) and activates or rejects the class version.
   `forecast.promote_model`, the standalone model's gate, is kept and its result is recorded for information
   (`policy_gate.model_passed`).
4. **Limitation.** The honest score rests on two origins of 12 weeks each per series. It is reported with the number of series
   scored per class next to each result, and a class under 30 series is marked as a small sample (amendment 3).
5. **Nothing else changes.** E1, the frozen configuration, the threshold, the BA's five benchmarks and the pre-registered
   hypotheses H1 and H2 are unchanged; this is a change of what the gate judges, made before the test set is opened (8l1).
   The thesis framing follows the result: where the policy passes, the system serves the model through the per-series choice
   in those classes; where it fails, the gate correctly withholds the model, and the report states the share it would serve.

## Amendment 7 (product owner, 4 December 2026, before the test origins 7–8 are scored): test-period data in the choices

Finding F11 (STAGE_8_PLAN 12.1, 15.25, 15.26; ML_REPORT 3.3): the demand class was computed once over all 104 weeks, test
weeks included; weeks 102–103 of E1 are censored live sales from a different generator; and the validation targets reach week
95, so test weeks 88–95 were already validation targets. Decided and dated here before any code of the fix runs and before
the test origins are scored. E1, its hashes, the frozen configuration, the 10 % threshold, the BA's five benchmarks and the
hypotheses H1 and H2 do not change.

1. **The demand class at each origin** (PR 8g2q1). A class is computed only from the weeks before the moment it is used at:
   - **R1, the model feature.** At each origin every training and forecast row uses the class computed from the weeks before
     that origin; a series without demand yet has the class "NONE".
   - **R2, grouping of what is scored.** Every evaluation groups series by their class as of its first scored origin: the
     validation tables (per class and method, per origin, the ablation, the search's scores and feature importance), the
     method choice on origins 1–6 and its class-best fallback as of origin 1 (week 64); the nested gate (its choice on 1–4,
     the class-best fallback inside it and its score on 5–6) as of origin 5 (week 80); the test tables and H1/H2 as of
     origin 7 (week 88). Series without demand before that origin form a "no history" group: counted and reported, in no
     class's figure, and when they need a fallback they take the best method across all classes.
   - **R3, serving.** The forecast run and the final model keep the class from the whole window, which at run time is the
     past. So does everything that describes serving: the class a series is registered and served under
     (`backtest_series`, the version per class), its stored choice and σ, the interval calibration and the ML share. The gate
     result of class X (R2 grouping) decides the serving version of class X.

   Validation figures move. 8g2q1 re-records E1's results (`db/evaluation/E1/results/`) and ML_REPORT reports the old and new
   values side by side; E1 itself does not change.
2. **H2a's reference** is the mean's E1 validation bias per class **as re-recorded by 8g2q1**, frozen in ML_REPORT 3.1 in the
   8g2q1 pull request, before 8l1: **−0.139 intermittent, +0.010 lumpy** (validation, classes as of origin 1,
   `db/evaluation/E1/results/FullBacktest/backtest.csv`). The values written on 2 December (−0.022 intermittent, −0.171 lumpy, demo data) and on
   4 December (−0.095, −0.187, E1 before F11) stay visible with their labels. *Frozen again by amendment 8 on the final
   configuration (trial 21): −0.259 intermittent, −0.018 lumpy (ML_REPORT 3.1); the values above are kept for the record.*
3. **Weeks 102–103 are not scored** (PR 8g2q2). They are stock-capped sales after go-live, drawn without the seasonal weight:
   censored demand from a different generator, and the evaluation is of demand. They are left out of scoring at every origin
   and for every method (the model, the TSB + model mean, every baseline and the BA benchmarks): origin 7 is scored in full,
   origin 8 on its first 10 weeks. They lie in no validation horizon and in no training history of an origin. **Sensitivity,
   pre-registered:** 8l1 reports H1 and H2 with and without the exclusion side by side; the exclusion is primary.
4. **The overlap of validation and test weeks.** Each series chose its method on errors that include weeks 84–95 (origins 5
   and 6), and the test scores weeks 88–103, so weeks 88–95 favour exactly what H1 tests; inside the nested gate, the choice on
   origins 1–4 uses weeks up to 87 and the score on origins 5–6 covers weeks 80–95, so weeks 80–87 overlap the same way.
   - **The gate:** disclosed. The overlap can only make the per-series policy look better than it is; the benchmark it is
     compared with is the best of five on the same origins (KPI-02's rule, a small optimism in the benchmark's favour, far
     below the 10 % margin). Since the policy still fails the gate, the conclusion holds.
   - **H1, a clean-weeks check** (built in 8g2q2 with the same scoring mask as point 3): H1 is also scored on the test weeks
     that were never a validation target, weeks 96–101 (origin 7's steps 9–12, origin 8's steps 5–10). A result in favour of
     the per-series choice counts as **supported only if it also holds on the clean weeks**; otherwise it is reported as not
     robust to the overlap. A result against the per-series choice stands as it is. The clean-weeks series counts are
     reported per class.

## Amendment 8 (product owner, 5 December 2026, before the test origins 7–8 are scored): a numerical defect, and the configuration chosen without it

Finding F12 (STAGE_8_PLAN 12.1, 15.27, 15.28, 15.29). Decided before the test origins are opened; E1, the threshold, the
benchmarks and the hypotheses H1 and H2 do not change.

1. **The defect.** FastTreeTweedie sets the output of a leaf whose rows all have zero demand to log(0) = −∞, clamped to
   −`MaximumTreeOutput`, ML.NET's default 100. The scores of such rows fell by 100 a round until the Tweedie gradient's
   exp((1 − p)·s) overflowed; with a zero label the gradient became 0 · ∞ = NaN, the root split's gain NaN, and FastTree grew no
   further tree (`LeastSquaresRegressionTreeLearner.FitTargets`), every later round seeing the same scores.
2. **The evidence** (E1, origin 6, the backtest CI job's `tree-stop.md`): the lowest score fell from −702 to −802 to −902 over
   rounds 125–132; at round 132 one row's exp((1 − p)·s) overflowed and its gradient was NaN; ML.NET logged "19 of the boosting
   iterations failed to grow a tree"; without that row the best root split still gained 39.7, so it was not convergence. The
   models of origins 1–4 had stopped at 86, 103, 119 and 115 trees of 150, origin 6 at 131.
3. **The fix.** `MaximumTreeOutput` = 1: a score moves at most one unit a tree, so trees × 1 × max(|1 − p|, |2 − p|) stays below
   exp's overflow (709.8) for every set the search can draw (at most 540), and training refuses a set that could overflow. With
   it every origin and the final model train all their trees, and the lowest score at rounds 125–132 is about −25.
4. **The earlier searches were distorted by it.** Trials with many trees and a slow learning rate stopped early or failed, so
   the search favoured few fast trees. The same 24 seeded trials on E1 before and after the fix (validation RMSSE, rank):

   | Trial | Trees | Leaves | Min per leaf | Learning rate | Tweedie power | Before the fix | After the fix |
   |---:|---:|---:|---:|---:|---:|---:|---:|
   | 21 | 500 | 64 | 40 | 0.0655 | 1.86 | 0.6859 (12th) | **0.6390 (1st)** |
   | 17 | 600 | 43 | 48 | 0.0288 | 1.86 | 0.7970 (23rd) | 0.6510 (2nd) |
   | 10 | 600 | 43 | 14 | 0.0237 | 1.90 | 0.8460 (24th) | 0.6519 (3rd) |
   | 11 | 500 | 55 | 6 | 0.0347 | 1.79 | 0.7883 (22nd) | 0.6530 (4th) |
   | 1 | 150 | 24 | 47 | 0.197 | 1.83 | 0.6669 (1st) | 0.6601 (5th) |
   | 0 | 300 | 31 | 20 | 0.05 | 1.50 | 0.6859 (11th) | 0.6767 (10th) |

5. **The configuration is trial 21** (500 trees, 64 leaves, at least 40 examples per leaf, learning rate 0.0655, Tweedie power
   1.86, seed 2026), the lowest validation RMSSE of the search without the defect. The choice is made on the validation origins
   only, by the rule fixed before any result (STAGE_8_PLAN 15.1), which 15.15 allows: the frozen configuration changed because
   a defect was fixed, not because of a test result. Every E1 result is re-recorded with it, and H2a's reference is frozen
   again on the trial-21 figures (ML_REPORT 3.1, with the earlier values kept).

## Amendment 9 (product owner, 7 December 2026, before the test origins 7–8 are opened): the H1 comparison

Two elements of H1 were open when 8l1 checked the pre-registration against the code (STAGE_8_PLAN 15.38). Decided and dated
here before any test figure exists: E1's recorded results hold validation rows only and no code has read a test row. E1, the
frozen configuration (trial 21), the origins, the scoring masks of amendment 7, the threshold, the BA's five benchmarks and the
hypotheses H1 and H2 do not change.

1. **The best single method per class (primary).** The class → method mapping is the one chosen on the validation origins as
   recorded (amendment 7 R2: series grouped by their class as of origin 1). It is applied to each test series by the series'
   class **as of origin 7**, the same way serving classifies a series at run time (R3). Within each reported class every
   series is therefore compared with that class's method. A series with no history at origin 7 uses R2's "no history" rule
   (the best method across all classes).
2. **Sensitivity, pre-registered:** the method taken by each series' class as of origin 1 (the class under which the mapping
   was chosen), reported beside the primary with the same tables and intervals. The primary is judged; the sensitivity is
   reported.
3. **Δ₁ excludes the "no history" group** (H1 and H1b); the group is reported beside them with its count. H1a is per class,
   so it never contained the group.
4. **Readings recorded before the run** (owner, 7 December 2026, after the evaluator was built and before any test figure
   exists): H2 has three outcomes per judged class: *supported* if both 95 % intervals (against TSB and against SES) lie
   entirely below 0, *contradicted* if any interval lies entirely above 0, otherwise *inconclusive*; the per-class verdicts
   and the overall one are reported (overall: supported if supported in both judged classes, contradicted if contradicted in
   either, otherwise inconclusive; the overall rule confirmed by the owner on 7 December 2026 before the test origins were
   opened). The clean-weeks rule of amendment 7 point 4 applies to H1, H1a and H1b alike. The single run: CI run
   47865185043 (7 December 2026), results in ML_REPORT 7.1.

## Amendment 10 (product owner, 8 December 2026, before the first run on Car Parts): the real-data protocol

8l2 checks the pipeline on real data: the public Car Parts dataset (`db/evaluation/CarParts`, CC BY 4.0, doi:10.5281/zenodo.4656022).
It is an **external-validity check, never a tuning target**. This protocol is written down before the first run, and after
that run nothing changes; later CI runs only reproduce the recorded figures exactly. A fault found by the run is fixed, the
whole run is repeated, and the report says so.

1. **Data.**
   - The committed archive, checked against its SHA-256: 2,674 monthly series, 51 months from January 1998.
   - **Primary:** the 2,509 series without a missing month.
   - **Sensitivity:** all 2,674, with a missing month as 0 (the archive's own "without missing values" version).
2. **Configuration, frozen:**
   - trial 21's settings (`FastTreeSettings.Chosen`, maximum tree output 1, seed 2026);
   - every feature group but the agricultural calendar, which is weekly and Lithuanian. Hub, brand and category are constant
     because Car Parts has none, so they carry no information;
   - the season position counts 12 months from January.

   No hyperparameter search, ablation or other choice is made on Car Parts.
3. **Design** (`BacktestDesign.Monthly`):
   - origins at months 25, 27, …, 39 (from 0), horizon 12, seasonal period 12;
   - origins 1–6 are validation and choose each series' method (a short series takes its class's best), as on E1;
   - origins 7–8 report;
   - every month is scored.
4. **What is reported,** descriptively. H1 and H2 were judged once, on E1 (amendment 9); on Car Parts nothing is judged.
   1. The class mix: over the whole series, as of origin 1 and as of origin 7.
   2. RMSSE, MASE and scaled bias per class and method on validation and on test, for the eight baselines, FastTree and the
      TSB + model mean.
   3. The gate on the served policy, nested on validation 1–4 / 5–6: each class's improvement over the best of the BA's
      benchmarks, and whether the 10 % threshold is met.
   4. The share of series whose chosen method uses the model.
   5. Per-series choice against the best single method per class (the validation table by the class as of origin 1, applied
      by the class as of origin 7), on test. Δ₁ with the paired bootstrap of amendment 9 (10,000 resamples, seed 2026, 95 %
      percentile), for all classes, per class and on the model-served series, on every test month and on the clean months
      47–50 (which no validation origin forecast).
   6. The TSB + model mean's scaled test bias against TSB and SES per class, with the same intervals.
5. **Sensitivities:**
   - the zero-filled data: items 1, 2 and 5 (all classes);
   - **exceptional-demand cleaning** (US08 on real outliers, owner, 7 December 2026). In the history before each origin, a
     month whose demand exceeds the mean + 3 σ of the series' months with demand is removed (set to 0), when the series has
     at least 8 such months: the rule of `inventory.find_exceptional_demand_candidates`, with a month as the demand line.
     It applies to every method's history and the model's training. Scores use the raw actuals and the raw history's scale.
     Reported: each class and method's validation and test RMSSE with and without cleaning, and the count of months removed.
6. **The cross-check** with the owner's earlier single-holdout analysis (`carparts_analysis.py`, STAGE_8_PLAN 8l2) is not
   possible here: the script is not in the repository. The class mix and the baselines' figures can be compared with it when
   it is provided.
