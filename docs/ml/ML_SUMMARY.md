# SmartSpare — Machine learning summary

A short overview of the machine-learning part of SmartSpare for reviewers. The full method, every figure and its source are in
[ML_REPORT.md](ML_REPORT.md); how each assessment criterion is met is in [ML_CRITERIA.md](ML_CRITERIA.md). For the ML review: the
current [short report](review/ML_SHORT_REPORT.md) and [criteria map](review/ML_CRITERIA_MAP.md), and
[what changed after the review](review/CHANGES_AFTER_REVIEW.md).

## What is predicted

For every hub × spare part, the weekly demand of the next 12 weeks, with an 80 % interval. Safety stock and the reorder point
follow from the forecast, its backtest error, the lead time and a service level, and the recommendations (transfers between
hubs, purchases) follow from those ([ML_REPORT 1](ML_REPORT.md#1-task)).

Spare-parts demand is mostly **intermittent**: three quarters of the weeks of a series are zero. Demand that maintenance plans
prescribe (the planned kits of service orders) is not forecast statistically: it is projected from the fleet's plans and added,
so it is never counted twice ([ADR 0034](../adr/0034-forecasting-pipeline.md), decision 2).

## Data

- **The frozen evaluation dataset E1** ([`db/evaluation/E1/`](../../db/evaluation/E1/README.md)): what the training reads,
  exported once from the synthetic demo data at 2,000 SKUs and committed with a SHA-256 manifest: 190,284 weekly demand rows,
  7,230 hub × part pairs, 7 hubs, 2,032 parts; the training reads 7,219 series from them, and what each count of series in
  the report counts is in [ML_REPORT 2.1, "Series counts"](ML_REPORT.md#21-the-evaluation-dataset-e1). Every figure of the report and the thesis comes from it, and CI fails when a
  recorded figure does not reproduce ([ADR 0034](../adr/0034-forecasting-pipeline.md), amendment 5).
- **Why synthetic:** a dealer's real ledger is confidential. The generator is described exactly as the code builds it, with
  what each feature can and cannot learn from it ([ML_REPORT 2 and 2.2](ML_REPORT.md#2-datasets)): one seasonal curve on demand
  occurrence is its only exogenous signal.
- **Real data:** the public Car Parts dataset (Monash Forecasting Archive, doi:10.5281/zenodo.4656022, 2,674 monthly series,
  2,509 without a missing month) runs through the same pipeline as a real-data check
  ([ML_REPORT 2.3](ML_REPORT.md#23-car-parts-real-data) and [7.2](ML_REPORT.md#72-car-parts-real-data-external-validity)).

## Methods

| Method | Role |
|---|---|
| Zero, naive, seasonal naive, MA(3), SES, Croston, SBA, TSB (pure C#) | Statistical baselines; the BA's five (zero, MA(3), SES, Croston, SBA) are the benchmark of the promotion gate |
| One global **ML.NET FastTree** regression with the **Tweedie** loss | The ML model: direct multi-horizon, over lag, rolling, calendar, category, hub, brand, demand-class and peer-demand features |
| The mean of TSB and the model | A combination, competing as one more method |

Each series uses the method that won its own backtest. **Hyperparameters** are chosen by a seeded random search of 24 trials
on the validation origins only, with every trial stored and its learning curve recorded. The final configuration is trial 21:
500 trees, 64 leaves, at least 40 examples per leaf, learning rate 0.0655, Tweedie power 1.86, seed 2026 (validation RMSSE
0.6390 against 0.6767 for ADR 0034's starting set); the reasoning is in [ML_REPORT 4](ML_REPORT.md#4-methods) and the trial
table in `db/evaluation/E1/results/HyperparameterSearch/trials.csv`.

## How it is evaluated

- **Rolling origin:** 8 origins 4 weeks apart, 12-week horizon; every method and the model are refit at every origin.
  Origins 1–6 are validation (search, choice, gate), origins 7–8 the held-out test, scored once
  ([ML_REPORT 3](ML_REPORT.md#3-evaluation-design-training-validation-and-test)).
- **Metrics that work with zeros:** RMSSE (primary), MASE and scaled bias; never MAPE ([ML_REPORT 5](ML_REPORT.md#5-metrics)).
- **The gate judges what would be served:** the per-series policy must beat the strongest benchmark by at least 10 % RMSSE,
  scored with nested selection (chosen on origins 1–4, scored on 5–6) and without look-ahead; otherwise the statistical methods
  stay in service ([ML_REPORT 3.2](ML_REPORT.md#32-the-gate-on-the-served-policy-adr-0034-amendment-6), ADR 0034 amendment 6).
- **Pre-registered final test:** two hypotheses (H1, per-series choice against the best single method per class; H2, bias
  stability) are written down before the test origins are opened and judged once, with paired bootstrap intervals
  ([ML_REPORT 3.1](ML_REPORT.md#31-the-pre-registered-final-test)).
- **No look-ahead and no censored weeks:** classes are computed only from the weeks before each origin, the censored go-live
  weeks of E1 are not scored, and the overlap of validation and test weeks gets its own clean-weeks check
  ([ML_REPORT 3.3](ML_REPORT.md#33-test-period-data-in-the-choices-finding-f11-found-and-resolved-before-the-final-test),
  ADR 0034 amendment 7).

## Results

The result is stated in [ML_REPORT 1.1](ML_REPORT.md#11-the-result-in-one-paragraph-final-configuration-trial-21)
with the per-class gate table in [ML_REPORT 3.2](ML_REPORT.md#32-the-gate-on-the-served-policy-adr-0034-amendment-6). In
short: on E1 the per-series policy lies between −1.8 % and +1.5 % of the strongest benchmark, far from the required 10 % in
every class, so the gate keeps the statistical methods in service, and the report says how much the model would serve if promoted and what the combination
gains in bias.

**The pre-registered final test** on E1's held-out origins 7–8 was run once on 7 December 2026 (CI run [47865185043](https://github.com/sgorgun/SmartSpare/actions/runs/47865185043); [ML_REPORT 7.1](ML_REPORT.md#71-the-final-test-on-e1-pre-registered-section-31)).
Verdicts by the pre-registered rules:
- **H1 (primary), per-series choice against the class's best single method, all classes:** inconclusive, Δ₁ −0.0017
  [−0.0036, +0.0005].
- **H1a:** supported in intermittent, Δ₁ −0.0026 [−0.0046, −0.0003], and also below 0 on the clean weeks; inconclusive
  in lumpy, +0.0006 [−0.0039, +0.0061].
- **H1b, the series the model serves:** supported, −0.0048 [−0.0055, −0.0042], and also below 0 on the clean weeks.
- **H2, the mean's bias against TSB and SES:** contradicted overall.
  - Intermittent: contradicted, +0.0389 [+0.0339, +0.0441] against TSB and +0.0576 [+0.0483, +0.0685] against SES.
  - Lumpy: supported, −0.0308 [−0.0383, −0.0237] and −0.0169 [−0.0317, −0.0034].
- **H2a:** supported in both classes (test bias −0.167 against −0.259; +0.044 against −0.018; tolerance ±0.10).

**Real data (Car Parts, 2,509 complete monthly series; ML_REPORT 7.2).** The protocol was fixed before the first run (ADR
0034 amendment 10), with the frozen configuration and no tuning; the results are descriptive.
- The standalone model is the most accurate method on test in every class (intermittent RMSSE 0.623 against 0.643 for the
  zero forecast).
- The served policy beats the best benchmark by 3.1 % (intermittent) to just under 10 % (smooth: at least 9.995 % and below
  the threshold; the CSV shows 0.1000) on validation, so the gate still promotes no class.
- "Model share 67.6 %" is the share of series whose own validation choice uses the model. Because no class passes the gate,
  production would serve every series its best baseline and the model none of them.
- Per-series choice beats one method per class by about 0.7 % of RMSSE on the complete series. This is **not robust to the
  missing-value treatment**: with missing months filled with 0, the sign flips on the clean months (Δ₁ +0.0091
  [+0.0050, +0.0133]), where one method per class is better.
- The combination's bias repeats E1's pattern: larger than TSB's and SES's in the intermittent class, smaller in the lumpy
  class.

## Explainability

- **Global:** permutation feature importance per class, per feature and per feature group
  ([figure](figures/importance.svg)): the series' own past (52-week mean, share of weeks with demand, weeks since demand)
  carries the model, peer demand is the one added group that matters.
- **Local:** ML.NET's feature contributions explain each single forecast ([figure](figures/contributions.svg)); a tree-path
  attribution related to SHAP values but not additive, chosen because it is native to ML.NET and deterministic
  ([ML_REPORT 8](ML_REPORT.md#8-explainability-data-bias-and-ethical-use)).

## Reproducibility and tracking

- Training is single-threaded and seeded; every model version records the git commit, the SHA-256 of its training data and
  the seed, and the same three give the same model hash ([ML_REPORT 4](ML_REPORT.md#4-methods), ADR 0034 amendment 4).
- Models are stored in the database with their hash and never loaded if it does not match.
- Every training is mirrored to **MLflow** where a tracking URL is configured
  ([FORECASTING_JOBS](../operations/FORECASTING_JOBS.md#experiment-tracking-mlflow)).
- CI trains on E1 on every pull request that can change training, on every push to `main` and nightly ("Forecast backtest
  at 2,000 SKUs"; the ablation and Car Parts on push and nightly), and reruns the search nightly and on demand
  ("Hyperparameter search at 2,000 SKUs"; a release needs a green run of it on the tagged commit). Both fail if a recorded
  figure does not reproduce; the backtest also compares the model hash. What runs when: [ML_CRITERIA, Max 4](ML_CRITERIA.md#maximum-requirements).

## How to run it

- **The application:** `dotnet run --project src/SmartSpare.AppHost` ([README, Quick start](../../README.md#quick-start-application));
  the forecasting jobs and how to rerun them are in [FORECASTING_JOBS.md](../operations/FORECASTING_JOBS.md).
- **The full backtest on E1:** `tools/ml_backtest.sh` (it runs in its own CI job; locally it needs Docker).
- **Step by step:** [ML_REPORT 9.0](ML_REPORT.md#90-running-it).
- **The API:** `GET /api/v1/forecasting/models`, `GET /api/v1/forecasting/models/{id}`, `POST /api/v1/forecasting/runs`,
  `GET /api/v1/forecasting/runs/{id}` ([API documentation](../api/README.md)).

## Limitations

- The evaluation data are synthetic, with one seasonal curve as their only exogenous signal ([ML_REPORT 2.2](ML_REPORT.md#22-what-the-synthetic-data-can-teach-a-model)).
- The gate's honest score rests on two 12-week origins per series; the erratic class is small and its figures are indicative.
- Real sales are censored when a part is out of stock; retraining on real data should exclude stock-out weeks
  ([ML_REPORT 9.1](ML_REPORT.md#91-operating-on-real-data), #406).
