# Results of the inventory simulation (KPI-01, KPI-02, KPI-05)

All figures on this page are **simulated**. They come from ten generated datasets (seeds 2601 to 2610) and 280 runs of commit
`9bc8832e`, in [workflow run 51590185436](https://github.com/sgorgun/SmartSpare/actions/runs/51590185436) of 24 December 2026.
All 140 simulation jobs succeeded at the first attempt, and every check holds.

The scenarios, measures and rules were fixed before the first run in [SIMULATION_PROTOCOL.md](SIMULATION_PROTOCOL.md). Nothing
was changed because of these results. The datasets are described in [SIMULATION_DATASETS.md](SIMULATION_DATASETS.md).

## 1. The result in short

| KPI | Target | SmartSpare, simulated | Verdict |
|---|---|---|---|
| KPI-01 unit fill rate | at least 92.0 % | 82.38 % with EUR 5.41 M of stock; today's rules (AS-IS) 74.99 % with EUR 5.70 M | **not met** |
| KPI-05 non-moving stock, parts still sell at another hub | at most 10.0 % | 7.44 % | met |
| KPI-05 non-moving stock, whole parts stop at every hub | at most 10.0 % | 26.43 % | **not met** |
| KPI-02 second condition, no lower fill rate than with the benchmark forecast | at most 0.5 points lower (our margin) | 1.98 points lower | **not met** |

**What planned the stock.** The 10 % gate passed in **1 of 360** checks (ten seeds, nine trainings, four demand classes). The
machine-learning (ML) model made 145 of 7,547,483 forecasts, which is 0.002 %. In practice, the result therefore shows
SmartSpare's planning rules, transfers and statistical forecasts, **not the ML model**.

## 2. How to read the figures

- Each figure is the mean of the ten seeds with its 95 % interval. A target counts as met only if the whole interval meets it.
- Two scenarios are compared within each seed, on the same demand. The difference is calculated before rounding, so it can
  differ by 0.01 from the difference of two printed figures.
- The fill rate counts pieces in the peak months (February, March, July, August, September) of year 1, unless stated otherwise.
- The average stock value of year 1 stands next to every fill rate, because more stock alone also raises it.

## 3. KPI-01: unit fill rate

| Scenario | Fill rate | 95 % interval | Stock, EUR M |
|---|---:|---:|---:|
| AS-IS, today's rules | 74.99 % | 74.48 to 75.50 | 5.70 |
| SmartSpare with transfers | 82.38 % | 82.02 to 82.74 | 5.41 |
| SmartSpare without transfers | 83.24 % | 82.82 to 83.65 | 7.24 |

SmartSpare changes the fill rate by +7.38 points (7.10 to 7.67) against AS-IS, with less stock on average. **KPI-01 is not met:**
the lower end of the interval is 82.02 %, and the target is 92.0 %.

The BA estimates 74.5 % for today's rules. The simulation gives 74.99 %, which is 0.49 points more; the estimate lies just inside
the interval. Nothing was tuned to reproduce it.

### 3.1 What was measured about the gap to 92 %

SmartSpare is 9.62 points below the target. Two changes were tested, each alone:

| Change against SmartSpare | Fill rate | 95 % interval | Stock, EUR M | Paired difference |
|---|---:|---:|---:|---|
| Service level 98 % instead of 95 % | 85.68 % | 85.32 to 86.03 | 6.37 | +3.30 points (3.21 to 3.40) |
| The planner sees the full demand, also the lost part | 83.35 % | 83.01 to 83.69 | 5.85 | +0.98 points (0.92 to 1.04) |

- Neither change reaches 92 %. The two were not combined, so their sum is not a result.
- **Any other cause of the gap was not tested.**

### 3.2 AS-IS settings with a higher fill rate than SmartSpare

The minimum and maximum of AS-IS are our assumption, so 12 combinations were run. Two of them reach a higher fill rate than
SmartSpare's 82.38 % (EUR 5.41 M), both with more stock:

| AS-IS setting | Fill rate | 95 % interval | Stock, EUR M |
|---|---:|---:|---:|
| Minimum: lead time + 4 weeks; maximum: 8 weeks more; recalculated every April | 83.35 % | 82.87 to 83.83 | 8.37 |
| The same, recalculated every 13 weeks | 84.74 % | 84.34 to 85.14 | 8.94 |

All 12 combinations are in the [generated summary](simulation/summary.md).

## 4. KPI-05: non-moving stock

Share of the stock value without demand in the last 12 months, average of year 2:

| Scenario | Share | 95 % interval | Target of at most 10.0 % |
|---|---:|---:|---|
| **SmartSpare with transfers, parts still sell at another hub** | **7.44 %** | 7.01 to 7.87 | **met** |
| **SmartSpare with transfers, whole parts stop at every hub** | **26.43 %** | 26.12 to 26.75 | **not met** |
| SmartSpare without transfers | 27.64 % | 27.31 to 27.96 | no rule |
| AS-IS | 31.59 % | 31.21 to 31.98 | no rule |

**The target is met only when the parts still sell at another hub.** Transfers can then move the stock to that hub. A part that no
hub sells any more stays in stock, because the simulation scraps and returns nothing.

## 5. Transfers: effect and cost

| | With transfers | Without transfers |
|---|---:|---:|
| Average stock value, year 1 | EUR 5.41 M | EUR 7.24 M |
| Average stock value, year 2 | EUR 4.63 M | EUR 6.99 M |
| Fill rate, peak of year 1 | 82.38 % | 83.24 % |
| Non-moving share, year 2 | 7.44 % | 27.64 % |

- **Stock:** EUR 1.83 M less on average in year 1.
- **Fill rate:** a change of −0.86 points (−1.00 to −0.72). Transfers lower the fill rate slightly in this simulation.
- **Number and cost:** 37,960 transfers in two years, with a transport cost of EUR 1,441,412.

**How the cost is calculated.** One transfer is one part on one route on one day. Each is charged the full price of its route,
EUR 15 plus EUR 1 for every 7 km, whatever its quantity. That is about EUR 38 per transfer.

**Consolidation is not considered.** If several parts move between the same two hubs on the same day, each still pays for the whole
trip. Sharing trips would cost less; how much less was not calculated. The transport cost is not part of the stock value, and the
planning rules do not weigh it against the stock that a transfer saves.

## 6. Order lines: a cost of weekly planning

SmartSpare places 110,340 purchase lines in two years, against 60,869 for AS-IS, on average over the ten seeds. One line is one
part for one hub. This is a cost of SmartSpare's weekly planning: more lines to order, receive and put away. The simulation does
not express it in euros. The 37,960 transfers come on top.

## 7. KPI-02: the second condition

**KPI-02 stays not met.** Its first condition, at least 10 % lower RMSSE than the best benchmark, is not met in any demand class of
the evaluation dataset E1 ([ML_REPORT 3.2](ML_REPORT.md#32-the-gate-on-the-served-policy-adr-0034-amendment-6)). The second
condition asks for better accuracy "without lower fill rate". It is **not met either**:

| Forecast, with the same planning rules | Fill rate | 95 % interval | Stock, EUR M | Non-moving share, year 2 |
|---|---:|---:|---:|---:|
| The one that SmartSpare serves | 82.38 % | 82.02 to 82.74 | 5.41 | 7.44 % |
| The best benchmark of each demand class | 84.36 % | 83.93 to 84.78 | 5.81 | 5.47 % |

The served forecast changes the fill rate by −1.98 points (−2.18 to −1.78). The benchmark forecast gives the higher fill rate and
less non-moving stock, with EUR 0.40 M more stock.

- **The margin of 0.5 points is our choice.** The BA sets none.
- **In practice this compares two choices of statistical methods,** because the ML model made only 0.002 % of the forecasts. It
  says nothing about the ML model.
- The cause of the difference was not tested.

## 8. The ungated ML run, for information only

In this run every series may use the ML model without the gate. SmartSpare does not plan this way.

| | Fill rate | 95 % interval | Stock, EUR M |
|---|---:|---:|---:|
| Ungated, peak of year 1 | 83.85 % | 83.47 to 84.24 | 5.15 |
| Served policy, peak of year 1 | 82.38 % | 82.02 to 82.74 | 5.41 |
| Ungated, outside the peak, both years | 85.70 % | 85.39 to 86.00 | 5.15 |
| Served policy, outside the peak, both years | 86.31 % | 85.98 to 86.64 | 5.41 |

Against the served policy it gives +1.48 points (1.36 to 1.59) in the peak of year 1 and −0.62 points (−0.72 to −0.51) outside the
peak. It changes neither the gate nor any verdict.

## 9. Limits

- The project wrote both the demand generator and the planning rules. The result shows how the rules behave on this data, not the
  effect at a real dealer.
- Every recommendation is accepted unchanged and on time, which favours SmartSpare. The managers' corrections of today's process
  are missing, which disadvantages AS-IS.
- The other limits are in [section 12 of the protocol](SIMULATION_PROTOCOL.md#12-limits).

## 10. Evidence

| File | Content |
|---|---|
| [simulation/summary.md](simulation/summary.md) | the generated summary, unedited: every variant and every seed |
| [simulation/checks.md](simulation/checks.md) | the generated checks and run times, unedited |
| [simulation/results.jsonl](simulation/results.jsonl) | the 280 result files, one per line; only the line breaks and spaces between values were removed |

`EvidenceTests` calculates both reports again from the 280 results, compares them with the committed files, and checks the main
figures of this page. `KpiSimulationTests` does the same for the figures on the KPI cards.
