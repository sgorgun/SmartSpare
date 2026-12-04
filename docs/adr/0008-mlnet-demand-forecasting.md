# ADR 0008: ML.NET for demand forecasting

- Status: Accepted; amended by [ADR 0034](0034-forecasting-pipeline.md) (1 December 2026)
- Date: 2026-11-16

## Context

The diploma topic requires machine-learning demand forecasting for spare parts, where demand is often intermittent. Options: ML.NET inside the application or a separate Python service.

## Decision

Use ML.NET inside the Forecasting module (5.x when decided; 6.0, the current stable release, from PR 8f1a, so the framework is not outdated). The primary model is one global gradient-boosted regression (FastTree with the Tweedie loss) over lag, rolling-mean, calendar, category, hub and demand-class features. Baselines: zero, naive, seasonal naive, MA(3), SES, Croston, SBA and TSB. The ML model is promoted per demand class by `promote_model`; each series then uses the method that won its own rolling-origin backtest (see the amendment). Models are stored in Blob Storage, versioned in `ml_model_version` and promoted with `promote_model`; training is a scheduled job under the `app_ml` role, inference uses `PredictionEnginePool`.

## Consequences

- One language and one deployment.
- ML.NET's own time-series support is limited to SSA, so the forecasting methods are implemented in C#.
- SSA is not used (see the amendment), so the image needs no Intel MKL; images are built for linux-x64.

## Amendment (ADR 0034, product owner, 1 December 2026)

Stage 8 (STAGE_8_PLAN questions Q2 and Q3) changes three points; the original text said:
- **SSA** (`ForecastBySsa`) was a baseline for regular demand. It is **dropped**: it is weak on intermittent and lumpy series, which are 99 % of the demo's series with demand, and it brings the Intel MKL dependency of the time-series package. Naive, MA(3), SES and zero are added, so the baselines include the BA's five benchmarks (zero, MA(3), SES, Croston, SBA).
- **Selection "per demand class"** becomes two levels: the ML model is promoted per demand class by `promote_model` (BA KPI-02; since ADR 0034 amendment 6 the gate judges the served per-series policy through `promote_policy`, and `promote_model` is information only), and every series uses the method with the lowest RMSSE in its own rolling-origin backtest, scored on origins the selection never saw. The class is the fallback for short histories.
- **Engine hours** as a feature: maintenance demand is an additive, deterministic component projected from the maintenance plans instead, because no history of what was due exists before go-live.

Training stays a scheduled job, the model file stays in Blob Storage, versioned in `ml_model_version` and promoted with `promote_model` (as built: the model file is in the database, ADR 0034 amendment 4, and the gate is `promote_policy`, amendment 6). The details are in [ADR 0034](0034-forecasting-pipeline.md).
