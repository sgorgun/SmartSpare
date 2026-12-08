# Evaluation dataset Car Parts (real data)

A public real-data dataset for the external-validity check of the forecasting pipeline (STAGE_8_PLAN 15.10, ADR 0034 amendment
10). It is never used to tune anything: the configuration is the frozen one of E1 (trial 21), and the protocol of amendment 10
was written before the first run.

| | |
|---|---|
| What | 2,674 intermittent monthly time series of car-parts sales of a US retailer, January 1998 to March 2002 (51 months), as published in the Monash Forecasting Archive (extracted from the R package `expsmooth`) |
| Source | Zenodo record 4656022, "Car Parts Dataset (with Missing Values)", version 2, published 2020-08-21, file `car_parts_dataset_with_missing_values.zip` (39,656 bytes, MD5 `7b104f4549c0b10ad22299304d5fee63` as the record lists it) |
| Citation | Godahewa, R., Bergmeir, C., Webb, G., Hyndman, R. and Montero-Manso, P. (2020). *Car Parts Dataset (with Missing Values)*, version 2. Monash Time Series Forecasting Archive. Zenodo. doi:[10.5281/zenodo.4656022](https://doi.org/10.5281/zenodo.4656022) |
| Licence | **Creative Commons Attribution 4.0 International (CC BY 4.0)**, as stated on the Zenodo record (checked on 8 December 2026). CC BY 4.0 allows redistribution with attribution, so the archive is committed here, unchanged, with the citation above |
| Format | Monash `.tsf`: one line per series, `T<n>:1998-01-01 00-00-00:<51 comma-separated monthly values>`; a missing month is `?` |
| Missing months | 165 series have at least one missing month (6,122 of 136,374 values, 4.5 %), never only leading (e.g. T1 stops after month 14) |
| Use (amendment 10) | Primary: the 2,509 complete series. Sensitivity: all 2,674 with a missing month as 0, which is what the archive's own "without missing values" version does (doi:10.5281/zenodo.4656021) |
| Integrity | `MANIFEST.sha256`; `tools/carparts_backtest.sh` refuses a changed archive, and `tools/carparts_backtest.sh --download` fetches it again from Zenodo and checks it |
| Privacy | Aggregate monthly sales per part; no personal data |

The recorded results the CI job reproduces exactly are in `results/`; they are reported in ML_REPORT 7.2. Read them with
three cautions:

- **The advantage depends on the missing-value treatment.** On the complete series the per-series choice beats one method per
  class (Δ₁ -0.0043 on every test month, -0.0049 on the clean months 47-50). With missing months filled with 0, the sign flips
  on the clean months (Δ₁ +0.0091 [+0.0050, +0.0133]), so the advantage is not robust to that choice.
- **Smooth is just below the gate.** Its improvement over the best benchmark is recorded as 0.1000 with four decimals: at
  least 9.995 % and below the 10 % threshold, which the gate checks on the unrounded figures. No class passes.
- **"Model share 67.6 %"** (1,697 of 2,509 series, `choices.csv`) is the share of series whose own validation choice uses the
  model, alone or in the TSB + model mean. It is not what would be served: since no class passes the gate, every series would
  be served its best baseline.
