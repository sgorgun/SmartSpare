# SmartSpare — Machine learning: short report

**Student:** Sergei Gorgun, group 22-LR-CS
**Diploma topic:** System for Agricultural Machinery Maintenance Planning and Spare Parts Demand Forecasting Using Machine Learning
**Repository:** https://github.com/sgorgun/SmartSpare (public, full commit history)
**Full report:** [docs/ml/ML_REPORT.md](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/ML_REPORT.md)

This is the current version of the short report sent for the ML review on 4 December 2026. The ML stage is finished:
released as v0.8.0 on 8 December 2026 and completed with the review's corrections on 20 December 2026. Every status below
is final and every figure is taken from `main`; what changed after the review is listed in
[CHANGES_AFTER_REVIEW.md](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/review/CHANGES_AFTER_REVIEW.md).

## 1. Task

For every hub × spare part, forecast the weekly demand for the next 12 weeks with an 80 % prediction interval. The forecast
drives safety stock, the reorder point and stock recommendations for the planner. Spare-parts demand is mostly intermittent:
75 % of the weeks in a hub × part series are zero. That shapes the choice of methods, metrics and model loss.

Demand that maintenance plans prescribe (planned service kits) is not forecast statistically. It is projected
deterministically from the fleet's maintenance plans and added to the forecast, so it is never counted twice.

## 2. Dataset

**Primary data: synthetic dealer data.** No real dealership data were available, so the application ships a reproducible
generator of a dealer's history ([`db/testdata/T001__demo_dataset.sql`](https://github.com/sgorgun/SmartSpare/blob/main/db/testdata/T001__demo_dataset.sql)). How it builds the data is described in ML_REPORT 2,
together with what it can and cannot teach a model (ML_REPORT 2.2). In short:
- 2,000 SKUs, 104 weeks of history;
- each series has its own random rate and order size;
- one seasonal curve acts on how often demand occurs;
- 10 % of the series go dead before go-live, and rare very large orders appear.

