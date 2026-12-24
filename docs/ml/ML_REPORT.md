# SmartSpare — Machine learning report

Spare-parts demand forecasting for agricultural machinery dealers: what is forecast, from which data, with which methods, how
it is evaluated, and what the results are. The report is complete: every section below is final, and every figure in it comes
from a CI run on the recorded datasets, never typed in. Codes such as F11 or ADR 0034 amendment 7 point to the project's
records; section 11 says what each kind means and where to find it.

| Section | Content |
|---|---|
| 1. Task | what is forecast and why the demand is intermittent; the result in one paragraph (1.1) |
| 2. Datasets | the synthetic generator as built; the evaluation dataset E1 and its series counts (2.1); what the synthetic data can teach a model (2.2); Car Parts, real data (2.3) |
| 3. Evaluation design: training, validation and test | the rolling-origin split; the pre-registered final test (3.1); the gate on the served policy (3.2); test-period data in the choices, found and resolved before the test (3.3) |
| 4. Methods | the eight baselines, the ML model and its features, the combination, training, the hyperparameter search and learning curve, permutation importance, inference measured before and after, NFR02 at 20,000 SKUs |
| 5. Metrics | RMSSE, MASE and scaled bias; the 80 % interval |
| 6. Preprocessing and its measured impact | the cleaning steps, the feature-group ablation, encoding and feature selection measured; the descriptive figures of validation origins 5–6 |
| 7. Results and comparison | the pre-registered final test on E1 (7.1, CI run [47865185043](https://github.com/sgorgun/SmartSpare/actions/runs/47865185043), 7 December 2026); Car Parts, real data (7.2, CI run [47963025574](https://github.com/sgorgun/SmartSpare/actions/runs/47963025574), 8 December 2026) |
| 7.3 The inventory simulation | what the served forecasts and the planning rules do to the fill rate and the stock, simulated (CI run [51590185436](https://github.com/sgorgun/SmartSpare/actions/runs/51590185436), 24 December 2026) |
| 8. Explainability, data bias and ethical use | the explanation at three levels, the data bias and the ethical-use note (also on the model screen) |
| 9. Usage guide | running it (9.0); operating on real data (9.1); invalid input and the model fallback (9.2); trying a series (9.3) |
| 10. Future improvements | in order of expected value, each with its issue |
| 11. Internal references | the codes used in this report and where they are defined |

## 1. Task

For every hub × spare part, forecast the weekly demand of the next 12 weeks with an 80 % interval, so that the planner can
keep the right stock at each hub: safety stock and reorder point follow from the forecast, the lead time and a service level,
and recommendations (transfers between hubs, purchases) follow from those. Demand for spare parts is mostly **intermittent**:
in E1 75 % of the weeks of a hub × part series are zero. This shapes every choice below: the methods built for
intermittent demand, the metrics that work with zero weeks, and a model loss for zero-inflated targets.

Demand that maintenance plans prescribe (the planned kits of service orders) is **not** forecast statistically: it is projected
deterministically from the fleet's maintenance plans and added (ADR 0034, decision 2 and its amendments), so it is never
counted twice.

### 1.1 The result in one paragraph (final configuration, trial 21)

> SmartSpare forecasts with a hybrid system: for each series it chooses among statistical methods for intermittent demand, an ML model (FastTree with Tweedie loss) and their combination. The model is put into service only through a pre-registered gate: the policy that would actually be served must beat the strongest benchmark by at least 10 % RMSSE, scored with nested selection and without look-ahead. On the frozen evaluation dataset, whose only exogenous signal is one seasonal curve on demand occurrence, the per-series policy lands within 1.8 % of the best benchmark in every class (1.5 % better in the intermittent class, 0.2–1.8 % worse in the others), far from the 10 % the gate requires, so the gate keeps the statistical methods in service; if promoted, the policy would hand 58.4 % of series to the model or the combination. On validation, the TSB + model mean had lower bias than TSB and SES in the intermittent and lumpy classes. On the held-out test origins, evaluated once as pre-registered, per-series choice did not beat one method per class overall (H1 inconclusive: Δ RMSSE −0.0017, 95 % CI [−0.0036, +0.0005]); it was better in the intermittent class and on the series the model serves (H1a intermittent and H1b supported), by less than 1 % of RMSSE, consistent with the 10 % gate withholding the model. The combination's lower bias held on the test set in the lumpy class only; in the intermittent class its absolute bias was higher than TSB's and SES's, so H2 is contradicted overall, while the bias stayed within the pre-registered tolerance of its validation value (H2a supported). H1 and H2 were judged once, on the held-out test origins (section 7.1), and the approach was checked on real data (Car Parts, section 7.2): there the standalone model is the most accurate method on test in every class, and the gate still promotes no class.

*History of this paragraph.* On 7 December 2026, after the final test (section 7.1), the owner replaced the sentence on
validation accuracy and bias with the test result. It read: "On validation, the TSB + model mean is the most accurate single
method in all four classes (erratic indicative), and it has lower bias than TSB and SES in the intermittent and lumpy
classes." The first version, recorded on 4 December 2026 before the look-ahead fix (finding F11, section 3.3), read: "a hybrid
forecasting system: per-series automatic choice among statistical methods, the ML model and their combination; the model
serves 59 % of series, the TSB + model mean is best in 3 of 4 classes and has markedly lower bias; the standalone model meets
the 10 % gate in no class, and the system detects that." After that fix the mean was best in 2 of 4 classes and its bias was
not lower in erratic, so the owner restated it: "within 0.1–2.5 % of the best benchmark (slightly worse) in every class ...
58.7 % ... lower bias than TSB and SES in the intermittent, lumpy and smooth classes" (trial 1, before the tree-overflow fix,
finding F12, section 4). After that fix and the change to trial 21 (ADR 0034 amendment 8) the wording kept its structure with
the numbers above.

The figures behind it, on validation of the frozen evaluation dataset E1 (section 2.1). The last column is the final
configuration (trial 21, ADR 0034 amendment 8); the others are kept for the record:

| On validation | Trial 1, whole-window classes (before the look-ahead fix) | Trial 1, class as of origin 1 (after the look-ahead fix, before the tree-overflow fix) | **Trial 21 (after both fixes)** |
|---|---|---|---|
| Series whose chosen method uses the model (alone or in the mean) | 59.4 % | 59.7 % | **59.5 %** (of 7,219) |
| Classes where the TSB + model mean is the best method | 3 of 4 | 2 of 4 | **4 of 4** |
| The mean's bias against TSB and SES | lower in every class | lower in intermittent, lumpy and smooth; higher in erratic | **lower in intermittent and lumpy**; in smooth lower than TSB, not SES (−0.129 against −0.126); higher in erratic (0.090 against 0.016 and 0.017; 15 series, indicative only) |
| The standalone model meets the 10 % gate (`promote_model`, information only since amendment 6) | in no class | in no class | in no class |

**The gate on the served policy (ADR 0034 amendment 6, section 3.2):** scored without selection optimism, the final
configuration's per-series policy lies between −1.8 % and +1.5 % of the best BA benchmark (trial 1 after the look-ahead fix:
−0.1 % to −2.5 %; before it: −0.3 % to +1.4 %), far from the 10 % threshold. So **the gate correctly withholds the model**: every class
serves each series' best baseline, and the policy would serve the model (alone or in the mean) for **58.4 % of the series**
(4,113 of 7,040) if promoted.

## 2. Datasets

**Synthetic demo data** (`db/testdata/T001__demo_dataset.sql`, date-proof, loaded at 300 or 2,000 SKUs): 7 hubs, 2,032 parts,
104 weeks of ERP history. Synthetic because a dealer's real ledger is confidential. Every figure of this report comes from the
frozen export E1 (2.1), whose counts are given there; the demo data change with the day they are loaded.

**Where real demand comes from** (an assumption of the scope, owner, 7 December 2026):
- Counter sales come from the dealer's ERP or POS as demand history, through the `demandHistory` CSV import (TR-01,
  `HISTORICAL_DEMAND` movements), and, **since v0.9.0, from the app itself** (#479). A counter sale recorded in the app
  (`POST /api/v1/inventory/sales`, `inventory.record_counter_sale`) is an `ISSUE_SALE` in the stock ledger, and so a sale line
  of the weekly demand copy that the next forecast run reads (`CounterSaleApiTests`).
- Parts issued for service come from SmartSpare's service orders (`ISSUE_SERVICE`).
- `inventory.demand_week_lines` splits each hub × part × week three ways for the weekly demand copy:
  - sales: every demand movement but `ISSUE_SERVICE`;
  - the planned kit of a service order;
  - repairs: the rest of `ISSUE_SERVICE`.

  The model trains on sales + repairs; the planned kits enter through the maintenance projection.
- The demo generator below writes `ISSUE_SALE` directly (as the table owner). A scheduled pull from an ERP API is #480.

**How the demand is generated** (T001 sections 4 and 5, as the code builds it):
- **Series.** Every part is stocked at Vilnius and at each other hub with probability 0.45; each hub × part is one series.
- **Rate and size, per series.** A rate λ = 0.01 + 1.2 · U³ and a size scale 0.3 + 2.5 · U (U uniform on [0, 1)), drawn for
  each series **independently of its hub, brand, category, machines and maintenance plans**.
- **Occurrence.** In each week demand occurs with probability 1 − exp(−λ · w), where w is the week's seasonal weight in
  `ref.agro_calendar_week`: **one curve for every part** (0.70 in ISO weeks 1–5 and 0.50 in weeks 47–53, the winter repair season; 1.60 before
  the season, 1.20 at sowing, 0.80 in crop care, 1.80 at harvest, 0.90 in autumn tillage). The season changes how often
  demand occurs, not its size.
- **Size.** 1 + ⌊Exp · size scale⌋ (geometric); oils come in 20-litre packs (20 · (1 + ⌊Exp · 0.8⌋)), whatever the size scale.
- **Obsolescence.** 10 % of the series stop a year before go-live (dead stock).
- **Rare bulk orders.** With probability 0.0004 an order is 25 times its size (US08); the strongest outliers are flagged as
  exceptional demand and leave the series.
- **Supersession.** One part (RE900001) supersedes an older oil filter with factor 1.2: the only non-trivial demand key.
- **Maintenance.** The fleet (machines, readings, plans, service history) does not enter the demand generator. Planned kits
  are measured in E1 at 338 units over two years and repairs at 1 unit, so maintenance is almost invisible in the history;
  it enters forecasts through the deterministic projection (ADR 0034 decision 2), not through the series.
- **After go-live** (the last two weeks before the load day) the counter sales are drawn daily at λ / 7 **without the seasonal
  weight**, and capped by the stock on hand; see section 3.3.

**The demo story is in the demo data, not in E1.** Seasonal profiles per part category with showcase parts, a superseded CLAAS
filter, an OEM ↔ aftermarket interchangeable group, a maintenance cluster inside the horizon and a service history with
planned kits were added to the demo generator on 7 December 2026, after E1 was frozen (4 December). E1 holds none of them and
is never regenerated, so no figure of this report changes; the demo shows the pipeline on the richer data.
On the demo data, too, the gate promotes no demand class at 2,000 SKUs, so the demo claims the pipeline and the gate's
verdict, and shows the model's seasonal forecast only in "Try a series", labelled "not promoted by the gate — for
comparison" (owner's decisions of 11 December 2026). What the demo claims there is descriptive, not a hypothesis test, and
its rule was chosen after observing the data: for at least two thirds of the showcase series tried, the comparison forecast
averages higher in the part's season than outside it (17 of 18 series at 2,000 SKUs on 3 January and 16 February 2027, by at
most 1.42 times); the first wording, at least 1.5 times for one series, failed on those dates and is withdrawn. **Two
stock-only changes to the demo generator after E1.** 11 December 2026: Panevėžys' CP-4821 stock is 3 instead of 6, below its
safety stock, so the transfer of use case UC01 is proposed on every date (from Klaipėda at 2,000 SKUs; at 200 SKUs on
3 January from Šiauliai, the nearer hub with one unit over). 22 December 2026: the safety stock of CP-4821 at the five hubs
outside the story is set by the planner to their whole stock of 3, so none of them has a unit to give in Klaipėda's place.
Neither changes a demand series, a training input, the gate or a figure of this report.

### 2.1 The evaluation dataset E1

Every figure in this report and the thesis comes from **E1** (ADR 0034 amendment 5), not from the demo data, which are dated
from the day they load and therefore change from day to day. E1 is what the training reads, exported once: T001 at 2,000 SKUs
with the database clock at **2026-12-04**, Forecasting's copies filled as the consumers fill them, then the demand, the demand
keys, the warehouses and the parts written to gzip CSVs. It is never regenerated; a different dataset would be E2.

| | |
|---|---|
| Location | `db/evaluation/E1/` with its dataset card (`README.md`) and `MANIFEST.sha256` |
| Content | 190,284 demand rows (hub x ISO week x part), 7,230 hub x part series, weeks 2024-11-18 to 2026-11-30; 7 hubs; 2,032 parts; 1 non-trivial demand key |
| As the training reads it | 104 complete weeks from 2024-12-02 to 2026-11-23; 7,219 hub x demand-key series, 75 % of their weeks zero; classes over the whole window, the class a series is served by: 5,285 intermittent, 1,880 lumpy, 37 smooth, 17 erratic (`choices.csv`); as of origin 1, which groups the validation tables: 5,236 intermittent, 1,561 lumpy, 51 smooth, 15 erratic, 356 without demand yet; as of origin 5 (the gate): 5,289, 1,706, 33, 12 and 179; as of origin 7 (the test tables): 5,287, 1,764, 50, 16 and 102 |
| Training data hash | `5ef7e393dd7b0dd96142a9787d065c78f3b5b27b4a4085f344c31791b4436c9c` (the SHA-256 of the training snapshot, ADR 0034 amendment 3; `results/FullBacktest/data.sha256`) |
| Model file hash | `13abaeaf4bc40e9dcf0afa489425cba3a8647e1bd04432a2945f90f8660e6507` (the final configuration, trial 21, trained on E1; `results/FullBacktest/model.sha256`) |
| Licence and privacy | synthetic, generated by the repository's own script: no personal data, no third-party licence |

**Series counts.** Several counts of series appear in this report and in [ML_CRITERIA](ML_CRITERIA.md) and
[ML_SUMMARY](ML_SUMMARY.md). Each one counts something different, and every one comes from E1 or a recorded result:

| Count | What it counts | Where it comes from |
|---:|---|---|
| 7,230 | hub × part pairs with any demand row in E1's export (weeks 2024-11-18 to 2026-11-30, 107 weeks including three partial ones) | E1's dataset card |
| 7,221 | the same pairs inside the 104 complete weeks the training reads (2024-12-02 to 2026-11-23): 9 pairs have demand only in the three weeks outside that window | counted from `demand_week_copy.csv.gz` |
| **7,219** | **the series the training reads:** hub × demand key. The one non-trivial demand key pools a superseded oil filter into its successor (section 2), and both have demand at 2 hubs, so 2 series merge. Every validation and per-class table counts from this set; 86,628 forecast rows = 7,219 × 12 horizons | `choices.csv`, the training's log |
| 6,863 | the series with a demand class as of origin 1, which group the validation tables; 356 have no demand before origin 1 | `backtest.csv` |
| **7,040** | **the series the gate scores** (section 3.2): the series with a demand class as of origin 5, from the weeks before it (ADR 0034 amendment 7). The other 179 have no demand before origin 5, so their nested choice on origins 1–4 cannot be scored. 4,113 of the 7,040 would be served by the model or the mean if promoted (58.4 %) | `policy.csv` |
| **7,117** | **the series the final test scores** (section 7.1): a demand class as of origin 7; the other 102 form the "no history" group, of which 75 have no scale (a constant history) and 27 are reported beside Δ₁. 4,190 of the 7,117 are served by the model or the mean (H1b) | `final-test.csv` |
| 4,292 | the series whose own validation choice uses the model, alone (1,718) or in the TSB + model mean (2,574): 59.5 % of 7,219 | `choices.csv` |
| 2,674 / 2,509 | Car Parts: all monthly series / those without a missing month, the primary set (section 2.3) | `db/evaluation/CarParts/results` |
| 70,228 | the series of the demo data at 20,000 SKUs (70,311 hub × part pairs), measured once for NFR02 (section 4) | CI run 48051416284 |

The CI job "Forecast backtest at 2,000 SKUs" trains on E1 and fails if any recorded figure (`db/evaluation/E1/results/`: the
per-class table, the choices, the gate, both importance tables, the descriptive figures, the data hash and the model hash)
differs. It runs on every pull request that can change training (the forecasting code and its SQL, the evaluation data, the
backtest tools, the shared building blocks, the migrations and the demo data, as `tools/ci_changes.py` maps them), on every push to `main`, nightly and on a manual run. The ablation and the
preprocessing variants (section 6) run on push, nightly and manual runs only, and the Car Parts check on push, nightly and
manual runs and on a pull request that touches it. The search job ("Hyperparameter search at 2,000 SKUs") reproduces its trial
table and learning curve nightly and on a manual run, and a release needs a green run of it on the tagged commit
(`tools/release-gate.sh`). On E1 the search picks trial 21 (validation RMSSE 0.6390), the final configuration (ADR 0034
amendment 8); the searches before the tree-overflow fix (section 4) picked trial 1, so an earlier pick of trial 21 on the
day-dependent demo data was the drift of those data, not a stable result. Training on the demo data remains a nightly smoke
check within a sane band and gives no figure.

### 2.2 What the synthetic data can teach a model

By construction, a series is a seasonal compound Bernoulli process whose only covariate is the common seasonal weight. What
each feature of section 4 can carry follows from that, and it explains the gate result of section 3.2:

| Feature or effect | Signal by construction | Available to TSB |
|---|---|---|
| Seasonal weight of the target week (`SeasonWeight`, the generating variable itself; `SeasonPhase`, sine and cosine and weeks to harvest are fixed functions of the ISO week) | **Yes, the only covariate.** In E1 the weeks before go-live correlate at 0.978 with the weight: on average 951 series have demand in a week of weight 0.5 and 2,434 in a week of weight 1.8 | **No**: TSB has no seasonality |
| Seasonal history (the season lag, mean and non-zero rate) | The season again, noisily | No |
| Peer demand (`PeerMean13`) | Only as a noisy echo of the common season: rates are drawn independently per series | No |
| Horizon | Only through the season of the target week | — |
| The series' level: lags, rolling means, non-zero rates, mean size | Yes, from the series' own history | **Yes.** The model's 52-week windows estimate a stationary rate more efficiently than TSB with α = 0.1: an estimation advantage, not new information |
| Obsolescence: weeks since the last demand, non-zero rates | Yes | **Yes**: TSB is built for it |
| Category | Only the oils' 20-litre packs, which the series' own sizes show anyway | — |
| Hub, brand | **Noise**: the median weekly mean is 0.40–0.44 per hub and 0.39–0.47 per brand in E1 | — |
| Demand class | No covariate of its own: a summary of the series' own history | — |
| Rare 25 × orders | **Noise** | — |
| Engine hours, fleet age, operating condition, maintenance schedules | **None**: they never enter the generator, and the model has no fleet feature (the installed base is recorded, not built, 3.1) | — |

So the model's only edge over TSB is one multiplicative season on occurrence, on series that are mostly sparse, where the
week-to-week Bernoulli noise dominates; and a more efficient level estimate. A policy between −1.8 % and +1.5 % of the best
benchmark (3.2) is what this data can give. Real dealer data, with category seasons and fleet-driven demand, could give more.
The real-data check bears this out (sections 2.3 and 7.2): on Car Parts' real monthly sales the standalone model is the most
accurate method on test in every class, and the served policy comes closer to the gate (3.1 % to just under 10 % better than
the best benchmark in three classes) without reaching it.

### 2.3 Car Parts, real data

The public **Car Parts** dataset is the real-data check (ADR 0034 amendment 10):
- **What:** 2,674 monthly series of a US car-parts retailer, January 1998 to March 2002 (51 months), mostly intermittent.
- **Source:** Godahewa, Bergmeir, Webb, Hyndman and Montero-Manso, *Car Parts Dataset (with Missing Values)*, Monash Time Series
  Forecasting Archive, Zenodo, doi:10.5281/zenodo.4656022, licence **CC BY 4.0** as the record states. The licence allows
  redistribution with attribution, so the archive is committed unchanged in `db/evaluation/CarParts` with its SHA-256;
  `tools/carparts_backtest.sh --download` fetches it again and checks it.
- **Missing months:** 165 series have missing months (6,122 values, 4.5 %). The primary figures use the 2,509 complete series;
  all 2,674 with a missing month as 0 are a sensitivity.
- **Preprocessing:** the same pipeline as E1 with a monthly design (season of 12 months); the agricultural-calendar features
  are off, and exceptional-demand cleaning is measured as a variant (section 7.2).
- **What it can add:** real monthly sales with their own seasonality and part-to-part differences, which E1's single seasonal
  curve lacks (2.2). What it cannot add: hubs, brands, categories or a fleet; those features are constant here.

The results are in section 7.2.

## 3. Evaluation design: training, validation and test

A **rolling-origin** backtest (Tashman 2000): at each origin every method is refit on the periods before it and forecasts the
12 periods after it.

| Set | Synthetic data (weekly, 104 weeks) | Car Parts (monthly, 51 months) | Used for |
|---|---|---|---|
| **Training** | the weeks before each origin (an expanding window) | the months before each origin | fitting every method at every origin |
| **Validation** | the 12 weeks after origins 1–6 (origins at weeks 64, 68, …, 84; targets weeks 64–95) | the 12 months after origins 1–6 (months 25, 27, …, 35) | hyperparameter search, method choice per series, the gate on the served policy (nested inside 1–6, section 3.2), ablations |
| **Test (held out)** | the 12 weeks after origins 7–8 (origins at weeks 88 and 92; targets weeks 88–103) | the 12 months after origins 7–8 (months 37 and 39) | the reported scores only; nothing is chosen on it |

**Validation figures are optimistic by construction.** The validation origins are used three times: by the hyperparameter
search, by each series' choice of method, and by the gate, so every validation figure in this report is the best of several
candidates measured on the same weeks and overstates what to expect on new weeks; the held-out test origins 7–8, evaluated once
for the final configuration on 7 December 2026 (sections 3.1 and 7.1), are the honest estimate.

Choosing on validation and reporting on test keeps the test result honest: an earlier draft of the design promoted the ML model
by its score on the test origins, which leaks them into the result (finding F4, found in the rubric review of 2 December 2026
and fixed before any result).

**Disclosure.** The test origins 7–8 were seen once, at the untuned stage: the first full backtest (2 December 2026, before any
search or feature work) printed validation and test figures in its CI summary. Nothing was chosen on the test origins after
that: every later decision (the hyperparameter search, the features, the combination, the gate) used the validation origins
only, the CI summary showed validation only, the promotion gate (10 % better than the best of the BA's five benchmarks) was
fixed before any result and did not change, and the test figures of section 7 were reported once, for the final configuration.
Three ways in which test-period data reached the choices were found on 4 December, before the test origins were opened, and
were resolved before the final test (section 3.3).

A series with fewer than 4 non-zero periods before the first origin cannot choose by itself and takes its demand class's best method. The production model is retrained on
the whole history with the chosen settings.

Code: `RollingOrigin`, `BacktestDesign` (`src/Modules/Forecasting/SmartSpare.Modules.Forecasting/Domain/Forecasting/`); tests:
`EvaluationTests`, including one that changes the test periods and shows the choice does not move.

### 3.1 The pre-registered final test

Written on 2 December 2026, before any test figure was looked at again (product owner). The test origins 7–8 are evaluated
**once**, for the final configuration, and every result below is reported whatever it is, including a null or negative one.

**The final configuration** is the one in place once the hyperparameter search, the maintenance projection and the grouped
importance were built, with the tree-overflow defect fixed (finding F12, section 4): the hyperparameters
`FastTreeSettings.Chosen`, trial 21 (500 trees, 64 leaves, at least 40 examples per leaf, learning rate 0.0655, Tweedie power
1.86, seed 2026; ADR 0034 amendment 8; trial 1 was the choice of the searches the defect distorted), with a maximum tree
output of 1, and every feature group (`FeatureGroups.All`: history, season position, hub, brand, demand class, category, the
agricultural calendar and peer demand), trained by `forecasting.train` on the evaluation dataset E1 (section 2.1, ADR 0034
amendment 5) at commit `372e119` (section 7.1). Nothing is tuned, added or removed after that run; a fault found by the run is
fixed and the whole run repeated, and the report says so (none was found).

**The installed base is not a feature** (owner, 3 December 2026). It was planned as one (the machines at the hub whose plans
use the part, their hours and due services), but on this data it cannot be measured: the demo fleet's maintenance kits use
about 30 of the 2,000 SKUs, so it would touch about 1.5 % of the series, and planned kits are already outside the base series
and enter the forecast additively through the maintenance projection, which is backtested on its own with and without the
attach rate (`forecast.maintenance_backtest`). Measuring it would also need Fleet's snapshots inside the CI backtest. It is
future work (#373, section 10).

**What is compared, all on test origins 7–8, for each series and each class:** every choice below is made on validation
origins 1–6 only, as the training job already does.
- *Per-series choice*: the method that won the series' own validation origins (a short series takes its class's best).
- *Best single method per class*: the method with the lowest validation RMSSE in the class, applied to every series of the
  class (which class, decided on 7 December: below).
- The TSB + model mean, TSB and SES, for the bias comparison.

**Scores:** the series' mean RMSSE and mean scaled bias over the two test origins (section 5). A series without a scale (a
constant history) is left out of every comparison. **Uncertainty**: a paired bootstrap over series (10,000 resamples, seed 2026)
gives a 95 % percentile interval for each difference; series are the unit, because the methods are compared on the same series.

| # | Hypothesis | Measured as | Supported if | Classes judged |
|---|---|---|---|---|
| H1 | Choosing per series beats one method per class: the ML share is not selection noise. | Δ₁ = mean test RMSSE (per-series choice) − mean test RMSSE (class's best single method), over all series with a class as of origin 7 (the "no history" group beside it, amendment 9). | the upper end of Δ₁'s 95 % interval is below 0. | **primary**: all classes together |
| H1a | The same within a class. | Δ₁ per class. | the interval of the class's Δ₁ is below 0. | intermittent, lumpy |
| H1b | Where the per-series choice uses the model, it beats the class's best single method on those series. | Δ₁ over the series whose chosen method is FastTree or the mean (the ML-served series of section 4). | the interval of Δ₁ on those series is below 0. | all classes together |
| H2 | The mean's low bias holds on test. | Δ₂ = \|class test bias (mean)\| − \|class test bias (TSB)\|, and the same against SES. | both intervals are below 0; contradicted if either lies above 0, else inconclusive (amendment 9). | intermittent, lumpy |
| H2a | The mean's bias keeps its validation sign and size. | the mean's class test bias. | it lies within ±0.10 scale units of its E1 validation bias as re-recorded after the look-ahead fix, **frozen on the final configuration (trial 21, ADR 0034 amendment 8): −0.259 intermittent, −0.018 lumpy** (`backtest.csv`, `tsb_fasttree`, validation, classes as of origin 1). Earlier values, kept for the record: −0.022 intermittent, −0.171 lumpy (demo data); −0.095, −0.187 (E1, trial 1, before the look-ahead fix); −0.139, +0.010 (trial 1 after it, frozen on 4 December); −0.166, +0.006 (trial 1 after the tree-overflow fix, never frozen). | intermittent, lumpy |

**How it is judged.** Each hypothesis is reported as supported, contradicted (the interval lies above 0), or inconclusive (the interval contains 0) with
its point estimate and interval; nothing else is concluded from it. H1 is the primary claim; H1a, H1b, H2 and H2a are secondary
and are reported as a set, without correction for multiple comparisons, and read as such. Erratic (16 series as of origin 7) and smooth
(50) are reported with their figures, erratic with the small-sample caveat, but not judged. The gate decision of section 3.2 is not
revisited: the gate stays as fixed before any result. The test figures are already stored by every training (so the run
itself only reads them); until the final run nobody reads them: the CI summary shows validation only, and the models API, which
returns them for the model screen, is not read for test rows before then.

**Added before the test set was opened** (owner, 4 December 2026; ADR 0034 amendment 7):
- **Classes.** The test tables and H1/H2 group series by their class as of origin 7 (computed from the weeks before it);
  series without demand before it are a reported "no history" group.
- **Weeks 102–103 are not scored** for any method: origin 7 is scored in full, origin 8 on its first 10 weeks (section 3.3).
  **Sensitivity:** H1 and H2 are also reported without the exclusion, side by side; the exclusion is primary.
- **Clean weeks for H1.** Test weeks 88–95 were also validation targets of origins 5–6, which favours the per-series choice.
  H1 is therefore also scored on weeks 96–101 only (origin 7's steps 9–12, origin 8's steps 5–10), which no choice ever saw.
  A result in favour of the per-series choice counts as **supported only if it also holds on the clean weeks**; otherwise it is
  reported as not robust to the overlap. A result against it stands as it is. The clean-weeks series counts are given per
  class.

**Decided before the test set was opened** (owner, 7 December 2026, before any test figure existed; ADR 0034 amendment 9):
- **The best single method per class.** The class → method mapping is chosen on validation as recorded (classes as of
  origin 1) and applied to each test series by its class as of origin 7, the way serving classifies a series at run time.
  Within each reported class every series is compared with that class's method; a series with no history at origin 7 takes
  the "no history" rule (the best method across all classes).
- **Sensitivity:** the method taken by each series' class as of origin 1, reported beside the primary; the primary is judged.
- **Δ₁ excludes the "no history" group** (H1 and H1b); the group is reported beside them with its count.
- **H2's three outcomes** (owner, 7 December 2026, amendment 9 point 4): per judged class, *supported* if both 95 %
  intervals (against TSB and against SES) lie entirely below 0, *contradicted* if any interval lies entirely above 0, otherwise
  *inconclusive*. The per-class verdicts are reported with the overall one: supported if H2 is supported in both judged
  classes, contradicted if it is contradicted in either, otherwise inconclusive (the overall rule confirmed by the owner on
  7 December 2026, before the run started).
- **The clean-weeks rule applies to H1, H1a and H1b** (owner, 7 December 2026): each counts as supported only if its interval
  is also below 0 on the clean weeks 96–101; otherwise it is reported as not robust to the overlap.

**As built.** `FinalTest` (`Domain/Forecasting/FinalTest.cs`, unit-tested on synthetic series in
`FinalTestTests`) scores the training's stored forecasts and choices on the test origins: the class → method mapping from the
validation table (`BacktestSummary.ByClass`, classes as of origin 1; on E1 every class maps to the TSB + model mean, the
recorded `backtest.csv`), each series' class as of origin 7 or, for the sensitivity, as of origin 1, and the masks of
amendment 7 (`TestWeeks.Primary`, `CleanWeeks`, `AllWeeks`) through `RollingOrigin.Rescore`. Each interval is a paired
bootstrap over series: 10,000 resamples drawn with `new Random(2026)` for each interval, the 2.5 % and 97.5 % percentiles
interpolated between order statistics (Hyndman and Fan type 7). The test origins are read in the same CI job as the
reproduction check, from the training it has just verified against E1's recorded validation results (same data hash, same
figures), not from the stored rows; they are opened only by a manual CI run from `main` with the input `final_test`
(`FULL_BACKTEST_FINAL_TEST=open`, E1 only), which writes `final-test.md` and `final-test.csv` to the job's artefact and
summary. Every other run, pull requests included, reads validation only.

**Optional, not run: the business effect of bias.** (The inventory simulation of section 7.3 is a different one: it compares
planning rules on new generated data, not the bias of each method on E1.) An inventory simulation on the 24 test weeks would replay each method's forecasts through the planning policy of section 5 (reorder point d̄ · L + SS, safety
stock z · σ · √(L + R), the class's service level), starting from the stock at the first test origin, with real lead times and
the actual demand. It would report stock-out weeks, fill rate and average stock per method and class, so the effect of a
systematic bias shows in stock rather than in scaled error, descriptively, without a hypothesis. It was optional and did not
fit the stage; it is future work (#631, section 10).

### 3.2 The gate on the served policy (ADR 0034 amendment 6)

What a class serves is the per-series choice, so the gate judges that policy, not the standalone model (owner, 4 December
2026, before the test set was opened; H1 and H2 are unchanged). To avoid selection optimism the policy is nested inside the
validation origins: each series chooses its method on origins 1-4 (a series too short to choose takes its class's best), and
that choice is scored on origins 5-6 against the best of the BA's five benchmarks on the same origins, at the 10 % threshold.
A class that passes serves each series' choice on origins 1-6; a class that fails serves each series' best of the eight
baselines. The test origins 7-8 are not used. The standalone model's own gate is shown for information.

**Limitation.** The score rests on two origins of 12 weeks each per series; the number of series scored is next to each
class, and a class under 30 series is a small sample whose figure is indicative only.

Results on E1 (`db/evaluation/E1/results/FullBacktest/policy.csv`, reproduced by the CI job "Forecast backtest at 2,000 SKUs"),
the final configuration (trial 21, ADR 0034 amendment 8; classes as of origin 5, from the weeks before it, amendment 7; 179
series without demand before origin 5 are in no class):

| Class | Series scored | Policy RMSSE (5-6) | Best BA benchmark (5-6) | Its RMSSE | Policy improvement | Passes | Standalone model passes | Served by the model after a pass |
|---|---:|---:|---|---:|---:|---|---|---:|
| Erratic (indicative: 12 series) | 12 | 0.630 | Croston | 0.619 | -1.8 % | no | no | 75.0 % |
| Intermittent | 5,289 | 0.731 | SES | 0.742 | +1.5 % | no | no | 62.0 % |
| Lumpy | 1,706 | 0.629 | SES | 0.628 | -0.2 % | no | no | 47.0 % |
| Smooth | 33 | 0.599 | Croston | 0.591 | -1.4 % | no | no | 72.7 % |

Trial 1 after the tree-overflow fix (F12), never adopted (kept for the record): erratic +0.6 %, intermittent −0.0 %, lumpy −0.3 %, smooth
−2.8 %; no class passes.

Trial 1 after the look-ahead fix, before the tree-overflow fix (kept for the record):

| Class | Series scored | Policy RMSSE (5-6) | Best BA benchmark (5-6) | Its RMSSE | Policy improvement | Passes | Standalone model passes | Served by the model after a pass |
|---|---:|---:|---|---:|---:|---|---|---:|
| Erratic (indicative: 12 series) | 12 | 0.634 | Croston | 0.619 | -2.5 % | no | no | 58.3 % |
| Intermittent | 5,289 | 0.743 | SES | 0.742 | -0.1 % | no | no | 62.3 % |
| Lumpy | 1,706 | 0.630 | SES | 0.628 | -0.3 % | no | no | 47.1 % |
| Smooth | 33 | 0.604 | Croston | 0.591 | -2.3 % | no | no | 66.7 % |

Before the fix (classes over the whole window, test weeks included; kept for the record):

| Class | Series scored | Policy RMSSE (5-6) | Best BA benchmark (5-6) | Its RMSSE | Policy improvement | Passes | Standalone model passes | Served by the model after a pass |
|---|---:|---:|---|---:|---:|---|---|---:|
| Erratic (indicative: 17 series) | 17 | 0.632 | Croston | 0.630 | -0.3 % | no | no | 70.6 % |
| Intermittent | 5,130 | 0.642 | SES | 0.642 | +0.1 % | no | no | 63.4 % |
| Lumpy | 1,878 | 0.908 | SES | 0.907 | -0.1 % | no | no | 48.2 % |
| Smooth (small sample) | 33 | 0.633 | Croston | 0.642 | +1.4 % | no | no | 67.6 % |

No class passes, in any of these versions: the honestly scored policy is within 2.5 % of the best BA benchmark, never 10 %
better. The system therefore serves the baselines, and the final configuration would serve 58.4 % of the series (4,113 of
7,040) if a class were promoted. The class sizes moved because a class now reads only the weeks before origin 5: the whole-window classes
had counted later weeks, so many series looked lumpy that were intermittent at origin 5, and the per-class RMSSE moved with
the membership. The per-series choice
on origins 1-6 (section 4) looks better than this because the same origins chose and scored it; the nested score removes that
optimism, which is why the gate uses it.

### 3.3 Test-period data in the choices (finding F11, found and resolved before the final test)

Found on 4 December 2026 while checking which origins the go-live weeks touch, before the test origins were scored. All three
were resolved before the final test: item 1 fixed, item 2 excluded from scoring, item 3 guarded by a pre-registered check.

1. **The demand class looked ahead (fixed).** The training classifies each series once over all 104 weeks (`ModelTrainer`), test
   weeks 88–103 included, and that class is a model feature at every origin, the grouping of the gate and the per-class
   tables, and the class-best fallback of short series. On E1, 87 of 7,219 series change class without the last two weeks,
   513 without the test weeks and 1,125 when classified on the weeks before origin 1. **Decided (owner, 4 December; ADR 0034
   amendment 7, its rules R1–R3):** the model feature uses the class from the weeks before each origin; what is scored is grouped
   by the class at the first scored origin of its set (validation as of origin 1, the nested gate as of origin 5, test as of
   origin 7), with a reported "no history" group; serving keeps the whole-window class. **Fixed on 4 December 2026**: E1's results
   are re-recorded (the data hash and the model hash are unchanged), and this report shows the old and new figures side by
   side (1.1, 2.1, 3.1, 3.2).
2. **The last two weeks are not demand.** Weeks 102–103 (2026-11-16 and 2026-11-23) are the demo's live counter sales after
   go-live: drawn without the seasonal weight and capped by the stock on hand, so censored sales from a different generator.
   They lie only in the horizon of test origin 8. **Decided (owner, 4 December):** they are excluded from scoring at every
   origin and for every method (amendment 7), so origin 7 is scored in full and origin 8 on its first 10 weeks;
   H1 and H2 are unchanged, and section 7.1 reports them with and without the exclusion side by side, the exclusion primary. E1
   itself is unchanged; the demo generator's fix is tracked in #406. **Built:** `BacktestDesign.Unscored` with
   `RollingOrigin.ScoreOn` leaves the periods out of every method's score at every origin; the evaluation job passes E1's two
   weeks (`EvaluationRun.UnscoredWeeks`), the weekly training none. The recorded validation results reproduce unchanged.

3. **Validation and test weeks overlap.** The validation horizons reach week 95 (origin 6), so test weeks 88–95 were
   validation targets of origins 5 and 6: each series chose its method on errors that include them, which favours exactly the
   per-series choice H1 tests. Inside the nested gate the same holds for weeks 80–87 (chosen on origins 1–4, scored on 5–6).
   **Decided (owner, 4 December; amendment 7 point 4):**
   - *The gate:* the overlap can only make the per-series policy look better than it is. The benchmark it is compared with
     is the best of five on the same origins (KPI-02's rule), a small optimism in the benchmark's favour, far below the 10 %
     margin. The policy still fails the gate in every class (section 3.2), so the conclusion that the gate correctly
     withholds the model holds.
   - *H1:* a pre-registered clean-weeks check on weeks 96–101 (section 3.1); a result for the per-series choice counts only
     if it also holds there. Built with the same mask: `BacktestDesign.IsCleanTestPeriod` and
     `RollingOrigin.Rescore` score the stored forecasts again on the clean weeks only, and `BacktestSummary.ByClass` gives
     the clean-weeks series counts per class; the final test ran it once (section 7.1).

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
| *Calendar group:* season phase (one-hot), seasonal weight and weeks to the harvest of the target week, from `ref.agro_calendar_week` | the agricultural season in Lithuania, more specific than the sine and cosine |
| *Peer group:* the 13-period mean demand of the other series of the same hub and category | pooled analogue demand: what similar parts at the hub sell, for sparse series with little history of their own |

The category, calendar and peer groups were added after the first backtest (2 December 2026); the part category reaches
Forecasting with `PartCatalogChanged` (additive `CategoryCode`), so the first model saw a constant category. Each group is
measured by an **ablation on the validation origins**: the model is backtested with all groups, with each group left out, and
with none of them (the first model's set), and its validation RMSSE per class is compared (CI job, `ablation.csv`; the table
is in section 6). A group that is off enters as a constant, which no tree splits on.

**The combination** TSB + model (the mean of the two forecasts per period) is one more candidate method: it competes per series
on validation like every other method and has its own row in the per-class tables. **How much of the forecast the model
serves** is therefore measured by the share of series whose chosen method uses it (the model alone or the mean), per class and
in total, on validation (`MethodChoices`; CI summary, `GET /api/v1/forecasting/models`, the model-comparison screen). Combining a statistical and a learned
forecast is a standard way to reduce the variance of either. Whether a class serves the per-series choice at all is decided by
the gate on the served policy (section 3.2, `forecast.promote_policy`), with the threshold fixed before any result; the
standalone model's own gate (`promote_model`) is recorded for information only.

No numeric scaling: trees split on thresholds and are invariant to monotone transformations of a feature; the categories are
one-hot encoded (the comparison with ML.NET's categorical splits is in section 6). A test changes the periods from t on
and shows the features do not move (no leakage).

**Reproducibility** (ADR 0034 amendment 4): training is single-threaded and seeded, and the rows enter in a fixed order, so the
same data and seed give the same model; the model's hash covers the entries of its zip, not the container's timestamps. A test
trains twice and requires the same hash and the same forecasts. Every model version records its **reproducibility record**: the git commit the code was built from (stamped into the assembly by the build), the SHA-256 of the training snapshot
(every series in order with its descriptors and weekly demand, the window and the demand-key revision) and the seed; the models
API returns it, and the same commit, data hash and seed give the same model hash. **Storage**: the model zip is kept in the database
(`forecast.ml_model_artifact`), written with its version and never loaded if its hash does not match; pinned models (the ones
behind this report's figures, listed in section 7) are never removed by retention.

**Training** (`forecasting.train`, weekly; `ModelTrainer`): the series are the hub × demand-key sums of sale + repair demand
of the last 104 complete weeks in Forecasting's own copy. The backtest retrains the model at each of the 8 origins on the weeks
before it and lets it compete with the eight baselines on the same origins; each series takes its method on validation, a
short series its class's best. One model is then trained on all 104 weeks and registered once per demand class with the
class's validation and test figures, and `forecast.promote_policy` activates a class only if its served policy, scored nested on
validation origins 5–6, beats the best of the BA's five benchmarks by at least 10 % (section 3.2; ADR 0034 amendment 6). A class
that fails serves each series' best baseline; `promote_model`'s verdict on the standalone model is recorded for information.
The full run on E1 is its own CI job (`tools/ml_backtest.sh`), whose summary holds the per-class table of section 7 and the
ablation.

**Hyperparameter search** (`HyperparameterSearch`, `ModelTuner`; job `forecasting.tune`, CI job "Hyperparameter search
at 2,000 SKUs"). A seeded random search of 24 trials: trial 0 is ADR 0034's starting set (300 trees, 31 leaves, 20 examples per
leaf, learning rate 0.05, Tweedie power 1.5); the others are drawn from trees 100–600, leaves 8–64, examples per leaf 5–50,
learning rate 0.02–0.2 on a log scale and Tweedie power 1.1–1.9. Each trial is backtested on the **validation origins 1–6
only** with every feature group, and scored by the series-weighted validation RMSSE over all 7,219 series; the lowest wins, ties
to fewer trees. Random search rather than AutoML: a fixed, reproducible budget, no extra package, every trial visible. The search
on E1 (`db/evaluation/E1/results/HyperparameterSearch/trials.csv`, reproduced by the CI job "Hyperparameter search at 2,000
SKUs"; trials in parallel, each training single-threaded and seeded), with the demand class at each origin (amendment 7) and
the tree-overflow defect fixed (finding F12, below; amendment 8); the last column is the same search before that fix, which
the defect distorted:

| Trial | Trees | Leaves | Min per leaf | Learning rate | Tweedie power | Validation RMSSE | Before the fix |
|---:|---:|---:|---:|---:|---:|---:|---:|
| **21 (chosen)** | 500 | 64 | 40 | 0.0655 | 1.86 | **0.6390** | 0.6859 (12th) |
| 17 | 600 | 43 | 48 | 0.0288 | 1.86 | 0.6510 | 0.7970 (23rd) |
| 10 | 600 | 43 | 14 | 0.0237 | 1.90 | 0.6519 | 0.8460 (24th) |
| 11 | 500 | 55 | 6 | 0.0347 | 1.79 | 0.6530 | 0.7883 (22nd) |
| 1 | 150 | 24 | 47 | 0.197 | 1.83 | 0.6601 | 0.6669 (1st) |
| 4 | 250 | 37 | 10 | 0.0665 | 1.73 | 0.6644 | 0.6759 |
| 6 | 400 | 54 | 5 | 0.0285 | 1.69 | 0.6667 | 0.7767 |
| 18 | 250 | 12 | 40 | 0.1669 | 1.76 | 0.6674 | 0.6710 |
| 14 | 500 | 19 | 33 | 0.0536 | 1.55 | 0.6743 | 0.6844 |
| 0 (ADR 0034) | 300 | 31 | 20 | 0.05 | 1.50 | 0.6767 | 0.6859 (11th) |
| … 14 more | | | | | | 0.6772–0.6937 | |

The chosen set is 5.6 % better than trial 0 on validation. The four best trials share a Tweedie power of 1.79–1.90 and many
trees (500–600) at slow learning rates: with the defect fixed, slow boosting with many trees fits intermittent demand best,
where before the defect cut such trials short (ADR 0034 amendment 8). Trial 1, chosen by every search before the fix,
falls to 5th.

**Learning curve** of the chosen set (tree count varied, the rest fixed; validation RMSSE over origins 1–6, RMSE in units on
origin 6's training and forecast rows):

![Learning curve of the FastTree model](figures/learning-curve.svg)

| Trees set | Validation RMSSE | Training RMSE | Validation RMSE | Trees trained (origin 6) | Last tree: leaves, summed split gain |
|---:|---:|---:|---:|---:|---|
| 25 | 0.7233 | 4.780 | 4.872 | 25 | 64, 49,832.7 |
| 50 | 0.6815 | 4.609 | 4.603 | 50 | 64, 17,162.4 |
| 100 | 0.6647 | 4.581 | 4.571 | 100 | 64, 10,239.7 |
| 150 | 0.6584 | 4.569 | 4.570 | 150 | 64, 5,555.7 |
| 200 | 0.6545 | 4.538 | 4.572 | 200 | 64, 6,739.3 |
| 400 | 0.6408 | 4.488 | 4.584 | 400 | 64, 2,397.7 |
| 600 | 0.6364 | 4.426 | 4.596 | 600 | 64, 2,566.4 |

The final configuration on E1 (`db/evaluation/E1/results/HyperparameterSearch/curve.csv`; tree counts read from the trained
ensemble, `TrainedTreeEnsemble.Trees.Count`). Every model now holds the trees it is set to. The validation RMSSE keeps falling to
600 trees while the training error falls and the validation RMSE in units rises slowly from about 150 trees: RMSE in units is
dominated by the few large series and RMSSE weights every series equally, so the model starts to overfit the large series while
it still improves on the small ones. The chosen 500 trees are the search's rule (the lowest validation RMSSE among the trials);
the curve is not used to pick a tree count afterwards, which would be a second, unplanned choice on the same validation origins.

**Finding F12, the flat curve of trial 1 (resolved, ADR 0034 amendment 8):** before the fix, trial 1's curve was identical from
150 trees up because origin 6's model stopped at 131 trees: one row's Tweedie gradient overflowed to NaN at round 132 (a leaf of
zero-demand rows set to log(0), clamped to −100 a round), so FastTree grew no further tree; the evidence (`tree-stop.md` in the
backtest CI job) and the fix (a maximum tree output of 1) are in amendment 8. Its figures, kept for the record: 0.6804, 0.6727,
0.6678, 0.6669, 0.6666, 0.6666, 0.6666 at 25 to 600 trees, with 25, 50, 100 and then 131 trees trained.

Before the fix (whole-window classes; kept for the record) the curve kept improving to 600 trees (validation RMSSE 0.6686,
0.6603, 0.6544, 0.6464, 0.6394, 0.6368 at 25, 50, 100, 200, 400, 600 trees) while the validation RMSE in units rose from about
50 trees: RMSE in units is dominated by the few large series and RMSSE weights every series equally, so the model was
overfitting the large series while still improving on the small ones. The class feature then carried information from the
later weeks, which may account for part of that improvement.

**Permutation feature importance** (`FeatureImportance`): each training shuffles every feature the model reads across the
validation rows of origin 6 (three seeded permutations; a categorical feature as a whole, not per one-hot slot) and measures how
much the RMSE in units rises, per demand class. It is stored with each version (`forecast.feature_importance`), returned by the
models API and listed in the CI summary (`importance.csv`); its bar chart is on the model screen and its reading in section 8. PFI measures
what the model relies on, not causation, and correlated features (the lags, the means, the peer demand) share their importance,
so a feature with a low score may still carry information another feature already gives.

**Grouped importance** (`FeatureImportance.ComputeGroups`) answers that: each group is shuffled as a whole, every
feature of it taken from the same other row, with the same seed, repeats and measure. The groups are the three added after the first
backtest (calendar, category, peer demand) and the series' own past in two parts (seasonal history: the season lag, mean, non-zero
rate and position; recent history: the short lags and means, the non-zero rate, the weeks since demand and the mean demand
size). It is computed by every training and listed in the CI summary next to the per-feature table and the ablation
(`importance-groups.csv`); a group whose features score low one by one but high together carries information the model can
take from either of them.

![Permutation feature importance per class](figures/importance.svg)

![Permutation importance of the feature groups per class](figures/importance-groups.svg)

- **The series' own past carries the model.** In every class the 52-week mean, the share of weeks with demand over 52
  weeks and the weeks since the last demand are the three most important features, and the seasonal and recent history are
  the two most important groups.
- **Peer demand is the one added group that matters** (fourth in every class); the calendar and the category groups add
  almost nothing once the series' own seasonal history is known, as the ablation in section 6 also shows.
- The scale differs per class (RMSE in units: a smooth series sells more), so each panel has its own axis.

**Inference** (`FeatureBuilder.ForecastRows`, `FastTreeModel.Predict`). A forecast run builds the model's
rows for the series it serves and scores them in one batch. Two choices were measured before and after on E1 in the CI job
"Forecast backtest at 2,000 SKUs" (`InferenceBenchmark`, run 47675588038), with the model forced on all 7,219 series
(86,628 rows, 12 horizons each). Forcing the model is part of the measurement only: the gate decides what a run serves, and on
E1 no class serves the model. Each figure is the median of three runs after a warm-up:

| Step | Before | After | Speed-up |
|---|---:|---:|---:|
| Features: every rolling window computed for each horizon → the history features once per series, only the target period's season features per horizon | 115 ms | 43 ms | 2.7× |
| Inference: a `PredictionEngine` called row by row, series after series → one batched `Transform` over an `IDataView` of all rows | 1,209 ms | 628 ms | 1.9× |

The rows are identical field for field (a unit test, and the job compares all 86,628), and the two inference paths give the same
forecasts (largest difference 0), so every recorded figure reproduces. The run uses the faster path of each step, and the job
fails if either stops being the faster one. For NFR02 this means that a run with the model on every series would add about
0.7 s to the 2.05 s the run takes on E1 today (read 1.02 s, plan 0.06 s, write 0.97 s), within the 6 s budget at 2,000 SKUs.

**NFR02 at 20,000 SKUs** (#488). NFR02 asks for one forecast run at 20,000 SKUs within 60 s. It was measured once (owner, 8 December 2026; a 4-hour box, no
model or configuration change) by the manual CI job "Forecast run at 20,000 SKUs" (input `scale_20000`, `ScaleRunTests`,
`tools/ml_backtest.sh` with `CATEGORY=ScaleRun`), run [48051416284](https://github.com/sgorgun/SmartSpare/actions/runs/48051416284)
on a GitHub-hosted Linux runner with 4 processors:

- **Data:** T001 at 20,000 SKUs (2,024,040 weekly demand rows, 70,311 hub × part pairs) in a freshly migrated database.
- **Training**, as the weekly job runs it (`FastTreeSettings.Chosen`, backtest and gate included): 70,228 series, 65.6 minutes,
  peak working set 6,431 MB. No demand class passes the gate on the demo data.
- **One forecast run**, in its own process so its memory is its own:

  | Series | Read | Features | Inference | Plan | Write | **Total** | Budget |
  |---:|---:|---:|---:|---:|---:|---:|---|
  | 70,228 | 10.17 s | 0 | 0 | 0.54 s | 6.68 s | **17.39 s** | 60 s, met under the current policy |

  Peak working set **437 MB** (132 MB of it before the run: the test host, EF's model and the connection); 1,418 MB allocated
  during the run.

**What the 17.4 s is, and what it is not.** 17.4 s is the time measured **under the current policy**: no demand class is
promoted by the gate, so no series is served by the model, and the features and inference phases are empty. It is not the time
of a run with the model on every series. That path was **not measured** at 20,000 SKUs: the 2,000-SKU measurement above
(43 ms features and 628 ms inference for 7,219 series) extrapolates to about 7 s more for 70,228 series, about 24 s in all.
So the run is within the 60 s budget as measured under the current policy, and by that extrapolation, not by a
measurement, also with the model on every series. Read and write grow about linearly with the series (×9.7 against E1's run at 2,000 SKUs). The figure is one run
on one runner, a measurement, never a recorded figure.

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
backtest summary, the model screen). The zero forecast is the extreme: low RMSSE on very sparse series, but a
bias of −1 scale unit, which is a stock-out policy.

**Small samples.** The erratic class of E1 is small at every origin (15 series as of origin 1, 12 as of origin 5, 16 as of
origin 7), so its figures are indicative only; smooth (51, 33 and 50) is above the limit but close to it in the gate. Small classes
are cited with that caveat wherever they appear (a class under 30 series is marked in every table).

A series whose history is constant has no scale and gets no score; it is counted, never dropped silently. **MAPE is never used**:
it is undefined on zero periods, which are three quarters of the data. Code: `Accuracy`; tests: `EvaluationTests`.

The **80 % interval** comes from the 10 % and 90 % quantiles of the chosen methods' backtest errors per demand class and horizon
band (weeks 1–4, 5–8, 9–12); **σ** for the safety stock is a series' one-step-ahead RMSE, never below its class median; safety
stock is z · σ · √(L + R) and the reorder point d̄ · L + SS (`ForecastUncertainty`, `StockPolicy`; tests: `PlanningMathTests`).

## 6. Preprocessing and its measured impact

Each preprocessing step is stated with its effect on validation. The steps E1 cannot show are
stated with the reason instead of measured (owner, 7 December 2026). Encoding and feature selection are measured as ablation
variants on validation origins 1–6, only in the runs that also run the ablation (push to `main`, nightly, manual), never on
a pull request.

**Cleaning: stated, not measured on E1.** Each effect is nil by construction:
- **Exceptional demand** (US08). Lines a planner flags are left out of Forecasting's demand copy. E1 was exported from that
  copy after the flagged lines had been removed, so there is nothing to put back. Its effect on real outliers was measured
  on Car Parts (section 7.2): the same rule removes 171 months, one in each of 171 series; the statistical baselines gain a
  little, the model and the mean lose a little, and every change is below 3 % of RMSSE.
- **The planned-kit split** (ADR 0034 decision 2). The planned kits of service orders leave the series and enter through the
  maintenance projection. In E1 they are 27 hub-weeks and 338 of 919,703 units (0.04 %).
- **Pooling by the demand key** (ADR 0027). Superseded and interchangeable parts pool into one series. E1 has one demand-key
  row and no pooled group.

**Scaling: none, by design.** Trees are invariant to monotone scaling of their inputs. The baselines and the metrics work on
the raw scale, and RMSSE and MASE scale every series by its own in-sample naive error (section 5).

**Feature extraction, measured by ablation.** The three feature groups added after the first backtest (section 4) are each
left out in turn, and all three together, and the model is backtested on validation origins 1–6 (classes as of origin 1). A
positive change means the model is worse without the group. From `db/evaluation/E1/results/FullBacktest/ablation.csv`,
reproduced exactly by every run that runs the ablation:

| Class | Series | All groups (RMSSE) | Without category | Without calendar | Without peer demand | Without all three |
|---|---:|---:|---:|---:|---:|---:|
| Intermittent | 5,236 | 0.6546 | +0.0008 | −0.0022 | +0.0031 | +0.0061 |
| Lumpy | 1,561 | 0.5874 | −0.0003 | −0.0001 | +0.0016 | +0.0007 |
| Smooth | 51 | 0.6400 | −0.0007 | +0.0080 | −0.0013 | +0.0066 |
| Erratic (n < 30, indicative) | 15 | 0.5747 | +0.0014 | +0.0030 | −0.0027 | +0.0021 |

- **Peer demand helps most** in the two large classes: without it the model is 0.5 % worse in intermittent and 0.3 % in
  lumpy.
- **The calendar group** adds little where the series' own seasonal history and the season position already carry the one
  seasonal curve of E1 (section 2.2): leaving it out is slightly better in intermittent (−0.3 %) and worse in smooth
  (+1.3 %).
- **The three groups together** improve the intermittent class by 0.9 % (0.6607 without them). Every effect is at most 1.3 %
  of RMSSE, consistent with what the synthetic data can carry (section 2.2). The groups stay in the frozen configuration:
  they were fixed before the final test, and dropping one would be a new choice on the same validation origins.

**Encoding, measured.** Categories (hub, category, brand, demand class, season phase) are one-hot encoded for the served
model. The variant lets FastTree split on groups of categories itself (`CategoricalSplit`).

**Feature selection, measured.** The variant drops every feature whose permutation importance on the recorded validation
rows (`importance.csv`), averaged over the classes and weighted by their series as of origin 1, is zero or below:
`LagSeason`, `Lag13`, `Lag1`, `Brand` and `SeasonPhase`. The rule was fixed before the variant ran.

Model validation RMSSE (origins 1–6), each variant against the served model (the ablation's "All" row). A negative change means
the variant is better. From `db/evaluation/E1/results/FullBacktest/preprocessing.csv`, reproduced exactly by every run that
runs the ablation:

| Class | Series | Categorical splits | Without the 5 lowest-importance features |
|---|---:|---:|---:|
| Intermittent | 5,236 | 0.6497 (−0.0049) | 0.6567 (+0.0022) |
| Lumpy | 1,561 | 0.5848 (−0.0026) | 0.5875 (+0.0002) |
| Smooth | 51 | 0.6346 (−0.0054) | 0.6373 (−0.0027) |
| Erratic (n < 30, indicative) | 15 | 0.5702 (−0.0045) | 0.5756 (+0.0009) |

- **Categorical splits** lower the model's validation RMSSE slightly in every class: 0.4–0.8 % of the served model's value.
- **Dropping the five features** changes it by −0.4 % to +0.3 %. They carry no measurable information on this data, which
  agrees with their importance.

**What this changes: nothing.** The configuration was frozen before the final test (section 3.1), and the
gate requires the served policy to beat the strongest benchmark by 10 % while it lies within 1.8 % of it (section 3.2), far
more than either effect could close. These are
measurements of the preprocessing, not a new choice on the same validation origins. Adopting categorical splits would be a
change of the configuration, with a new search, for real data (section 10).

**Demand occurrence, forecast against actual** (validation origins 5–6, for each series' chosen method). A week is
forecast to have demand when the forecast is at least 0.5. Descriptive only; the test origins were opened once, for the final
test (section 7.1). From `occurrence.csv`:

| Class | Weeks | Hit | False alarm | Missed | Correct zero | Precision | Recall | Accuracy |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Intermittent | 125,664 | 26,645 | 18,855 | 8,160 | 72,004 | 0.586 | 0.766 | 0.785 |
| Lumpy | 37,464 | 14,689 | 9,869 | 1,722 | 11,184 | 0.598 | 0.895 | 0.691 |
| Smooth | 1,224 | 622 | 134 | 26 | 442 | 0.823 | 0.960 | 0.869 |
| Erratic (n < 30) | 360 | 312 | 48 | 0 | 0 | 0.867 | 1.000 | 0.867 |
| All classes | 164,712 | 42,268 | 28,906 | 9,908 | 83,630 | 0.594 | 0.810 | 0.764 |

![Demand occurrence, forecast against actual](figures/occurrence.svg)

Reading:
- **The chosen methods find most weeks with demand** (recall 0.81): a smoothed rate above 0.5 marks the week.
- **Four in ten weeks they mark have none** (precision 0.59). That is what a forecast of the expected value does on
  intermittent demand: it spreads a rare demand over the weeks around it.
- **The forecast is an expected quantity, not a yes/no prediction.** The matrix shows how it behaves, not how it is judged
  (RMSSE and bias are, section 5).

**Forecast against actual and residuals** (the same origins and methods; `weekly-totals.csv`, `residuals.csv`):

![Forecast against actual demand](figures/forecast-actual.svg)

![Residuals of the chosen methods](figures/residuals.svg)

- **The summed forecast is flatter than the demand** and below it in most weeks of origins 5–6 (the summer and harvest weeks of E1).
  This is the negative scaled bias of the intermittent class in section 5, seen in units.
- **Most series-weeks are within one unit of the actual:** 107,249 of 164,712 residuals lie in [0, 1).
- **The tails are long on both sides:** 2,790 weeks are under-forecast by more than 10 units and 1,901 over-forecast by 10
  or more. Those are rare large orders, which a forecast of the expected value cannot anticipate.

## 7. Results and comparison

### 7.1 The final test on E1 (pre-registered, section 3.1)

**The run.** Run once on 7 December 2026, on the owner's go: CI run
[47865185043](https://github.com/sgorgun/SmartSpare/actions/runs/47865185043), started manually at 16:20 UTC from `main` at
commit `372e119` with the input `final_test` (and `search=false`). Nothing else merged to `main` until these results were
recorded. The raw output, unchanged: the run's `ml-backtest` artefact (`final-test.md`, `final-test.csv`, kept by GitHub until 7
March 2027) and its copy in [`db/evaluation/E1/results/FinalTest`](../../db/evaluation/E1/results/FinalTest/final-test.md).
Every figure below comes from that output; the intervals are given to four decimals as printed, and `final-test.csv` has six.

- **The model.** E1's training data `5ef7e393dd7b0dd96142a9787d065c78f3b5b27b4a4085f344c31791b4436c9c`, model hash
  `13abaeaf4bc40e9dcf0afa489425cba3a8647e1bd04432a2945f90f8660e6507`, model versions 1–4 (one per class: smooth, erratic,
  intermittent, lumpy) in the job's database, trial 21, seed 2026. The model hash matches `main`'s previous push run
  (47839387067).
- **Reproduction first.** In the same job, before the test origins were read, every recorded validation figure of E1
  reproduced exactly (`backtest.csv`, `choices.csv`, `policy.csv`, `importance.csv`, `importance-groups.csv`, `ablation.csv`
  and the data hash).
- **The run's status.** The run as a whole shows *cancelled*. The job reached its 45-minute limit in the step after the final
  test: the smoke check on demo data, which only manual and scheduled runs add (finding F33; the limit was raised afterwards). By then the E1 step had
  passed and the results had been uploaded. Test figures existed, so under the owner's rule there was no rerun.

**What was compared.** These choices were fixed before the run (section 3.1):
- The best single method per class, from the validation table (classes as of origin 1), is the TSB + model mean in every
  class, and it is also the "no history" rule.
- Classes are taken as of origin 7. Of the 7,219 series:
  - smooth 50, erratic 16, intermittent 5,287, lumpy 1,764 (7,117 in all; every one has a score);
  - "no history" 102, of which 75 have no scale and are left out of every comparison, and 27 are reported beside Δ₁.
- Δ₁ = per-series choice − best single method (mean test RMSSE); a negative Δ₁ favours the per-series choice.
- Δ₂ = |the mean's class test bias| − |the class test bias of TSB or SES|; a negative Δ₂ means the mean's bias is smaller.
- Intervals: a paired bootstrap over series, 10,000 resamples, seed 2026, 95 % percentile.

**Verdicts.** These are on the primary scoring: weeks 102–103 not scored, single method by the class as of origin 7.

| Hypothesis | Group | Estimate [95 %] | Clean weeks 96–101 [95 %] | Every week [95 %] | Verdict |
|---|---|---|---|---|---|
| **H1 (primary)** | All classes (n = 7,117) | −0.0017 [−0.0036, +0.0005] | −0.0067 [−0.0092, −0.0040] | −0.0001 [−0.0020, +0.0020] | **Inconclusive** |
| H1a | Intermittent (n = 5,287) | −0.0026 [−0.0046, −0.0003] | −0.0067 [−0.0093, −0.0038] | −0.0010 [−0.0029, +0.0012] | **Supported** |
| H1a | Lumpy (n = 1,764) | +0.0006 [−0.0039, +0.0061] | −0.0071 [−0.0132, −0.0002] | +0.0022 [−0.0023, +0.0076] | **Inconclusive** |
| H1b | ML-served (n = 4,190) | −0.0048 [−0.0055, −0.0042] | −0.0108 [−0.0120, −0.0096] | −0.0030 [−0.0036, −0.0024] | **Supported** |
| H2 | Intermittent (n = 5,287) | vs TSB +0.0389 [+0.0339, +0.0441]; vs SES +0.0576 [+0.0483, +0.0685] | — | vs TSB +0.0527 [+0.0477, +0.0578]; vs SES +0.0714 [+0.0621, +0.0823] | **Contradicted** |
| H2 | Lumpy (n = 1,764) | vs TSB −0.0308 [−0.0383, −0.0237]; vs SES −0.0169 [−0.0317, −0.0034] | — | vs TSB −0.0471 [−0.0545, −0.0400]; vs SES −0.0331 [−0.0480, −0.0197] | **Supported** |
| **H2 (overall)** | Intermittent and lumpy | | | | **Contradicted** |
| H2a | Intermittent (n = 5,287) | test bias −0.167; reference −0.259 ± 0.10 | — | −0.164 | **Supported** |
| H2a | Lumpy (n = 1,764) | test bias +0.044; reference −0.018 ± 0.10 | — | +0.034 | **Supported** |

How each verdict follows from the pre-registered rules (section 3.1, ADR 0034 amendments 7 and 9):
- **H1.** The primary interval contains 0: *inconclusive*.
- **H1a, intermittent.** The primary interval is below 0, and so is the clean-weeks one: *supported*.
- **H1a, lumpy.** The primary interval contains 0: *inconclusive*.
- **H1b.** The primary interval is below 0, and so is the clean-weeks one: *supported*.
- **H2.**
  - Intermittent: both intervals are above 0, *contradicted*.
  - Lumpy: both intervals are below 0, *supported*.
  - Overall: contradicted in one judged class, so *contradicted*.
- **H2a.** Each class's test bias lies within ±0.10 of its reference: *supported* in both.

The every-week column is the pre-registered sensitivity without the exclusion; it is reported, not judged.

**The sensitivity by the origin-1 class** gives the same figures as the primary in every table (`final-test.md`, the three
"class as of origin 1" sections). The validation mapping takes the same method, the TSB + model mean, for every class and for
"no history". So a series compares with the same single method whichever class it is assigned.

**Δ₁ per class.** In each cell: per-series choice RMSSE / single method RMSSE; then Δ₁ [95 %]. The single method is chosen
by the class as of origin 7.

| Group | Series | Primary (weeks 102–103 not scored) | Clean weeks 96–101 | Every week |
|---|---:|---|---|---|
| All classes | 7,117 | 0.5807 / 0.5824; −0.0017 [−0.0036, +0.0005] | 0.4474 / 0.4540; −0.0067 [−0.0092, −0.0040] | 0.5837 / 0.5838; −0.0001 [−0.0020, +0.0020] |
| Smooth | 50 | 0.4914 / 0.4823; +0.0091 [−0.0000, +0.0212] | 0.4874 / 0.4812; +0.0061 [−0.0019, +0.0157] | 0.5275 / 0.5186; +0.0088 [+0.0004, +0.0202] |
| Erratic (n < 30, indicative) | 16 | 0.5765 / 0.5685; +0.0080 [−0.0063, +0.0231] | 0.5881 / 0.5816; +0.0065 [−0.0127, +0.0279] | 0.6068 / 0.5967; +0.0101 [−0.0053, +0.0267] |
| Intermittent | 5,287 | 0.5867 / 0.5893; −0.0026 [−0.0046, −0.0003] | 0.4428 / 0.4494; −0.0067 [−0.0093, −0.0038] | 0.5887 / 0.5896; −0.0010 [−0.0029, +0.0012] |
| Lumpy | 1,764 | 0.5654 / 0.5647; +0.0006 [−0.0039, +0.0061] | 0.4587 / 0.4659; −0.0071 [−0.0132, −0.0002] | 0.5701 / 0.5679; +0.0022 [−0.0023, +0.0076] |
| ML-served | 4,190 | 0.6085 / 0.6133; −0.0048 [−0.0055, −0.0042] | 0.4495 / 0.4603; −0.0108 [−0.0120, −0.0096] | 0.6121 / 0.6151; −0.0030 [−0.0036, −0.0024] |
| No history (beside Δ₁, not in it) | 27 | 0.0632 / 0.0632; 0.0000 [0.0000, 0.0000] | 0.0099 / 0.0099; 0.0000 [0.0000, 0.0000] | 0.0581 / 0.0581; 0.0000 [0.0000, 0.0000] |

Smooth's primary lower bound prints as 0.0000 in `final-test.md`; the CSV gives −0.000022.

**Bias per class.** Mean scaled test bias of each method, and Δ₂ [95 %]. Smooth and erratic are reported but not judged.

| Class | Series | Primary: mean / TSB / SES | Δ₂ vs TSB | Δ₂ vs SES | Every week: mean / TSB / SES | Δ₂ vs TSB | Δ₂ vs SES | H2a reference |
|---|---:|---|---|---|---|---|---|---:|
| Smooth | 50 | +0.120 / +0.117 / +0.180 | +0.0038 [−0.0239, +0.0297] | −0.0594 [−0.1010, −0.0180] | +0.075 / +0.091 / +0.154 | −0.0155 [−0.0419, +0.0092] | −0.0787 [−0.1186, −0.0382] | — |
| Erratic (n < 30, indicative) | 16 | +0.226 / +0.269 / +0.289 | −0.0424 [−0.0901, +0.0033] | −0.0626 [−0.1306, −0.0005] | +0.196 / +0.250 / +0.270 | −0.0544 [−0.1010, −0.0096] | −0.0746 [−0.1419, −0.0132] | — |
| Intermittent | 5,287 | −0.167 / −0.128 / −0.109 | +0.0389 [+0.0339, +0.0441] | +0.0576 [+0.0483, +0.0685] | −0.164 / −0.111 / −0.093 | +0.0527 [+0.0477, +0.0578] | +0.0714 [+0.0621, +0.0823] | −0.259 |
| Lumpy | 1,764 | +0.044 / +0.075 / +0.061 | −0.0308 [−0.0383, −0.0237] | −0.0169 [−0.0317, −0.0034] | +0.034 / +0.081 / +0.067 | −0.0471 [−0.0545, −0.0400] | −0.0331 [−0.0480, −0.0197] | −0.018 |

**Not pre-registered** (observations from the same output; no verdict rests on them):
- **Lumpy's H2a.** The lumpy class's test bias of the mean is positive (+0.044), while its validation reference is negative
  (−0.018). H2a is measured only as the distance to the reference (0.062, within 0.10), so the sign is not part of its verdict.
- **Clean weeks.** On the clean weeks 96–101, the per-series choice's intervals for H1 (all classes) and for lumpy lie below 0.
  The clean-weeks rule decides only whether a favourable primary result stands, so neither changes a verdict.

**Discussion: statistical support against practical size** (interpretation, not a pre-registered result). The
relative sizes below are Δ divided by the single method's mean RMSSE in the same group, computed from `final-test.csv`.
Every supported effect on the primary scoring is below 1 % of RMSSE:

| Hypothesis | Group | Primary: Δ₁ relative [95 %] | Clean weeks | Every week |
|---|---|---|---|---|
| H1 | All classes | −0.29 % [−0.63 %, +0.08 %] | −1.47 % [−2.02 %, −0.88 %] | −0.02 % [−0.34 %, +0.35 %] |
| H1a | Intermittent | −0.44 % [−0.78 %, −0.05 %] | −1.48 % [−2.06 %, −0.85 %] | −0.16 % [−0.49 %, +0.21 %] |
| H1a | Lumpy | +0.11 % [−0.69 %, +1.08 %] | −1.53 % [−2.83 %, −0.05 %] | +0.38 % [−0.40 %, +1.33 %] |
| H1b | ML-served | −0.79 % [−0.89 %, −0.69 %] | −2.35 % [−2.60 %, −2.09 %] | −0.48 % [−0.59 %, −0.38 %] |

- **H1.** H1a (intermittent) and H1b are statistically supported because thousands of paired series make the intervals narrow.
  The improvements themselves are small: 0.44 % and 0.79 % of RMSSE on the judged scoring. On the clean weeks they are 1.5 %
  and 2.3 %. Each is an order of magnitude below the 10 % the gate requires before the model serves, so the gate's decision
  and the test agree.
- **H2.** The differences are larger in relative terms, because a class's bias is a small number to begin with.
  - Intermittent: the mean's absolute test bias (0.167 scale units) is 1.30 times TSB's (0.128) and 1.53 times SES's (0.109).
  - Lumpy: it is 0.59 times TSB's (0.044 against 0.075) and 0.72 times SES's (0.061).

  In absolute terms each difference is 0.017–0.058 of a series' in-sample naive one-step error. What such a bias does to
  stock is the subject of the optional inventory simulation of section 3.1 (#631, not run), not of this test.

### 7.2 Car Parts (real data, external validity)

**The run.** The protocol of ADR 0034 amendment 10 was committed before any code that could produce a figure. The first run is
CI run [47963025574](https://github.com/sgorgun/SmartSpare/actions/runs/47963025574) (8 December 2026); its results are recorded unchanged in `db/evaluation/CarParts/results`, and every later run only
reproduces them exactly. That run shows as *failed* on GitHub by design: a first run writes its results to the artefact and
fails until they are committed (`tools/carparts_backtest.sh`), so no result enters the repository without a reviewed commit.
- **Dataset:** Car Parts, 2,674 monthly series of a US car-parts retailer, January 1998 to March 2002 (Godahewa et al., Monash
  Forecasting Archive, doi:10.5281/zenodo.4656022, CC BY 4.0; `db/evaluation/CarParts/README.md`).
- **Primary:** the 2,509 series without a missing month. **Sensitivity:** all 2,674 with a missing month as 0.
- **Configuration:** E1's frozen configuration (trial 21), every feature group but the agricultural calendar, monthly design
  (origins at months 25–39, horizon 12, validation origins 1–6, test origins 7–8).
- **Descriptive only:** nothing is judged here (H1 and H2 were judged once, on E1), and nothing was tuned on Car Parts.

**Class mix** (`classes.csv`, primary):

| Classes as of | Intermittent | Lumpy | Smooth | Erratic | No history |
|---|---:|---:|---:|---:|---:|
| The whole series | 2,159 | 333 | 13 | 4 | — |
| Origin 1 (validation tables) | 1,817 | 175 | 211 | 31 | 275 |
| Origin 7 (test tables) | 2,173 | 264 | 37 | 16 | 19 |

Like E1, the data are mostly intermittent; the smooth and erratic classes are small samples (n < 30 at origin 7 for erratic).

**Test RMSSE and scaled bias of the best methods per class** (`backtest.csv`, primary; classes as of origin 7):

| Class (series) | 1st | 2nd | 3rd | 4th |
|---|---|---|---|---|
| Intermittent (2,173) | FastTree 0.6229 (bias −0.337) | TSB + model mean 0.6266 (−0.188) | Zero 0.6425 (−0.582) | SES 0.6456 (−0.069) |
| Lumpy (264) | FastTree 0.3793 (−0.139) | TSB + model mean 0.3848 (+0.049) | Zero 0.3984 (−0.361) | SES 0.4020 (+0.122) |
| Smooth (37) | FastTree 0.6169 (+0.005) | TSB + model mean 0.6224 (+0.141) | SES 0.6680 (+0.167) | TSB 0.6714 (+0.277) |
| Erratic (16, indicative) | FastTree 0.3754 (−0.001) | MA(3) 0.3942 (+0.094) | SES 0.3994 (+0.197) | TSB + model mean 0.4049 (+0.177) |

On real data the standalone model is the most accurate method on test in every class. The zero-filled sensitivity agrees in
the large classes: intermittent FastTree 0.5905, the mean 0.5918, zero 0.5997; lumpy 0.3761, 0.3801, 0.3838.

**The gate on the served policy** (`policy.csv`, validation, chosen on 1–4 and scored on 5–6):

| Class | Series | Policy RMSSE | Best benchmark | Benchmark RMSSE | Improvement | Passes the 10 % gate |
|---|---:|---:|---|---:|---:|---|
| Intermittent | 2,162 | 0.6554 | SES | 0.6762 | 3.1 % | no |
| Lumpy | 234 | 0.3800 | Zero | 0.3981 | 4.6 % | no |
| Smooth | 62 | 0.6966 | SBA | 0.7740 | 9.995 % to just under 10.000 % (0.1000 in the CSV) | no |
| Erratic (indicative) | 23 | 0.4592 | Zero | 0.4274 | −7.5 % | no |

The policy improves more on the best benchmark than on E1 (−1.8 % to +1.5 %, section 3.2), but the gate still promotes no
class. Smooth lies at the threshold but below it. `policy.csv` records its improvement with four decimals as 0.1000, so the
unrounded value is at least 9.995 %. The gate compares the unrounded RMSSEs (the policy must be at most 0.9 × the benchmark's)
and did not pass it, so the value is below 10.000 %. The run recorded no more digits, and nothing is re-run to find them.

**The model share and the gate.** "Model share 67.6 %" is the share of series whose own validation choice uses the model,
alone or in the TSB + model mean: 1,697 of 2,509 (`choices.csv`, by the class over the whole series). It measures how often
the model wins a series' own backtest. It is **not** the share the model serves. A class serves those per-series choices only
if its policy passes the gate. No class passed here, so in production every Car Parts series would be served its best
baseline and the model would serve **none** of them. The column `served_share` in `policy.csv` is the share the model would
serve in each class after a pass. Both statements hold together: the model often wins single series, but the per-series
policy built from those wins is not 10 % better than the best benchmark in any class.

**Per-series choice against the best single method per class** (`selection.csv`; the method of the validation table by the
class as of origin 1, applied by the class as of origin 7; paired bootstrap, 10,000 resamples, seed 2026, 95 %):

| Group | Series | Every test month: Δ₁ [95 %] | Clean months 47–50: Δ₁ [95 %] |
|---|---:|---|---|
| All classes | 2,490 | −0.0043 [−0.0065, −0.0020] | −0.0049 [−0.0084, −0.0014] |
| Intermittent | 2,173 | −0.0051 [−0.0074, −0.0028] | −0.0054 [−0.0090, −0.0015] |
| Lumpy | 264 | −0.0000 [−0.0084, +0.0098] | −0.0053 [−0.0154, +0.0047] |
| Model-served | 1,678 | −0.0023 [−0.0034, −0.0013] | −0.0079 [−0.0099, −0.0060] |
| Zero-filled, all classes | 2,655 | −0.0061 [−0.0085, −0.0036] | +0.0091 [+0.0050, +0.0133] |

The primary figures repeat E1's pattern with intervals below 0 overall and in the intermittent class, about 0.7 % of the
single method's RMSSE (0.5993).

**The advantage is not robust to the missing-value treatment.** With the missing months filled with 0, Δ₁ on every test month
stays below 0 (−0.0061), but on the clean months 47–50 its sign flips: **+0.0091 [+0.0050, +0.0133]**, an interval wholly
above 0, so there one method per class beats the per-series choice. The advantage on the clean months therefore depends on how
the missing months are treated, and no claim of a general Car Parts advantage is made.

**The mean's test bias against TSB and SES** (`bias.csv`; Δ₂ = |mean's bias| − |other's bias|, negative: the mean's bias is
smaller):

| Class | Mean | TSB | SES | Δ₂ vs TSB [95 %] | Δ₂ vs SES [95 %] |
|---|---:|---:|---:|---|---|
| Intermittent | −0.188 | −0.039 | −0.069 | +0.149 [+0.143, +0.154] | +0.119 [+0.106, +0.132] |
| Lumpy | +0.049 | +0.237 | +0.122 | −0.188 [−0.207, −0.169] | −0.073 [−0.113, −0.037] |
| Smooth | +0.141 | +0.277 | +0.167 | −0.136 [−0.184, −0.076] | −0.026 [−0.088, +0.033] |
| Erratic (indicative) | +0.177 | +0.354 | +0.197 | −0.178 [−0.217, −0.136] | −0.021 [−0.116, +0.076] |

This is the same pattern as E1's test (section 7.1). The mean's absolute bias is larger than TSB's and SES's in the
intermittent class, where it under-forecasts, and smaller in the lumpy class.

**Exceptional-demand cleaning on real outliers** (`cleaning.csv`, `cleaning-removed.csv`; the US08 rule on the history before
each origin, scored on the raw actuals). Before the last origin it removes 171 months, one in each of 171 series. Test RMSSE
with against without cleaning:
- **Statistical baselines gain a little:** in the intermittent class −0.0010 to −0.0014 (TSB, SES, Croston, SBA); in the lumpy
  class −0.0027 to −0.0112, most for Croston and SBA.
- **The model and the mean lose a little:** +0.0012 to +0.0025.
- **The zero forecast is unchanged.**

Removing the outliers helps the methods that average the history and slightly hurts the model, which already damps single
large values (maximum tree output 1, Tweedie loss). In every case the effect is below 3 % of RMSSE, small against the
differences between the methods.

**Not pre-registered (observations).**
- On Car Parts the standalone model beats the combination with TSB in every class on test, while on E1 the combination was
  the best single method in all four classes on validation (section 1.1). Real monthly sales give the model more to learn
  than E1's single seasonal curve (section 2.2).
- Even so, the served policy stays short of the gate's 10 % in every class, so in production the statistical methods would
  still serve these series.
- The cross-check with the owner's earlier single-holdout analysis of Car Parts (ADR 0034 amendment 10 point 6) was not made:
  that analysis script is not in the repository, so there is nothing to reproduce it with. The figures above stand on their
  own and are reproduced exactly by CI.


### 7.3 The inventory simulation (simulated business effect)

A forecast matters through the stock it leads to. The inventory simulation (#645) runs the production planning code on ten generated
datasets, with a [protocol](SIMULATION_PROTOCOL.md) fixed before the first run. E1, the gate and the model were not touched. The full
results: [SIMULATION_RESULTS.md](SIMULATION_RESULTS.md).

**The result does not show the effect of the ML model.** The gate passed in 1 of 360 checks, and the model made 0.002 % of the
forecasts. In practice the result shows the planning rules, the transfers and the statistical forecasts.

| Simulated, pieces, peak months of year 1 | Fill rate (95 % interval) | Average stock value |
|---|---:|---:|
| Today's rules (AS-IS) | 74.99 % (74.48 to 75.50) | EUR 5.70 M |
| SmartSpare with the served forecast | 82.38 % (82.02 to 82.74) | EUR 5.41 M |
| SmartSpare with the best benchmark forecast of each class | 84.36 % (83.93 to 84.78) | EUR 5.81 M |
| SmartSpare with the ungated ML choice, for information only | 83.85 % (83.47 to 84.24) | EUR 5.15 M |

- **KPI-01 is not met:** 82.38 % against a target of 92.0 %.
- **KPI-02 stays not met.** Its first condition is not met in any class (section 3.2). Its second one, no lower fill rate, is not met
  either: the served forecast is 1.98 points below the benchmark forecast (1.78 to 2.18). The BA sets no margin; the 0.5 points allowed
  are our choice. In practice this compares two choices of statistical methods. The cause of the difference was not tested.
- **The ungated run changes neither the gate nor a verdict.** Against the served policy it is 1.48 points higher in the peak of year 1 and
  0.62 points lower outside the peak.

## 8. Explainability, data bias and ethical use

**Explainability.** The model's decisions are explained at four levels, all from the pipeline:
- **Per feature and per group (global):** permutation importance per class on the validation rows of origin 6, per feature
  and per feature group (section 4, [figure](figures/importance.svg)), also as a bar chart with its table on the model
  screen. The low-importance features and their measured effect when dropped are in section 6.
- **Per forecast (local):** every feature's contribution to one forecast of the model, below.
- **Per method:** each series' chosen method, its validation scores and the gate's decision (section 3.2, the model screen).
- **Per recommendation:** "Explain calculation" shows each proposal's forecast, stock position, lead time, safety stock and
  the four demand drivers (the recommendation cards; user story US09 of the business analysis).

**The local explanation: ML.NET's feature contributions.** For a single forecast, ML.NET's `CalculateFeatureContribution`
attributes the model's score to its features along the path the row takes through each tree: at every node that splits on a
feature, the feature is credited with the change in the tree's output when the other branch is taken, summed over the 500
trees (`FeatureContributions`, unit-tested in `FeatureContributionsTests`).
- **What it is, and what it is not.** It is ML.NET's tree-path attribution, related to SHAP values (both explain a tree
  ensemble's score along the decision path) but not the same: it does not average over the orders in which features could
  enter, so the contributions do not add up to the score. They are in the model's raw score, which is the logarithm of the
  forecast under the Tweedie loss (checked on the model itself to 1e-7), so a positive contribution raises the forecast.
  Because they are not additive, read their **ranking and sign**, not their size as a share of the forecast.
- **Why this method.** It is native to ML.NET, so it explains the exact model that is trained and stored, with no second
  runtime (SHAP and LIME are Python libraries) and no export of the model; and it is deterministic, so the CI job reproduces
  it exactly like every recorded figure. SHAP's TreeExplainer would give additive values, but it reads the trees of Python
  libraries (XGBoost, LightGBM, scikit-learn); using it here would mean converting ML.NET's trees into one of those formats,
  a second copy of the model to keep in step with the one that serves.
- **Read-only.** It is computed on the trained models after training; nothing of the training changes. The CI job writes it
  for the final model's 12-week forecasts of the busiest series of each class (`contributions.csv`; the busiest series by
  total demand, a rule fixed before any contribution was computed) and summarised per class over every validation row of
  origin 6, the rows of the permutation importance (`contributions-summary.csv`).

![Why the model forecasts this: one forecast explained](figures/contributions.svg)

*One forecast.* The busiest intermittent series of E1, engine oil RE500638 at the Šiauliai depot (78 of the 104 weeks with
demand, 2,360 litres in all; its 20-litre packs make the sizes vary enough for the intermittent class), is forecast at 13.3
litres for the first week after the window. Its recent selling raises the forecast most (weeks since demand, weeks with
demand over 52 and over 13 weeks, the 52-week mean); the seasonal weight and the season position lower it, because that week
(the end of November) has the winter weight of 0.5 (section 2).

*Over the validation rows* (mean size of the contributions, `contributions-summary.csv`):

| Class | Rows | 1st | 2nd | 3rd | 4th |
|---|---:|---|---|---|---|
| Intermittent | 62,832 | weeks since demand 9.05 | weeks with demand, 52: 6.31 | peer demand 3.47 | seasonal weight 2.62 |
| Lumpy | 18,732 | weeks since demand 13.10 | weeks with demand, 52: 4.72 | peer demand 2.55 | demand class 1.48 |

- **The local and the global explanations agree** on what drives the model: the weeks since the last demand, the share of
  weeks with demand and the peer demand are among the four most important features in both, in the two large classes.
- **They differ where they measure different things.** Permutation importance is the loss of accuracy in units, which the
  52-week mean dominates; the contributions are in the log of the forecast, where the season's weight moves every forecast up
  or down by a factor, so it ranks higher there (fourth in intermittent) than its small loss of accuracy suggests.

**Data bias** (what the data can and cannot teach, section 2.2):
- **Synthetic data.** Every figure comes from E1, a synthetic two-year history. One seasonal curve shapes every part's demand
  occurrence, and the rate and size of each series are drawn independently of its hub, brand, category and machines. A model
  cannot learn there what real dealer data might show: category seasons, fleet-driven demand, brand effects.
- **Skew of the demo.** Vilnius stocks every part, and each other hub about 45 % of them, so the central hub dominates.
  Intermittent and lumpy series are 98 % of E1; smooth (50 series as of origin 7) and erratic (16) are small samples, cited
  with that caveat everywhere.
- **Two years of history.** Seasonality is learned from two seasons only. The real-data check (Car Parts, section 7.2) is one
  US retailer's monthly sales, a different domain.
- **Measured bias of the forecast itself.** Scaled bias is reported next to RMSSE for every class and method (section 5). On
  the held-out test origins the TSB + model mean under-forecasts the intermittent class more than TSB and SES (section 7.1,
  H2), a direction that risks stock-outs.

**Ethical use.** The note on the model screen states the same rules:
- **The forecast supports planners and never decides alone.** A recommendation becomes a transfer or purchase only by a
  person's decision, brand-scoped and audited (use case UC01, ADR 0024). The gate keeps the model out of service unless it clearly beats
  the benchmarks (section 3.2).
- **Not for judging people.** Forecasts must not be used to assess staff or customers. Planners' decisions are recorded for
  accountability, not scored.
- **Not for pricing.**
- **Not outside its training scope:** not for parts, hubs or kinds of demand it was not trained on. A new series is served by
  its class's baseline, or by the model only where the class passed the gate (section 9.3).
- **Personal data stays out:** customers and staff are never features, the demand copies carry no personal data, and
  telemetry is filtered (ADR 0018).

## 9. Usage guide

### 9.0 Running it

1. **Install.** The .NET 10 SDK (pinned in `global.json`), Docker Desktop (running) and the Aspire CLI bundle, as in
   [README, Quick start](../../README.md#quick-start-application). No secret is stored in the repository; local settings use
   `dotnet user-secrets`.
2. **Start.** `dotnet run --project src/SmartSpare.AppHost` starts PostgreSQL 17, applies every module's migrations, starts
   the host and the MLflow container, and opens the Aspire dashboard.
3. **Load the demo data.** On the `postgres` resource, run **Load demo data**. It loads the demo generator, then runs the
   pipeline itself: the demand publish, `forecasting.train` (the backtest, the gate and a model version per class, mirrored
   to MLflow) and `forecasting.forecast-run`. Nothing of the forecasting output is loaded from a file.
4. **Sign in** at https://localhost:7080 as a demo user ([README, Sign in as a demo user](../../README.md#sign-in-as-a-demo-user)),
   for example `ignas.zukauskas` (inventory planner) or `tomas.radzevicius` (brand manager).
5. **Use it.** The model screen (`/forecasting/models`) shows each version's evaluation per method, the gate's decision, the permutation
   importance, the ethical-use note and "Try a series" (section 9.3); the series screen (`/forecasting/series`) shows a
   series' history and forecast with its 80 % band; `/forecasting/recommendations` shows the proposals with "Explain
   calculation". The same through the API:
   [API documentation](../api/README.md), or the Scalar UI at `/scalar`.
6. **Train or forecast again.** `dotnet run --project src/Bootstrapper/SmartSpare.Host -- --job forecasting.train` (or
   `forecasting.forecast-run`), or "Run now" on `/forecasting`; every job and what to do when one fails:
   [FORECASTING_JOBS.md](../operations/FORECASTING_JOBS.md).
7. **Reproduce the evaluation.** `tools/ml_backtest.sh` (Docker; it runs in its own CI job, about 30–45 minutes) loads E1
   into a fresh database, trains and backtests, and fails if any figure of `db/evaluation/E1/results` differs;
   `tools/carparts_backtest.sh` does the same for Car Parts. `python tools/ml_figures.py --check` redraws the figures of
   this report from the recorded results.

### 9.1 Operating on real data

The pipeline needs no code change when a dealer's real data replace the demo data:

- **Retraining.** The weekly job `forecasting.train` (Sunday 03:00) reads the live copy `forecast.demand_week_copy` over the
  104 complete weeks before the run, never E1 (E1 is loaded only by `tools/ml_backtest.sh`, into its own CI database). Each
  run repeats the rolling-origin backtest, the per-series method choice, the gate per class on the served policy
  (`promote_policy`, the 10 % threshold, section 3.2), the importance tables and the retention of model files, and versions every model with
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
  statistical forecast once demand arrives.
- **Hyperparameters.** The search runs against the live database on demand (`forecasting.tune`, the same seeded trials on
  the validation origins), but the training uses `FastTreeSettings.Chosen` from the code, so adopting a different set needs
  a code change today: #379 proposes an approved set in the database. An alert when a new version degrades against the
  previous one is #380. A failed or missing weekly run alerts already ([FORECASTING_JOBS, Monitoring](../operations/FORECASTING_JOBS.md#monitoring)).
- **Invalid input and a broken model file** (section 9.2) never stop a run: the series is skipped and
  listed with a code, and the model's series take their best baseline.
- **Censored sales (known limitation, not built).** Real sales are censored when a part is out of stock: a week with no stock
  records what could be sold, not what was demanded (the demo's live sales after go-live show the same effect, section 3.3; the demo generator's fix is tracked in #406).
  Retraining on real data should flag stock-out weeks (from the stock ledger) and exclude them from training and scoring; this
  is not built (#406).

### 9.2 Invalid input, the model fallback and the log records

A forecast run checks its input before it forecasts (`RunInputCheck`). A series is skipped and listed in
`forecast.run_issue` with a code when one of these holds: a week is negative (`NEGATIVE_QUANTITY`) or not a number
(`MISSING_QUANTITY`); the series has no demand in the window (`EMPTY_SERIES`); its hub is not in Forecasting's warehouse copy
(`UNKNOWN_HUB`); a part with demand in it is not in the part copy (`UNKNOWN_PART`); or its demand key points to a part the copy
does not know (`UNKNOWN_KEY_PART`). The check runs on the run's side only, so the training data never change. A model file that
is missing or fails its hash check is never loaded. Each series the model would serve takes its stored best baseline, with
that policy's σ and interval, and the run records `MODEL_UNAVAILABLE` per class. Each training and each run writes one
structured log record of its inputs and one of its outputs. Codes, records and what to do:
[FORECASTING_JOBS.md](../operations/FORECASTING_JOBS.md#forecast-runs).

### 9.3 Trying a series: the interface for new input

`POST /api/v1/forecasting/predictions` forecasts a weekly demand history a planner sends,
with what is known about it: the hub, the category and the lead time. The series takes the same steps as a series in a
forecast run (`SeriesTrial`, with the run's own `ForecastMethods.Served` and `RunPlanner`):

1. it is classified (SBC; a series with too little demand to classify counts as intermittent, as in a run);
2. it is forecast 12 weeks ahead by the method its class serves, with that serving policy's 80 % interval;
3. with a lead time, the safety stock and reorder point of the planning policy are added.

What serves it follows the gate (ADR 0034 amendment 6): the class's most common best baseline, or the class's most common
choice where the class's served policy passed the gate. The model scores every typed-in series anyway, and the answer shows
its forecast and the TSB + model mean beside the served one, labelled "not promoted by the gate — for comparison". So the
model visibly takes new input, and the interface does not bypass the gate. On E1 and on the demo data no class passes, so
today the baseline serves and the model is shown for comparison.

**Limitations**, stated in every answer:

- **No peer demand.** The model sees no peer demand for a typed-in series: the demand of the other parts of its hub and
  category is unknown.
- **Unknown brand, hub and category.** The model treats the brand as unknown, and also the hub and the category when they
  are not given.
- **A run's new series differs.** A run serves a series it has never seen by its class's best baseline even where the class
  passed, because it has no backtest of that series. A typed-in series in such a class takes the class's choice, as the
  owner decided.

Nothing of the series is stored. Each call is recorded in `forecast.prediction_try` (who, when, the number of weeks, the
class, the method served) through `forecast.record_prediction_try`, which checks `Forecasting.Prediction.Try` again in the
database, and is kept 90 days. The request, the answer, the limits and the error codes are in
[API documentation](../api/README.md); the operation (retention, log records) in
[FORECASTING_JOBS.md](../operations/FORECASTING_JOBS.md#forecast-runs).

## 10. Future improvements

What the results and the reviews suggest, in order of expected value:
1. **Real data.** Train and evaluate on a dealer's own ledger, with its category seasons and fleet. The gate decides whether
   the model then serves (section 3.2); the pipeline needs no code change (section 9.1).
2. **The installed base as a feature** (#373). Machines at the hub whose plans use the part, their hours and due services
   (section 3.1). It could not be measured on E1, where kits touch about 1.5 % of the series.
3. **An inventory simulation of bias** (#631). Replay each method's forecasts through the planning policy to show stock-outs,
   fill rate and average stock (section 3.1, optional and not run).
4. **Probabilistic forecasts** (#632). Quantile models or conformal intervals instead of the empirical error quantiles per
   class, checked by coverage on validation.
5. **Hierarchical reconciliation** (#633). Hub and network totals that add up, and pooling decided per group on validation
   (section 4).
6. **Stock-out weeks out of training** (#406). Real sales are censored when a part is out of stock (section 9.1).
7. **Adopting a search result without a code change.** An approved hyperparameter set in the database (#379).
8. **A scheduled ERP pull** (#480), so the ERP's demand arrives daily instead of by import; counter sales recorded in
   SmartSpare arrive at once since v0.9.0 (#479).

## 11. Internal references

The report keeps a project code only where a reader may want to follow it. What each kind of code means, and where it is
defined:

| Code | Meaning | Where |
|---|---|---|
| ADR 0034, "amendment N" | The forecasting pipeline's decision record and its dated amendments, each written before the result it governs: 3 the ML assessment criteria and experiment tracking, 4 reproducibility and model storage, 5 the frozen dataset E1, 6 the gate on the served policy, 7 test-period data in the choices, 8 the tree-overflow fix and trial 21, 9 the final test's comparisons, 10 the Car Parts protocol | [ADR 0034](../adr/0034-forecasting-pipeline.md) |
| R1–R3 | The rules of amendment 7: the model's class feature uses the weeks before each origin (R1); what is scored is grouped by the class at the first scored origin of its set (R2); serving keeps the whole-window class (R3) | ADR 0034 amendment 7; section 3.3 |
| F4, F11, F12, F33 | Findings recorded during the forecasting stage: F4 an early design that chose on the test origins, fixed before any result (section 3); F11 test-period data in the choices (section 3.3); F12 the tree-overflow defect that stopped FastTree growing trees (section 4); F33 the backtest job's time limit on manual and scheduled runs (section 7.1) | the table "Found during the stage" in [STAGE_8_PLAN](../stage-8/STAGE_8_PLAN.md), section 12.1 |
| H1, H1a, H1b, H2, H2a | The pre-registered hypotheses of the final test | section 3.1; verdicts in 7.1 |
| Origins 1–8 | The rolling-origin forecast points: 1–6 validation, 7–8 the held-out test | section 3 |
| Trial 0, 1, 21 | Rows of the hyperparameter search: trial 0 is ADR 0034's starting set, trial 21 the final configuration | section 4; `results/HyperparameterSearch/trials.csv` |
| E1 | The frozen evaluation dataset behind every figure | section 2.1; [`db/evaluation/E1`](../../db/evaluation/E1/README.md) |
| UC01, US08, US09, KPI-02, NFR02, TR-01 | Requirements of the business analysis: UC01 the transfer on a recommendation; US08 flagging exceptional demand; US09 explaining a recommendation; KPI-02 forecast accuracy by RMSSE against the benchmarks; NFR02 a forecast run's time; TR-01 the demand-history import | [TRACEABILITY.md](../requirements/TRACEABILITY.md) |
| #N | A GitHub issue of the repository (open ones are future work) | the repository's issues |
| CI run N | A GitHub Actions run; its summary and artefacts hold the raw output | the repository's Actions tab |
| Plan sections (for example 15.29) and pull-request ids (for example 8l2) | No longer used in this report. The stage plan records every owner decision with its date (section 15) and the pull requests of the stage (section 12); the commit history has the rest | [STAGE_8_PLAN](../stage-8/STAGE_8_PLAN.md) |
