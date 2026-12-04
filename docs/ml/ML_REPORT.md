# SmartSpare — Machine learning report

Spare-parts demand forecasting for agricultural machinery dealers: what is forecast, from which data, with which methods, how
it is evaluated, and what the results are. The report grows with each stage 8 PR ([STAGE_8_PLAN](../stage-8/STAGE_8_PLAN.md)
section 15). A section marked *follows in 8x* is not built yet; every figure in this report comes from a CI run, never typed in.

| Section | State |
|---|---|
| 1. Task | written (8e) |
| 2. Datasets | the synthetic demo data described; Car Parts follows in 8l2 |
| 3. Evaluation design: training, validation and test | written (8e); the final test pre-registered (3.1, 2 December) |
| 4. Methods | the eight baselines (8e), the ML model (8f1a), its training (8f1b), the feature groups and the combination (8f2a), the hyperparameter search and learning curve (8f2b1) written; feature importance follows in 8f2b2 |
| 5. Metrics | written (8e) |
| 6. Preprocessing and its measured impact | follows in 8l1 |
| 7. Results and comparison | follows in 8l1 (synthetic) and 8l2 (Car Parts) |
| 8. Explainability, data bias and ethical use | permutation importance computed and described in section 4 (8f2b2); the chart, its reading and the ethics note follow in 8l1 |
| 9. Usage guide | 9.1 operating on real data written (4 December); the screens and the API follow in 8g2 and 8j |
| 10. Future improvements | follows in 8l1 |

## 1. Task

For every hub × spare part, forecast the weekly demand of the next 12 weeks with an 80 % interval, so that the planner can
keep the right stock at each hub: safety stock and reorder point follow from the forecast, the lead time and a service level,
and recommendations (transfers between hubs, purchases) follow from those. Demand for spare parts is mostly **intermittent**:
in the demo data 76 % of the weeks of a hub × part are zero. This shapes every choice below: the methods built for
intermittent demand, the metrics that work with zero weeks, and a model loss for zero-inflated targets.

Demand that maintenance plans prescribe (the planned kits of service orders) is **not** forecast statistically: it is projected
deterministically from the fleet's maintenance plans and added (ADR 0034, decision 2 and its amendments), so it is never
counted twice.

### 1.1 The framing of the result (product owner, 4 December 2026)

The system is **a hybrid forecasting system: an automatic choice, per series, among the statistical methods, the ML model and
their combination.** On validation the model serves 59 % of the series (alone or in the TSB + model mean); the TSB + model
mean is the best method in three of four demand classes and has markedly lower bias than TSB and SES; the standalone model
meets the 10 % promotion gate (decision 4) in no class, and the system detects that and does not promote it. The figures are
those of the frozen evaluation dataset E1 (section 2.1). The pre-registered final test of section 3.1 (H1, the per-series
choice against the best single method per class; H2, bias stability) runs once in 8l1, as registered.

**After the gate was set on the served policy (ADR 0034 amendment 6, 4 December 2026, section 3.2):** scored without
selection optimism, the per-series policy is within ±1.4 % of the best BA benchmark in every class, far from the 10 %
threshold. So **the gate correctly withholds the model**: every class serves each series' best baseline, and the policy would
serve the model (alone or in the mean) for **59.4 % of the series** if promoted. This is the framing the thesis follows.

## 2. Datasets

**Synthetic demo data** (`db/testdata/T001__demo_dataset.sql`, date-proof, loaded at 300 or 2,000 SKUs): 7 hubs, 2,032 parts,
104 weeks, 190,488 demand rows at 2,000 SKUs. Demand classes of the 7,602 hub × part series: 5,299 intermittent, 1,875 lumpy,
30 smooth, 17 erratic. Synthetic because a dealer's real ledger is confidential; the generator gives seasonal profiles per
part category, a superseded part, interchangeable groups, a maintenance cluster and an exceptional order, so that each method
has something real to win or lose on (STAGE_8_PLAN section 8).

**Car Parts** (real, public): *follows in 8l2* with its citation, licence and preprocessing.

### 2.1 The evaluation dataset E1