**Frozen evaluation dataset E1.** The generator's output depends on the date it runs, so a frozen copy is stored in the
repository ([`db/evaluation/E1/`](https://github.com/sgorgun/SmartSpare/tree/main/db/evaluation/E1)): gzip CSVs, SHA-256 manifests and a dataset card ([`db/evaluation/E1/README.md`](https://github.com/sgorgun/SmartSpare/blob/main/db/evaluation/E1/README.md)). Every
result comes from E1, and a CI job reproduces the recorded results and the model hash exactly.
- **190,284 weekly demand rows**, 7,230 hub × part pairs, 7 hubs, 2,032 parts.
- **7,219 series as the training reads them** (hub × demand key over the 104 complete weeks); 7,040 of them are scored by
  the gate and 7,117 by the final test. What each count counts:
  [ML_REPORT 2.1, "Series counts"](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/ML_REPORT.md#21-the-evaluation-dataset-e1).

**Real data: Car Parts.** The public Car Parts dataset (Monash Forecasting Archive, doi:10.5281/zenodo.4656022, CC BY 4.0) has
2,674 monthly series of a US car-parts retailer; the 2,509 without a missing month are the primary set. It is committed
unchanged with its SHA-256 and runs through the same pipeline with the frozen configuration (ML_REPORT 2.3 and 7.2).

**Split.** The evaluation is a rolling-origin backtest: 8 forecast origins 4 weeks apart, each with a 12-week horizon.
- Origins 1–6 are validation: method choice, hyperparameter search, feature importance, the gate.
- Origins 7–8 are the test set. They were opened once, on 7 December 2026, with pre-registered hypotheses (ML_REPORT 3.1).
- Look-ahead is excluded by design: features, demand classes and scaling use only the weeks before each origin (finding F11
  and its fix, ML_REPORT 3.3).

## 3. Preprocessing

| Step | What it does | Measured impact |
|---|---|---|
| Demand split | Each week's demand is split into sales, repairs and planned kits. Planned kits leave the statistical series (see 1). | Nil on E1 by construction: planned kits are 0.04 % of E1's units |
| Exceptional-demand cleaning | Very large one-off orders are flagged and removed from the training series. | Nil on E1 by construction; on Car Parts' real outliers it removes 171 months and changes every method's test RMSSE by less than 3 % |
| Pooling by demand key | Interchangeable parts and supersession chains are pooled into one series, then split back to parts. | E1 has one non-trivial key (2 series merge) |
| Demand classification | Each series is classified by the Syntetos–Boylan scheme (smooth, erratic, intermittent, lumpy) from its past only. | Fixes the look-ahead of finding F11 |
| Feature extraction | Lags, rolling means and non-zero rates over recent and 52-week windows, weeks since the last demand, mean order size, seasonal position, peer demand, horizon, and category, brand and hub. | Ablation: each added group changes RMSSE by at most 1.3 %; peer demand helps most |
| Scaling and encoding | Trees need no scaling; the metrics are scaled per series (RMSSE, MASE). Categories are one-hot encoded. | FastTree's own categorical splits measured as a variant: 0.4–0.8 % lower RMSSE |
| Feature selection | The five lowest-importance features dropped, as a variant. | −0.4 % to +0.3 %: they carry no measurable information |

The tables are in ML_REPORT 6.

## 4. Model and methods

- **ML model:** ML.NET FastTree regression with Tweedie loss, which suits zero-inflated demand. Training is seeded (seed 2026)
  and single-threaded for reproducibility.
- **Hyperparameters:** a seeded random search of 24 trials over trees, leaves, minimum leaf size, learning rate and Tweedie
  power, scored on validation origins 1–6. **The final configuration is trial 21: 500 trees, 64 leaves, at least 40 examples
  per leaf, learning rate 0.0655, Tweedie power 1.86** (validation RMSSE 0.6390 against 0.6767 for ADR 0034's starting set).
  Every trial and the learning curve are stored ([`db/evaluation/E1/results/HyperparameterSearch/`](https://github.com/sgorgun/SmartSpare/tree/main/db/evaluation/E1/results/HyperparameterSearch)). The set sent on 4
  December (150 trees, 24 leaves, learning rate 0.197, Tweedie power 1.83, trial 1) was chosen by searches that a numerical
  defect distorted: FastTree stopped growing trees when a Tweedie gradient overflowed (finding F12, fixed on 5 December by a
  maximum tree output of 1; ADR 0034 amendment 8).
- **Baselines (8):** zero, naive, seasonal naive, moving average, SES, Croston, SBA and TSB.
- **Combination:** the mean of the TSB and model forecasts.
- **Per-series choice:** each series is served by the method that did best on its own validation history.
- **Promotion gate:** the served policy must beat the strongest benchmark by at least 10 % RMSSE, scored with nested
  selection (choose on origins 1–4, score on 5–6).
- **Explainability:** permutation feature importance, single and grouped, as figures; and a local explanation of each forecast
  with ML.NET's feature contributions, a tree-path attribution related to SHAP values (ML_REPORT 8).
- **Experiment tracking:** MLflow 3.18.0; a CI workflow trains trial 0 and trial 21 on E1 into MLflow, with screenshots of the
  runs and their comparison ([`docs/ml/figures/mlflow/`](https://github.com/sgorgun/SmartSpare/tree/main/docs/ml/figures/mlflow)).
- **Reproducibility:** each model is stored in the database with its git commit, data hash and seed; the same three give the
  same model hash, which CI compares.

**Result (E1).**
- **Validation, the gate:** the per-series policy lies between −1.8 % and +1.5 % of the best benchmark (1.5 % better in the
  intermittent class, 0.2–1.8 % worse in the others), far from the 10 % the gate requires, so the gate keeps the statistical
  methods in service. If promoted, the policy would serve 58.4 % of the series with the model or the combination.
- **Why the margin is small:** the only signal in the synthetic data beyond each series' own history is one seasonal curve
  (ML_REPORT 2.2).
- **The final test** on the held-out origins 7–8 (run once, 7 December 2026, CI run [47865185043](https://github.com/sgorgun/SmartSpare/actions/runs/47865185043)):
  - H1, per-series choice against one method per class: inconclusive, Δ RMSSE −0.0017 [−0.0036, +0.0005];
  - H1a: supported in the intermittent class, inconclusive in lumpy; H1b, the series the model serves: supported; each by
    less than 1 % of RMSSE, consistent with the gate withholding the model;
  - H2, the combination's lower bias: contradicted overall (higher in intermittent, lower in lumpy); H2a supported.
- **Car Parts, real data** (CI run [47963025574](https://github.com/sgorgun/SmartSpare/actions/runs/47963025574)): the standalone model is the most accurate method on test in every class (intermittent RMSSE
  0.623 against 0.643 for the zero forecast); the served policy beats the best benchmark by 3.1 % to just under 10 % on
  validation, so the gate still promotes no class.

## 5. Usage guide

1. **Install and run:** follow README → *Quick start (application)*. The prerequisites are the .NET 10 SDK and Docker. The
   AppHost starts PostgreSQL, the host and MLflow; **Load demo data** loads the demo data and runs the pipeline itself. No
   secrets are stored in the repository; local settings use `dotnet user-secrets`. Step by step:
   [ML_REPORT 9.0](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/ML_REPORT.md#90-running-it).
2. **Live system:** <https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io> on Azure Container Apps, up on
   the review and defence days; sign in as a demo user (README → *Live system*).
3. **Sign in** as a demo planner: README → *Sign in as a demo user*.
4. **Train and forecast:** the weekly training and forecast-run jobs, how to start a run on demand, and what happens on failure
   are in [docs/operations/FORECASTING_JOBS.md](https://github.com/sgorgun/SmartSpare/blob/main/docs/operations/FORECASTING_JOBS.md).
5. **API:** forecasting endpoints (models, runs, "Try a series", recommendations, planning policy) are in the
   [API documentation](https://github.com/sgorgun/SmartSpare/blob/main/docs/api/README.md) and in the OpenAPI document. A run
   is started with a POST that answers 202 Accepted with the run's status URL (ADR 0035).
6. **Reproduce the evaluation:** the CI jobs *Forecast backtest at 2,000 SKUs* and *Hyperparameter search at 2,000 SKUs* rerun
   the evaluation on E1 and fail if any recorded figure changes ([`.github/workflows/ci.yml`](https://github.com/sgorgun/SmartSpare/blob/main/.github/workflows/ci.yml)).
7. **Operating on real data:** ML_REPORT 9.1.
