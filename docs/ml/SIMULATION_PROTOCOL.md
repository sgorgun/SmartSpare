# Protocol of the inventory simulation (KPI-01, KPI-02, KPI-05)

Status: **approved by the product owner on 24 December 2026**. At approval no simulation had been run and no fill rate was known.

This protocol fixes what the inventory simulation (#645) compares, measures and decides, **before** its first full run. After
approval it does not change. A later change is a dated entry in [section 13](#13-amendments) that says what changed, why, and
which figures were already known.

The sources are the project's Business Analysis (BA) and the code on `main`. "BA" with a section number is a statement of the
BA. **Assumption** marks a choice that the BA does not make.

## 1. Questions

| KPI | BA target | Question here |
|---|---|---|
| KPI-01 unit fill rate | at least 92.0 % in the peak season; BA estimate for today's rules 74.5 % | What fill rate does SmartSpare reach, and what do today's rules reach on the same demand? |
| KPI-05 non-moving stock | at most 10.0 % of stock value, with rebalancing between warehouses | What share does it reach, with and without transfers? |
| KPI-02, second condition | better accuracy "without lower fill rate" | Does the served forecast lower the fill rate against the best benchmark forecast? |

**Before the run:** KPI-02 stays **not met whatever this simulation shows**, because its first condition (at least 10 % lower
RMSSE than the best benchmark) is not met in any demand class ([ML_REPORT](ML_REPORT.md)). The ten-percent gate, the model, its
settings, ADR 0034 and the evaluation dataset E1 are not touched.

## 2. Scenarios

Every scenario of a seed gets the same demand (day, hub, part, quantity), the same starting stock, the same supplier terms and
the same lead times.

| Scenario | Rules |
|---|---|
| **(a) AS-IS** | the legacy ERP rules of section 3 |
| **(b) SmartSpare without transfers** | the production planning code, with no transport routes, so every shortage becomes a purchase |
| **(c) SmartSpare with transfers** | the production planning code with the real route matrix |

(b) and (c) use the production defaults: service level **95 %**, weekly review, 12-week forecast horizon.

## 3. The AS-IS rules

| Rule | Source |
|---|---|
| Forecast: a simple 3-month moving average | BA 1.1.1, BN-04, C.4 |
| Static minimum and maximum per warehouse, fixed lead times | BA 1.1.1, BN-03, C.4 |
| One-off bulk orders stay in the history | BA BN-05 |
| Service orders are ordinary consumption, with no predictive link | BA BN-01; no effect here, because maintenance demand is left out (section 12) |
| No cost-aware rebalancing; branches are planned in silos | BA BN-02 |
| The 3-month average is the mean of the last 13 complete weeks of served demand, per hub and part | **Assumption** |
| Minimum = average weekly demand × (lead time in weeks + 2 weeks) | **Assumption** |
| Maximum = minimum + 4 weeks of average demand | **Assumption** |
| Both are rounded up to whole units and recalculated once a year | **Assumption** |
| The yearly recalculation is on the first Monday of April, from the 13 weeks before it | **Assumption**, reason below |
| Stock is reviewed every Monday. At or below the minimum, the order fills the position (stock + open orders) up to the maximum, with the supplier's minimum order and pack size | **Assumption** |
| No manual overrides and no manual transfers | **Assumption**, a limit (section 12) |

**Why April.** The date decides which season the static levels remember. In the demand model, the average weekly weight against
the whole year is 1.06 in January–March, 0.83 in April–June, 1.51 in July–September and 0.60 in October–December. A
recalculation on 1 January would give AS-IS 60 % of the average year just before the spring peak and make it look worse because
of the date alone. April's levels are the closest to the average year.

**Levels at the start.** The levels that apply from 2 October 2023 follow the same rule. They come from the last recalculation
date before the start, or on it, and use the 13 weeks before that date:

| Recalculation | Levels at the start: date | From the weeks | Next dates |
|---|---|---|---|
| Yearly, April (primary) | 3 April 2023 | 2 January – 2 April 2023 | 1 April 2024, 7 April 2025 |
| Yearly, January | 2 January 2023 | 3 October 2022 – 1 January 2023 | 1 January 2024, 6 January 2025 |
| Every 13 weeks | 2 October 2023, the start itself | 3 July – 1 October 2023 | 1 January 2024, then every 13 weeks |

Weeks before the start are the dataset's history; weeks after it are what the scenario itself served.

**Fixed grid (secondary).** All 12 combinations of these values are run and reported in full, whatever they show:

| Setting | Primary | Alternatives |
|---|---|---|
| Weeks added to the lead time in the minimum | 2 | 4 |
| Weeks between minimum and maximum | 4 | 8 |
| Recalculation | yearly, April | yearly, January; every 13 weeks |

## 4. The dataset S1

S1 is a new generated dataset. E1 is not used: its 106 weeks cannot hold the history and the simulated time, and using it would
reopen its test weeks.

| Item | Value |
|---|---|
| Size | 2,000 parts at 7 hubs; about 7,400 demand series, one for each part a hub stocks |
| History before the start | 104 weeks from 4 October 2021, the window that production trains on |
| Run-in | 13 weeks from 2 October 2023, simulated but never scored |
| Measured time | 104 weeks from 1 January 2024: year 1 is 2024, year 2 is 2025 (to 28 December) |
| Demand model | the rules of the demo generator (`db/testdata/T001__demo_dataset.sql`, sections 3 to 5), including its seasonal parts; without the named demo-story parts |
| Random numbers | an own seeded generator with a separate stream per series, so that a change in one series never redraws another |

**Run-in (assumption).** The starting stock has no open orders, and a supplier needs 3 to 8 weeks. Without a run-in, the first
peak (February–March of year 1) would measure this empty pipeline. The 13 weeks are the same for every scenario; the stock on
1 January 2024 then differs, because it is the result of each scenario's own rules.

**Demand model in short.** A series sells in a week with probability 1 − exp(−λ · seasonal weight), λ = 0.01 + 1.2 · U³. The
quantity is 1 + ⌊exponential · size⌋ pieces, oil in steps of 20 litres, and one order in 2,500 is a bulk order of 25 times the
quantity. About 10 % of the series stop selling one year before the start.

## 5. S1 against the BA

The figures below come from a calculation of the generator's rules only: 20 draws with seeds that are used nowhere else, no
stock simulation, no fill rate. The exact values of the ten datasets: [SIMULATION_DATASETS.md](SIMULATION_DATASETS.md).

| Property | BA | S1 (mean; lowest and highest draw) | Difference |
|---|---|---|---|
| Turnover in February–March and July–September | up to 60–70 % of the year (1.1.5) | 52 % (52–53 %) | S1 is **less seasonal** |
| Regular supplier lead time | 1–3 months (1.1.5) | 21–56 days, mean 38; 12 % of the parts are under 30 days | S1 is **shorter**: nothing above two months |
| Urgent orders | 2 weeks to 1 month, at +10–20 % cost (1.1.5) | none | not simulated, in any scenario |
| Weeks without demand | 74.8 % (F1) | 73 %, without the stopped series | close |
| Non-moving stock | 14–17 % of stock value (1.1.5) | 8 % by the demo's rule; set to 15.5 % (section 6) | set to the BA |
| Stock value | EUR 4.5–5.0 M for about 20,000 parts (1.1.5) | about EUR 10 M for 2,000 parts | S1 is far **higher per part**: use the ratios, not the amounts |

Less seasonality and shorter lead times both make a high fill rate **easier** than the BA's description. S1 keeps them, because
it uses the same demand model as the demo and E1. **S1 is not tuned after any fill rate has been seen.**

## 6. Starting stock

- **Rule:** the demo's opening balance. A selling position holds 3 to 17 weeks of its expected demand, a stopped position 2 to
  11 pieces, oil 40 to 260 litres; 7 % of the positions are empty.
- **Result of that rule:** about EUR 9.4 M, of which 8 % is non-moving (7–9 %).
- **Adjustment (assumption):** the quantities of all positions without demand in the 52 weeks before the start are multiplied by
  one factor per seed, about 2.1, so that the non-moving share is **15.5 %**, the middle of the BA's 14–17 %. Stock value is
  then about EUR 10.2 M (9.5–11.0 M).
- **Reason:** KPI-05 asks whether the share falls from today's 14–17 % to at most 10 %. The demo's 8 % is already below the
  target, so starting there would answer nothing.
- **Sensitivity:** the same run from the unadjusted 8 % (section 9).

**KPI-05 depends strongly on this stock.** Stock that no customer wants cannot be sold by any rule, and the simulation scraps
nothing. In S1 a series stops at one hub, not in the whole network, so about 96 % of the non-moving stock value belongs to a
part that another hub still sells. This **favours transfers**. Section 9 therefore has a run in which whole parts stop
everywhere, and section 8 requires its result to be shown next to the primary one.

## 7. Course of a simulated day

1. Supplier orders and transfers due that day arrive.
2. On Mondays, before the first sale, the scenario's rules decide from the stock and open orders of that moment.
3. The day's demand is served from the hub's own stock. If stock is short, the available part is served and the rest is **lost**
   (assumption, primary). No other hub serves it.

Rules for all days:

- A supplier order arrives after exactly the promised lead time, a transfer the next day (its routes take at most 24 hours).
- (b) and (c) accept every proposal exactly as proposed. There are no planner's own stock levels.
- In (b) and (c), demand above the US08 limit (mean + 3 standard deviations) leaves the forecast history, as if a planner
  confirmed every flag. It still counts as requested demand in every scenario.

**No knowledge of the future.** A decision on a Monday uses only weeks completed before it. This covers the forecast, the demand
class, the choice of method, the gate, the safety stock and the AS-IS levels. After the start, every scenario sees its own
**served** units only, as production does; lost demand is invisible to it. A test changes all demand after a date and requires
identical decisions up to that date.

**Training** runs as in production (104-week window, backtest, gate, `FastTreeSettings.Chosen`), at the start and then every 13
weeks: 9 times. Production trains every week; this deviation keeps the run feasible. The forecast itself is made every week. If
the gate passes for a class at one of these trainings, the model serves that class, as it would in production; the number of
such cases is reported.

## 8. Measures and primary results

- **Unit fill rate** = served units ÷ requested units, both summed over all hubs and parts by the day of the request.
- **Units.** Pieces, litres and kilograms cannot be added. The primary fill rate counts **pieces only**. Litres and kilograms
  are reported separately, and the combined figure for information: oil is about half of all units but 4 % of the turnover value.
- **Peak months:** February, March, July, August, September (BA 1.1.5).
- **Non-moving share** = value of stock on hand at positions (hub × part) without served demand in the last 12 months ÷ value
  of all stock on hand, the rule of the live KPI-05. It is measured every Sunday and averaged.
- **Stock value** = on-hand quantity × unit cost, averaged over the Sundays of the period. It is **always printed next to the
  fill rate**, because a higher fill rate can be bought with more stock.

There is exactly **one primary result per KPI**. Everything else is secondary and never replaces it.

| KPI | Primary result | Target is met when |
|---|---|---|
| KPI-01 | scenario (c), pieces, peak months of **year 1**, because the BA defines a 12-month simulation (2.10) | the **lower** end of the 95 % interval is at least 92.0 % |
| KPI-05 | scenarios (b) and (c), average over **year 2**, stock already non-moving at the start **included**, because the BA asks for 24 months with and without rebalancing (2.10); the verdict uses (c) | the **upper** end of the 95 % interval is at most 10.0 % |
| KPI-02, second condition | fill rate of KPI-01 under the served forecast **minus** the same under the benchmark forecast, scenario (c) | the **lower** end of the 95 % interval of the difference is at least −0.5 points |

- **KPI-05 is never shown alone.** Wherever its result appears (report, KPI card, documents), the result of the run "whole parts
  stop" for (c) stands next to it, judged by the same rule. The primary result and its verdict stay. If the two verdicts differ,
  the text says that the target is met only when the parts still sell at another hub.
- **The margin of 0.5 points is our choice.** The BA says "without lower fill rate" and sets no margin. The point estimate and
  the interval are always printed.
- **Forecasts compared for KPI-02:** the served production policy, against the best of the BA's five benchmarks (zero, MA(3),
  SES, Croston, SBA) for each demand class, chosen at each training by RMSSE on its validation origins. Planning rules,
  transfers, stock and demand are equal, and each forecast's safety stock uses its own error. MA(3) here is the benchmark over
  three weekly periods, not the 3-month average of AS-IS.
- **Baseline:** AS-IS is re-measured as (a) with the same measure and reported next to the BA's estimate of 74.5 %, whatever it
  gives.
- If a target is missed, the KPI is reported as not met.

## 9. Secondary results

Reported in full, each with the average stock value:

1. KPI-01 for year 2, for both years together, and outside the peak; for (a), (b) and (c); litres, kilograms and combined.
2. KPI-05 for (a), for year 1, at the end of each year, and without the stock that was non-moving at the start.
3. Units moved by transfers, the number of orders and transfers, and the transport cost.
4. The AS-IS grid of section 3.
5. Sensitivity runs. Each changes one thing:

| Run | Change | Scenarios |
|---|---|---|
| Starting share | the unadjusted starting stock, about 8 % non-moving | (a), (b), (c) |
| Whole parts stop | 10 % of the parts stop at every hub, instead of 10 % of the series; starting share again 15.5 % | (a), (b), (c) |
| Backorders | unserved demand waits and is served first on arrival; it still counts as not served on time | (a), (c) |
| Full demand seen | the planner's history holds requested instead of served units | (a), (c) |
| Service level | 90 % and 98 % | (c) |
| Ungated choice | each series' best method including the ML model, without the gate; for information only | (c) |

## 10. Seeds and statistics

- **Full run:** ten seeds, **2601 to 2610**. Every scenario and every sensitivity run uses all ten.
- **Pilot:** seed **2699**, never part of a result. The pilot checks correctness and run time only. Its fill rates are not used
  to change any rule, setting or parameter.
- **Reported:** every seed, mean, standard deviation, minimum, maximum and the two-sided 95 % interval of the mean (Student's t,
  9 degrees of freedom). Scenarios are compared by the difference within each seed.
- No seed is dropped or replaced. If a run fails for a technical reason, the same seed runs again and the report says so.
- The interval describes chance within this demand generator. It says nothing about the difference to a real dealer.

## 11. Production code, records and run time

**Production code is called, not copied:** `StockPolicy`, `RunPlanner`, `RecommendationEngine`, `ServingUncertainty`,
`RollingOrigin`, `DemandClassifier`, `PolicyGate`, `ExceptionalDemand` and the forecast methods. The calculations inside
`ModelTrainer`, `ForecastComputation` and `RecommendationWriter` are first separated from the database access without a change
in behaviour, and E1's recorded figures must stay identical.

**Recorded with every result:** commit, seed, SHA-256 of each dataset, settings, and the results of every seed. The hashes and
properties of the ten datasets are committed with the simulator, before the full run.

**Number of runs.** One run is one variant with one seed.

| Group | Variants | Runs with ten seeds | With training |
|---|---:|---:|---:|
| Primary: (a), (b), (c) and (c) with the benchmark forecast | 4 | 40 | 30 |
| AS-IS grid without the primary combination | 11 | 110 | 0 |
| Sensitivity runs: 4 of AS-IS, 9 of SmartSpare | 13 | 130 | 90 |
| **Total** | **28** | **280** | **120** |

The ten benchmark runs train no ML model; they only backtest the statistical methods at each training date.

**Jobs.** Every run with training is a job of its own. The AS-IS runs train nothing and take little time, so all secondary
AS-IS runs of a seed share one job:

| Stage | Jobs |
|---|---:|
| 1. Primary | 40 |
| 2. Secondary: 90 with training, 10 with the 15 other AS-IS runs of a seed | 100 |
| **Total** | **140** |

**Limits of GitHub Actions** ([documentation](https://docs.github.com/en/actions/reference/limits)): a job may take at most 6
hours, a matrix may hold at most 256 jobs, and an account on the Free plan runs at most 20 jobs at the same time. Each stage is
one matrix and stays below 256.

**Expected time.** One training at 2,000 parts takes about 7 minutes, derived from the 66 minutes measured at 20,000 parts, so
the nine trainings of a run take about one hour. At most **10 jobs run in parallel**, half of the Free plan's limit, so that
normal CI is not blocked. Stage 1 then takes about 3 to 4 hours, stage 2 about 10, together **about 13 to 14 hours**, started in
the evening. The pilot measures the real time. If a job could exceed 3 hours, it is split at a training date before the full
run. The number of seeds is not reduced without the product owner's approval.

**Order of the full run.** Stage 1 runs the four primary runs of every seed; stage 2 runs all the others. Both are run and
reported whatever stage 1 shows, and nothing changes in between.

**Failures and changes.** A failed job is repeated with the same seed, commit and settings. A change of code after the full run
has started means that all affected runs are repeated, with an entry in section 13.

**Order of the work:** this protocol → separation of the planning code → simulator, dataset hashes and pilot → the product owner's approval
→ full run → results on the KPI cards, labelled "Simulated".

## 12. Limits

- **The project wrote both the demand generator and the planning rules.** The result shows how the rules behave on this data,
  not the effect at a real dealer.
- **The calendar is known.** The model's seasonal features use the same calendar that generates most of the demand.
- **AS-IS may look worse than in practice.** The BA says that managers correct the ERP's proposals (1.1.1, BN-03) and that
  transfers are decided from reports (1.1.5, F7). The simulation has neither.
- **SmartSpare may look better than in practice.** Every recommendation is accepted, unchanged and on time, and every flag for
  exceptional demand is confirmed.
- **Maintenance demand is left out,** although it is one of SmartSpare's two demand streams.
- **Lead times are always kept.** Late or partial deliveries do not occur, and urgent orders are not possible.
- **No new non-moving parts by design.** No series stops selling after the start, no part is replaced, and nothing is scrapped
  or returned.
- **2,000 parts instead of 20,000,** and S1 is less seasonal, with shorter lead times, than the BA describes (section 5).
- Nothing is tuned to reach 92 % or to reproduce 74.5 %.

## 13. Amendments

None.