Every figure in this report and the thesis comes from **E1** (ADR 0034 amendment 5), not from the demo data, which are dated
from the day they load and therefore change from day to day. E1 is what the training reads, exported once: T001 at 2,000 SKUs
with the database clock at **2026-12-04**, Forecasting's copies filled as the consumers fill them, then the demand, the demand
keys, the warehouses and the parts written to gzip CSVs. It is never regenerated; a different dataset would be E2.

| | |
|---|---|
| Location | `db/evaluation/E1/` with its dataset card (`README.md`) and `MANIFEST.sha256` |
| Content | 190,284 demand rows (hub x ISO week x part), 7,230 hub x part series, weeks 2024-11-18 to 2026-11-30; 7 hubs; 2,032 parts; 1 non-trivial demand key |
| Training data hash | `5ef7e393dd7b0dd96142a9787d065c78f3b5b27b4a4085f344c31791b4436c9c` (amendment 3's data hash of the training snapshot) |
| Model file hash | `d96bbe91a901cf46cff7556fc101fcfb1855a4c30dc319b4b0338f6f574d1646` (the frozen configuration trained on E1) |
| Licence and privacy | synthetic, generated by the repository's own script: no personal data, no third-party licence |

The CI job "Forecast backtest at 2,000 SKUs" trains on E1 on every pull request and fails if any recorded figure
(`db/evaluation/E1/results/`: the per-class table, the choices, the ablation, both importance tables, the data hash) differs;
the search job does the same for its trial table and learning curve. On E1 the search picks the frozen set (trial 1, validation
RMSSE 0.6504), so the earlier pick of trial 21 on the drifting demo data was the drift (plan 15.20). Training on the demo data
remains a weekly smoke check within a sane band and gives no figure.

## 3. Evaluation design: training, validation and test

A **rolling-origin** backtest (Tashman 2000): at each origin every method is refit on the periods before it and forecasts the
12 periods after it.

| Set | Synthetic data (weekly, 104 weeks) | Car Parts (monthly, 51 months) | Used for |
|---|---|---|---|
| **Training** | the weeks before each origin (an expanding window) | the months before each origin | fitting every method at every origin |
| **Validation** | the 12 weeks after origins 1–6 (weeks 64, 68, …, 84) | the 12 months after origins 1–6 (months 25, 27, …, 35) | hyperparameter search, method choice per series, ML promotion per class, ablations |
| **Test (held out)** | the 12 weeks after origins 7–8 (weeks 88 and 92) | the 12 months after origins 7–8 (months 37 and 39) | the reported scores only; nothing is chosen on it |

**Validation figures are optimistic by construction.** The validation origins are used three times: by the hyperparameter
search, by each series' choice of method, and by promotion, so every validation figure in this report is the best of several
candidates measured on the same weeks and overstates what to expect on new weeks; the held-out test origins 7–8, evaluated once
for the final configuration in 8l1 (section 3.1), are the honest estimate.

Choosing on validation and reporting on test keeps the test result honest: an earlier draft promoted the ML model by its score
on the test origins, which leaks them into the result (STAGE_8_PLAN 12.1 F4).

**Disclosure.** The test origins 7–8 were seen once, at the untuned stage: the first full backtest (PR 8f1b, 2 December 2026,
before any search or feature work) printed validation and test figures in its CI summary. Nothing has been chosen on them since:
every later decision (the hyperparameter search, the features, the combination, promotion) uses the validation origins only,
the CI summary shows validation only, the promotion gate (10 % better than the best of the BA's five benchmarks) was fixed
before any result and does not change, and the test figures of section 7 are reported once, for the final configuration
(STAGE_8_PLAN 15.15).

A series with fewer than 4 non-zero periods
before the first origin cannot choose by itself and takes its demand class's best method. The production model is retrained on
the whole history with the chosen settings.

Code: `RollingOrigin`, `BacktestDesign` (`src/Modules/Forecasting/SmartSpare.Modules.Forecasting/Domain/Forecasting/`); tests:
`EvaluationTests`, including one that changes the test periods and shows the choice does not move.

### 3.2 The gate on the served policy (ADR 0034 amendment 6)

What a class serves is the per-series choice, so the gate judges that policy, not the standalone model (owner, 4 December
2026, before the test set was opened; H1 and H2 are unchanged). To avoid selection optimism the policy is nested inside the
validation origins: each series chooses its method on origins 1-4 (a series too short to choose takes its class's best), and
that choice is scored on origins 5-6 against the best of the BA's five benchmarks on the same origins, at the 10 % threshold.
A class that passes serves each series' choice on origins 1-6; a class that fails serves each series' best of the eight
baselines. The test origins 7-8 are not used. The standalone model's own gate is shown for information.

**Limitation.** The score rests on two origins of 12 weeks each per series; the number of series scored is next to each
class, and a class under 30 series is a small sample whose figure is indicative only.

Results on E1 (`db/evaluation/E1/results/FullBacktest/policy.csv`, reproduced by the CI job "Forecast backtest at 2,000 SKUs"):

| Class | Series scored | Policy RMSSE (5-6) | Best BA benchmark (5-6) | Its RMSSE | Policy improvement | Passes | Standalone model passes | Served by the model after a pass |
|---|---:|---:|---|---:|---:|---|---|---:|
| Erratic (small sample) | 17 | 0.632 | Croston | 0.630 | -0.3 % | no | no | 70.6 % |
| Intermittent | 5,130 | 0.642 | SES | 0.642 | +0.1 % | no | no | 63.4 % |
| Lumpy | 1,878 | 0.908 | SES | 0.907 | -0.1 % | no | no | 48.2 % |
| Smooth (small sample) | 33 | 0.633 | Croston | 0.642 | +1.4 % | no | no | 67.6 % |

No class passes: the honestly scored policy is as good as the best BA benchmark, not 10 % better. The system therefore serves
the baselines, and the model would serve 59.4 % of the series (4,189 of 7,058) if a class were promoted. The per-series choice
on origins 1-6 (section 4) looks better than this because the same origins chose and scored it; the nested score removes that
optimism, which is why the gate uses it.

### 3.1 The pre-registered final test

Written on 2 December 2026, before any test figure is looked at again (product owner; STAGE_8_PLAN 15.17). The test origins 7–8
are evaluated **once**, for the final configuration, and every result below is reported whatever it is, including a null or
negative one.

**The final configuration** is the one in place when 8f2b (the hyperparameter search) and 8g1b (the maintenance side and
grouped importance) are merged: the hyperparameters `FastTreeSettings.Chosen` (150 trees, 24 leaves, at least 47 examples per
leaf, learning rate 0.197, Tweedie power 1.83, seed 2026) and every feature group of 8f2a (`FeatureGroups.All`: history,
season position, hub, brand, demand class, category, the agricultural calendar and peer demand), trained by
`forecasting.train` on the 2,000-SKU demo data at the commit that 8l1 names. Its model versions are pinned and listed in
section 7 with their hashes. Nothing is tuned, added or removed after that run; a fault found by the run is fixed and the
whole run repeated, and the report says so.

**The installed base is not a feature** (owner, 3 December, plan 15.19). It was planned as one (the machines at the hub whose
plans use the part, their hours and due services), but on this data it cannot be measured: the demo fleet's maintenance kits
use about 30 of the 2,000 SKUs, so it would touch about 1.5 % of the series, and planned kits are already outside the base
series and enter the forecast additively through the maintenance projection, which is backtested on its own with and
without the attach rate (`forecast.maintenance_backtest`, 8g1b2). Measuring it would also need Fleet's snapshots inside the
CI backtest. It is recorded as future work.

**What is compared, all on test origins 7–8, for each series and each class:** every choice below is made on validation
origins 1–6 only, as the training job already does.
- *Per-series choice*: the method that won the series' own validation origins (a short series takes its class's best).
- *Best single method per class*: the method with the lowest validation RMSSE in the class, applied to every series of the
  class.
- The TSB + model mean, TSB and SES, for the bias comparison.

**Scores:** the series' mean RMSSE and mean scaled bias over the two test origins (section 5). A series without a scale (a
constant history) is left out of every comparison. **Uncertainty**: a paired bootstrap over series (10,000 resamples, seed 2026)
gives a 95 % percentile interval for each difference; series are the unit, because the methods are compared on the same series.

| # | Hypothesis | Measured as | Supported if | Classes judged |
|---|---|---|---|---|
| H1 | Choosing per series beats one method per class: the ML share is not selection noise. | Δ₁ = mean test RMSSE (per-series choice) − mean test RMSSE (class's best single method), over all series. | the upper end of Δ₁'s 95 % interval is below 0. | **primary**: all classes together |
| H1a | The same within a class. | Δ₁ per class. | the interval of the class's Δ₁ is below 0. | intermittent, lumpy |
| H1b | Where the per-series choice uses the model, it beats the class's best single method on those series. | Δ₁ over the series whose chosen method is FastTree or the mean (the ML-served series of section 4). | the interval of Δ₁ on those series is below 0. | all classes together |
| H2 | The mean's low bias holds on test. | Δ₂ = \|class test bias (mean)\| − \|class test bias (TSB)\|, and the same against SES. | both intervals are below 0. | intermittent, lumpy |
| H2a | The mean's bias keeps its validation sign and size. | the mean's class test bias. | it lies within ±0.10 scale units (validation: −0.022 intermittent, −0.171 lumpy). | intermittent, lumpy |

**How it is judged.** Each hypothesis is reported as supported, not supported, or inconclusive (the interval contains 0) with
its point estimate and interval; nothing else is concluded from it. H1 is the primary claim; H1a, H1b, H2 and H2a are secondary
and are reported as a set, without correction for multiple comparisons, and read as such. Erratic (18 series) and smooth (28)
are reported with their figures and the small-sample caveat but not judged. The promotion decision of section 4 is not
revisited: the gate stays as fixed before any result. The test figures are already stored by every training (so the run
itself only reads them); until the final run nobody reads them: the CI summary shows validation only, and the models API, which
returns them for the model screen, is not read for test rows before then.

**Optional: the business effect of bias.** If 8l1 has time (otherwise it is tracked for stage 11), an inventory simulation on
the 24 test weeks replays each method's forecasts through the planning policy of section 5 (reorder point d̄ · L + SS, safety
stock z · σ · √(L + R), the class's service level), starting from the stock at the first test origin, with real lead times and
the actual demand. It reports stock-out weeks, fill rate and average stock per method and class, so the effect of a systematic
bias is shown in stock rather than in scaled error. It is reported descriptively, without a hypothesis.

## 4. Methods

**Demand classes** (Syntetos, Boylan & Croston 2005): ADI (average inter-demand interval) and CV² (squared coefficient of
variation of the non-zero sizes), cut at 1.32 and 0.49: smooth, erratic, intermittent, lumpy. `DemandClassifier` matches the
database's `forecast.fn_classify_demand` (same rounding and inclusive lower bounds).

**Baselines** (`ForecastMethods`), each refit at every origin:

| Method | Forecast | Why it is here |
|---|---|---|
| Zero | 0 | a strong benchmark on very sparse series under squared-error metrics |
| Naive | the last period | the scale of RMSSE and MASE |
| Seasonal naive | the same period one season earlier (52 weeks; 12 months for Car Parts) | yearly seasonality without a model |
| MA(3) | the mean of the last 3 periods | the BA's benchmark |
| SES | exponential smoothing, α chosen from 0.05–0.5 by in-sample one-step error | the BA's benchmark |
| Croston | smoothed size over smoothed interval (α = 0.1) | the classic method for intermittent demand |
| SBA | Croston × (1 − α/2) | Syntetos & Boylan's bias correction of Croston |
| TSB | smoothed demand probability × smoothed size (α = β = 0.1) | intermittent demand that may become obsolete (Teunter, Syntetos & Babai 2011) |

Croston and SBA follow the formulation of the owner's earlier Car Parts analysis, so the real-data cross-check compares like
with like.

**The ML model** (`FeatureBuilder`, `FastTreeModel`; ML.NET 6): **one global gradient-boosted regression** over all series,
FastTree with the **Tweedie loss**, because demand is non-negative and zero-inflated and Tweedie fits that better than squared
error. It forecasts **direct multi-horizon**: a row is (series, time t, horizon h) with the target of period t + h − 1, so a
forecast never feeds back as a lag (which compounds errors on zero-heavy series); training gives each series and time one
horizon drawn with a seeded generator, which keeps the training set at the size of series × periods.

| Features, all from periods before t | Why |
|---|---|
| lags 1, 2, 4, 13 and one season | recent level and the same period last year |
| rolling means over 4, 13 and one season | level at three speeds |
| non-zero rates over 13 and one season; periods since the last demand; mean demand size | the two parts of intermittent demand: how often and how much |
| season position of the target period (sine, cosine) | seasonality without 52 dummies; weekly or monthly |
| hub, part category, brand, demand class (one-hot); the horizon | pooling across series: what the global model learns from |
| *Calendar group (8f2a):* season phase (one-hot), seasonal weight and weeks to the harvest of the target week, from `ref.agro_calendar_week` | the agricultural season in Lithuania, more specific than the sine and cosine |
| *Peer group (8f2a):* the 13-period mean demand of the other series of the same hub and category | pooled analogue demand: what similar parts at the hub sell, for sparse series with little history of their own |

The category, calendar and peer groups were added after the first backtest (STAGE_8_PLAN 15.15); the part category reaches
Forecasting with `PartCatalogChanged` (additive `CategoryCode`), so 8f1b's model saw a constant category. Each group is
measured by an **ablation on the validation origins**: the model is backtested with all groups, with each group left out, and
with none of them (8f1b's set), and its validation RMSSE per class is compared (CI job, `ablation.csv`; the table is in
section 7). A group that is off enters as a constant, which no tree splits on.

**The combination** TSB + model (the mean of the two forecasts per period) is one more candidate method: it competes per series
on validation like every other method and has its own row in the per-class tables. **How much of the forecast the model
serves** is therefore measured by the share of series whose chosen method uses it (the model alone or the mean), per class and
in total, on validation (`MethodChoices`; CI summary, `GET /api/v1/forecasting/models`, the model-comparison screen). Combining a statistical and a learned
forecast is a standard way to reduce the variance of either. It does not change promotion: `promote_model` decides on the model
alone against the BA's five benchmarks, with the gate fixed before any result.

No numeric scaling: trees split on thresholds and are invariant to monotone transformations of a feature; the categories are
one-hot encoded (the comparison with ML.NET's categorical splits is in section 6, *8l1*). A test changes the periods from t on
and shows the features do not move (no leakage).

**Reproducibility** (ADR 0034 amendment 4): training is single-threaded and seeded, and the rows enter in a fixed order, so the
same data and seed give the same model; the model's hash covers the entries of its zip, not the container's timestamps. A test
trains twice and requires the same hash and the same forecasts. Every model version records its **reproducibility record**
(15.7): the git commit the code was built from (stamped into the assembly by the build), the SHA-256 of the training snapshot
(every series in order with its descriptors and weekly demand, the window and the demand-key revision) and the seed; the models
API returns it, and the same commit, data hash and seed give the same model hash. **Storage**: the model zip is kept in the database
(`forecast.ml_model_artifact`), written with its version and never loaded if its hash does not match; pinned models (the ones
behind this report's figures, listed in section 7) are never removed by retention.

**Training** (`forecasting.train`, weekly; `ModelTrainer`): the series are the hub × demand-key sums of sale + repair demand
of the last 104 complete weeks in Forecasting's own copy. The backtest retrains the model at each of the 8 origins on the weeks
before it and lets it compete with the eight baselines on the same origins; each series takes its method on validation, a
short series its class's best. One model is then trained on all 104 weeks and registered once per demand class with the
class's validation and test figures, and `promote_model` makes it active in a class only if its validation RMSSE beats the
best of the BA's five benchmarks by at least 10 %. The full run on the 2,000-SKU demo data is its own CI job
(`tools/ml_backtest.sh`), whose summary holds the per-class table of section 7 and the ablation.

**Hyperparameter search** (15.1; `HyperparameterSearch`, `ModelTuner`; job `forecasting.tune`, CI job "Hyperparameter search
at 2,000 SKUs"). A seeded random search of 24 trials: trial 0 is ADR 0034's starting set (300 trees, 31 leaves, 20 examples per
leaf, learning rate 0.05, Tweedie power 1.5); the others are drawn from trees 100–600, leaves 8–64, examples per leaf 5–50,
learning rate 0.02–0.2 on a log scale and Tweedie power 1.1–1.9. Each trial is backtested on the **validation origins 1–6
only** with every feature group, and scored by the series-weighted validation RMSSE over all 7,216 series; the lowest wins, ties
to fewer trees. Random search rather than AutoML: a fixed, reproducible budget, no extra package, every trial visible. The search
of 2 December 2026 (29 minutes on four cores; trials in parallel, each training single-threaded and seeded):

| Trial | Trees | Leaves | Min per leaf | Learning rate | Tweedie power | Validation RMSSE |
|---:|---:|---:|---:|---:|---:|---:|
| **1 (chosen)** | 150 | 24 | 47 | 0.197 | 1.83 | **0.6495** |
| 18 | 250 | 12 | 40 | 0.167 | 1.76 | 0.6558 |
| 4 | 250 | 37 | 10 | 0.067 | 1.73 | 0.6579 |
| 21 | 500 | 64 | 40 | 0.066 | 1.86 | 0.6602 |
| 14 | 500 | 19 | 33 | 0.054 | 1.55 | 0.6653 |
| 0 (ADR 0034) | 300 | 31 | 20 | 0.050 | 1.50 | 0.6669 |
| … 18 more | | | | | | 0.6682–0.7479 |

The chosen set is 2.6 % better than trial 0 on validation. The four best trials share a Tweedie power of 1.73–1.86 and larger
minimum leaves: a heavier-tailed, zero-inflated loss and smoother leaves suit intermittent demand; very slow learning rates
(below 0.03) did worst. The full table is the CI artefact `trials.csv`.

**Learning curve** of the chosen set (tree count varied, the rest fixed; validation RMSSE over origins 1–6, RMSE in units on
origin 6's training and forecast rows):

| Trees | Validation RMSSE | Training RMSE | Validation RMSE |
|---:|---:|---:|---:|
| 25 | 0.6689 | 4.540 | 4.571 |
| 50 | 0.6618 | 4.520 | 4.565 |
| 100 | 0.6549 | 4.509 | 4.570 |
| 200 | 0.6455 | 4.466 | 4.574 |
| 400 | 0.6424 | 4.365 | 4.595 |
| 600 | 0.6400 | 4.286 | 4.634 |

The training error keeps falling with more trees while the validation RMSE in units rises from about 100 trees, yet the scaled
validation RMSSE keeps falling. The two disagree because they weight series differently: RMSE in units is dominated by the few
large series, while RMSSE scales each series by its own naive error and so weights the many small series equally; with more trees
the model starts overfitting the large series while it is still improving on the small ones. The chosen trial is kept as the rule fixed before the search says; the
curve is not used to pick a tree count afterwards, which would be a second, unplanned choice on the same validation origins.

**Permutation feature importance** (15.3; `FeatureImportance`): each training shuffles every feature the model reads across the
validation rows of origin 6 (three seeded permutations; a categorical feature as a whole, not per one-hot slot) and measures how
much the RMSE in units rises, per demand class. It is stored with each version (`forecast.feature_importance`), returned by the
models API and listed in the CI summary (`importance.csv`); the chart and its reading follow in section 8 (8l1). PFI measures
what the model relies on, not causation, and correlated features (the lags, the means, the peer demand) share their importance,
so a feature with a low score may still carry information another feature already gives.

**Grouped importance** (15.18; `FeatureImportance.ComputeGroups`) answers that: each group is shuffled as a whole, every
feature of it taken from the same other row, with the same seed, repeats and measure. The groups are the three 8f2a added
(calendar, category, peer demand) and the series' own past in two parts (seasonal history: the season lag, mean, non-zero
rate and position; recent history: the short lags and means, the non-zero rate, the weeks since demand and the mean demand
size). It is computed by every training and listed in the CI summary next to the per-feature table and the ablation
(`importance-groups.csv`); a group whose features score low one by one but high together carries information the model can
take from either of them.

**Pooling** (ADR 0027 decision 5): a superseded part's demand moves to its successor (times the chain's factor) and
interchangeable parts pool into one series; the pooled forecast is split back by the members' shares of the last 52 periods.
A group is pooled only where pooling wins on validation (`Pooling`).

## 5. Metrics

All errors are scaled by the series' in-sample naive one-step error (from its first demand), so that series of any volume and
with zero periods can be averaged (Hyndman & Koehler 2006; M5):

- **RMSSE** (primary, the BA's KPI-02): √( mean (y − ŷ)² / mean (yₜ − yₜ₋₁)² );
- **MASE**: mean |y − ŷ| / mean |yₜ − yₜ₋₁|;
- **scaled bias**: mean (ŷ − y) / mean |yₜ − yₜ₋₁|, positive when over-forecasting (which ties up stock), negative when
  under-forecasting (which risks stock-outs).

**Why bias is reported next to RMSSE.** RMSSE rewards a forecast that is close on average over the horizon; it does not say in
which direction the misses go. For inventory the direction matters more than the size: the reorder point and the
recommendations are built on the forecast, so a method that under-forecasts systematically keeps a hub permanently short
(stock-outs, lost or delayed repairs during the season), and one that over-forecasts systematically keeps it permanently
overstocked (tied-up capital, ageing stock). Safety stock covers random error, not a systematic one. Two methods with similar
RMSSE can therefore differ a lot in what they do to stock, and the per-class tables show RMSSE and bias side by side (CI
backtest summary, the model-comparison screen of 15.5). The zero forecast is the extreme: low RMSSE on very sparse series, but a
bias of −1 scale unit, which is a stock-out policy.

**Small samples.** The erratic (18 series) and smooth (28 series) classes of the demo data are small: their figures are
indicative only and are cited with that caveat wherever they appear (a class under 30 series is marked in every table).

A series whose history is constant has no scale and gets no score; it is counted, never dropped silently. **MAPE is never used**:
it is undefined on zero periods, which are three quarters of the data. Code: `Accuracy`; tests: `EvaluationTests`.

The **80 % interval** comes from the 10 % and 90 % quantiles of the chosen methods' backtest errors per demand class and horizon
band (weeks 1–4, 5–8, 9–12); **σ** for the safety stock is a series' one-step-ahead RMSE, never below its class median; safety
stock is z · σ · √(L + R) and the reorder point d̄ · L + SS (`ForecastUncertainty`, `StockPolicy`; tests: `PlanningMathTests`).

## 9. Usage guide

### 9.1 Operating on real data

The pipeline needs no code change when a dealer's real data replace the demo data:

- **Retraining.** The weekly job `forecasting.train` (Sunday 03:00) reads the live copy `forecast.demand_week_copy` over the
  104 complete weeks before the run, never E1 (E1 is loaded only by `tools/ml_backtest.sh`, into its own CI database). Each
  run repeats the rolling-origin backtest, the per-series method choice, the promotion per class on validation
  (`promote_model`, the 10 % gate), the importance tables and the retention of model files, and versions every model with
  its git commit, the SHA-256 of its training data and its seed (section 4).
- **Legacy history.** The CSV import of `HISTORICAL_DEMAND` writes demand movements; their statement trigger marks each hub
  x week dirty, `inventory.demand-publish` (every 15 minutes) publishes the weeks as `DemandWeekChanged`, and Forecasting
  applies them to the same copy, so the next training uses them. ERP history cannot be split into planned kits; that limit
  is recorded in ADR 0034 amendment 2.
- **Short history (cold start).** A series with fewer than 4 non-zero weeks before the first origin cannot choose its own
  method and takes its class's best method; a series with a single demand is classified intermittent. Because the model is
  global, it still forecasts a short series from its hub, category, brand and peer features. A part that supersedes another,
  or belongs to an interchangeability group, inherits the history of its predecessors through the demand keys (ADR 0027).
  A part or hub with no demand at all has no series yet: it gets the maintenance projection where its kits are due, and a
  statistical forecast once demand arrives (the forecast run, 8g2, defines what a part without a series shows).
- **Hyperparameters.** The search runs against the live database on demand (`forecasting.tune`, the same seeded trials on
  the validation origins), but the training uses `FastTreeSettings.Chosen` from the code, so adopting a different set needs
  a code change today: #379 proposes an approved set in the database. An alert when a new version degrades against the
  previous one is #380; 8m (#340) alerts on a failed or missing weekly run.
