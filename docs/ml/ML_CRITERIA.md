# SmartSpare — Machine learning assessment criteria

Each criterion of the university's machine-learning assessment, how SmartSpare meets it, where it is implemented and how to
check it. **Status:** *met* (built and checked in CI), *partly met* (what is missing is named), *planned* (the pull request of
the stage 8 plan that builds it, [STAGE_8_PLAN sections 12 and 15](../stage-8/STAGE_8_PLAN.md)).
This table is updated with every pull request that changes a row. An overview is in [ML_SUMMARY.md](ML_SUMMARY.md); the full
report in [ML_REPORT.md](ML_REPORT.md).

## Minimum requirements

| # | Criterion | Status | Where it is implemented | How to check |
|---|---|---|---|---|
| Min 1 | A modern ML method in a framework | met | ML.NET 6 FastTree with the Tweedie loss: `src/Modules/Forecasting/SmartSpare.Modules.Forecasting/Infrastructure/Ml/FastTreeModel.cs`; packages in `Directory.Packages.props` | `MlModelTests`; [ML_REPORT 4](ML_REPORT.md#4-methods) |
| Min 2 | Dataset of at least 1,000 records, train/validation/test split, source justified | met | E1: 190,284 weekly demand rows, 7,230 series ([`db/evaluation/E1/README.md`](../../db/evaluation/E1/README.md)); rolling-origin split, validation origins 1–6 and test origins 7–8 (`RollingOrigin.cs`, `BacktestDesign.Weekly`); why synthetic and what it contains: [ML_REPORT 2](ML_REPORT.md#2-datasets). The real Car Parts dataset is planned (8l2) | `EvaluationTests`; `tools/ml_backtest.sh` checks E1 against its SHA-256 manifest |
| Min 3 | Preprocessing (cleaning, scaling, encoding, feature extraction or selection) with its impact | partly met | Cleaning: exceptional demand flagged out (US08) and planned kits split from the series (ADR 0034 amendments 1–2); encoding: one-hot categories (`FastTreeModel`); feature extraction: `FeatureBuilder.cs`, `SeasonFeatures.cs`; no scaling, justified for trees ([ML_REPORT 4](ML_REPORT.md#4-methods)); impact of the feature groups measured by ablation (`db/evaluation/E1/results/FullBacktest/ablation.csv`). Missing: the measured impact of each cleaning step, of the encoding and of feature selection (15.12, planned 8l1) | the ablation in the CI job "Forecast backtest at 2,000 SKUs" |
| Min 4 | Hyperparameters explained, metrics, validation results, learning curves | met | Seeded random search of 24 trials on the validation origins (`HyperparameterSearch.cs`, `ModelTuner.cs`); RMSSE, MASE, bias (`Accuracy.cs`); validation results per class and method (`results/FullBacktest/backtest.csv`); learning curve with the trained tree counts (`results/HyperparameterSearch/curve.csv`); [ML_REPORT 4 and 5](ML_REPORT.md#4-methods) | CI jobs "Hyperparameter search at 2,000 SKUs" and "Forecast backtest at 2,000 SKUs"; `HyperparameterSearchTests` |
| Min 5 | An interface that accepts new input | partly met | The web application and API run the trained pipeline on the current data: forecast runs (`POST /api/v1/forecasting/runs`, `GET /api/v1/forecasting/runs/{id}`), models (`GET /api/v1/forecasting/models`). Missing: "try a series", a forecast for a demand history the user sends (`POST /api/v1/forecasting/predictions`, 15.11, planned 8g2d) | [API_DOCUMENTATION](../architecture/API_DOCUMENTATION.md); Scalar UI at `/scalar` |
| Min 6 | Structured logging of model input and output; runtime errors handled | partly met | One structured log record of the inputs and one of the outputs per training (`ModelTrainer` `LogInputs`, `LogOutputs`); a model file that is missing or fails its hash check is never loaded (`ModelArtifacts.cs`); a forecast run that fails ends as Failed with a plain-language error (ADR 0035). Missing: the run's input and output records, invalid input listed in `forecast.run_issue`, the fallback to baselines for a corrupt model (15.8, planned 8g2c) | `ModelTrainerTests`, `ForecastRunLifecycleTests` |
| Min 7 | Git history, installation and launch instructions | met | This repository; [README, Quick start](../../README.md#quick-start-application) | clone and run `dotnet run --project src/SmartSpare.AppHost` |
| Min 8 | A report with the dataset, architecture, preprocessing and usage | partly met | [ML_REPORT.md](ML_REPORT.md): task, datasets, evaluation design, methods and architecture, metrics, usage on real data. Missing: preprocessing with measured impact, results on test, explainability and ethics, future work (15.9, planned 8l1) | read the report's status table |

## Maximum requirements

| # | Criterion | Status | Where it is implemented | How to check |
|---|---|---|---|---|
| Max 1 | Deployed as a web service with predictions and metrics | planned | The services topology behind the YARP gateway on Azure Container Apps (stage 10, #85); the forecasting API serves runs, forecasts and model metrics | the public URL in the README once deployed |
| Max 2 | Hyperparameter optimisation, several models compared, final choice justified | met | The search (Min 4); eight baselines, the ML model and their combination compared per class and per series on the same origins; the gate decides with a rule fixed before any result ([ML_REPORT 3.2 and 4](ML_REPORT.md#4-methods)) | `results/FullBacktest/backtest.csv`, `policy.csv` |
| Max 3 | MLflow or an equivalent | met | Every training mirrored to MLflow 3.18 through its REST API (`Infrastructure/Tracking`); the database record stays the source of truth ([FORECASTING_JOBS](../operations/FORECASTING_JOBS.md#experiment-tracking-mlflow)) | the local `mlflow` container in the AppHost; `ExperimentTrackingTests` |
| Max 4 | CI/CD with model and code versions in sync | met | Each model version records the git commit, the SHA-256 of its training data and the seed (`Reproducibility.cs`, `GET /api/v1/forecasting/models/{id}`); CI trains on E1 on every pull request and fails if a recorded figure or the data hash changes | `ReproducibilityTests`; the CI job "Forecast backtest at 2,000 SKUs" |
| Max 5 | Inference optimisation measured before and after | planned | Per-series prediction against one batched transform, timed on the 2,000-SKU run (15.4, 8g2c); the forecast run's phases are timed already (NFR02) | the run timings in the CI job summary |
| Max 6 | Feature importance; bias and ethics note | partly met | Permutation feature importance per class and grouped importance per feature group, computed by every training (`FeatureImportance.cs`, `results/FullBacktest/importance.csv`, `importance-groups.csv`); what the data can and cannot teach a model ([ML_REPORT 2.2](ML_REPORT.md#22-what-the-synthetic-data-can-teach-a-model)). Missing: the bias and ethical-use note and the chart (15.3, planned 8l1) | the CI job's importance tables |
| Max 7 | Unit and integration tests, coverage of at least 70 % with CI evidence | met | Unit tests (`tests/SmartSpare.Modules.Forecasting.UnitTests`), integration tests on PostgreSQL (`tests/SmartSpare.Modules.Forecasting.IntegrationTests`); the coverage gate in `tools/check.sh` (74 %) | CI job "Coverage report" |
| Max 8 | Visualisations (feature importance, learning curves, confusion matrix) and a demo app | partly met | Importance and learning curve as tables in ML_REPORT and CI; the demo application with date-proof demo data. Missing: the charts, forecast against actual, residuals and the confusion matrix of demand occurrence (15.6, 15.12, planned 8l1), the model comparison screen (15.5, planned 8j) | ML_REPORT 4 |
| Max 9 | Several approaches compared, differences analysed, future work | partly met | Validation comparison per class and method, the ablation, the analysis of what the data can teach a model ([ML_REPORT 2.2](ML_REPORT.md#22-what-the-synthetic-data-can-teach-a-model)). Missing: the test results (H1, H2) and future work (planned 8l1), the real-data comparison (planned 8l2) | ML_REPORT 2.2, 3, 4 |

## Penalties and how they are avoided

| Penalty | How it is avoided |
|---|---|
| No training or no valid predictions | The weekly training job and the forecast runs use the real pipeline; CI trains on E1 on every pull request |
| No metrics | RMSSE, MASE and bias per class, method and origin set, stored and reproduced in CI |
| Missing documentation | ML_REPORT, this table, ML_SUMMARY, FORECASTING_JOBS and the API documentation, updated with every pull request |
| Outdated frameworks | .NET 10 LTS and ML.NET 6, the current releases |
| No bias or explainability analysis | Feature importance per class and group; the analysis of the data in ML_REPORT 2.2; the ethics note follows in 8l1 |
| Hardcoded outputs | The models, their backtest and every evaluation figure come from the pipeline. The demo dataset still holds stand-in forecasts and recommendations, labelled as synthetic in `T001`; they leave it in 8k (STAGE_8_PLAN Q5), after which the demo shows only what the pipeline computes |
| Poor structure | A modular monolith with architecture tests; the forecasting domain in pure, unit-tested C# |
| Coverage below 70 % | The coverage gate in CI (74 %) |
