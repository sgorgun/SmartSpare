# SmartSpare — changes after the ML review

**Student:** Sergei Gorgun, group 22-LR-CS · **Repository:** https://github.com/sgorgun/SmartSpare (public)

The ML review of the forecasting stage (9/10) found the core complete and named minor polish items and documentation drift. This
page lists each finding, what changed and the pull request. Nothing below changes the model, its hyperparameters, the promotion
gate, the evaluation dataset E1, the pre-registered elements of ADR 0034 or any recorded figure; the changes are documentation,
evidence and a read-only explanation of the trained model. The current documents are [ML_SHORT_REPORT.md](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/review/ML_SHORT_REPORT.md)
and [ML_CRITERIA_MAP.md](https://github.com/sgorgun/SmartSpare/blob/main/docs/ml/review/ML_CRITERIA_MAP.md).

## 1. The documents sent on 4 December were stale against `main`

| Finding | What changed | PR |
|---|---|---|
| Hyperparameters 150 trees / 24 leaves / learning rate 0.197 / Tweedie 1.83 | The final configuration everywhere: trial 21, 500 trees, 64 leaves, at least 40 examples per leaf, learning rate 0.0655, Tweedie power 1.86. The earlier set was chosen by searches that a numerical defect distorted (finding F12, ADR 0034 amendment 8). A CI check now fails if a document quotes a set that is not in the code | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| Result "within 0.1–2.5 %, slightly worse" | −1.8 % to +1.5 % of the best benchmark (1.5 % better in the intermittent class), with the final test and the Car Parts results | [#634](https://github.com/sgorgun/SmartSpare/pull/634), [#637](https://github.com/sgorgun/SmartSpare/pull/637) |
| 190,488 rows of demand | E1 has 190,284; every series count is now explained (7,230 / 7,219 / 7,040 / 7,117, ML_REPORT 2.1), and a CI check compares the counts with E1 | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| Coverage gate 74 %, reached 76.5 % | Gate 77 %, 77.8 % reached (CI run [50553907806](https://github.com/sgorgun/SmartSpare/actions/runs/50553907806)); the CI check compares the documented gate with [`tools/check.sh`](https://github.com/sgorgun/SmartSpare/blob/main/tools/check.sh) | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| Items marked as due on 11 December, Azure as due on 14 December | All done; each resolved with its evidence link in the refreshed documents | [#637](https://github.com/sgorgun/SmartSpare/pull/637) |
| API link to [`docs/architecture/API_DOCUMENTATION.md`](https://github.com/sgorgun/SmartSpare/blob/main/docs/architecture/API_DOCUMENTATION.md) (now a redirect) | Links to [`docs/api/README.md`](https://github.com/sgorgun/SmartSpare/blob/main/docs/api/README.md) | [#637](https://github.com/sgorgun/SmartSpare/pull/637) |

## 2. Drift inside the repository

| Finding | What changed | PR |
|---|---|---|
| README: "Stage 8 (Forecasting) is next" | The stage line and the ML section brought to the current state, with the result and without pull-request codes | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| ML_REPORT: markers saying a result would follow in a later pull request (Car Parts among them), and a measurement promised "if cheap" | Each replaced by the result and its link (the Car Parts cleaning measured: 171 months removed, below 3 % of RMSSE in every case) | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| ML_REPORT: 2.3 before 2.2; PR codes in 1.1; about 100 internal codes in running text | Sections in order; plain words in running text; a glossary of the codes that remain (section 11) | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| ML_CRITERIA: Min 3 and Min 8 "follow in 8l2"; Max 7 says 74 %; Max 4 says CI trains "on every pull request" and "weekly" | Min 3 and Min 8 with the Car Parts results; Max 7 with 77 % and 77.8 %; Max 4 states exactly what trains on E1 on a pull request, on push, nightly and before a release | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| Series counts 7,230 / 7,219 / 7,040 without saying what each counts | A "Series counts" table in ML_REPORT 2.1, linked from ML_CRITERIA and ML_SUMMARY | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| **Found during the sweep:** the E1 table quoted trial 1's old model hash; 2.2 quoted the old range (±1.4 %); the ablation table promised "in section 7" was in no section; the disclosure in section 3 still called the look-ahead finding open; section 4 promised a chart in section 8; a cross-check waiting for a script; future-work items without issues | Hash `13abaeaf…` as recorded; −1.8 % to +1.5 %; the ablation table in section 6; the disclosure states the findings resolved; the chart is drawn (PR [#635](https://github.com/sgorgun/SmartSpare/pull/635)); the cross-check stated as not made, with the reason; issues #631–#633 | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |
| **Found during the sweep:** comments in `ci.yml` and [`tools/ci_changes.py`](https://github.com/sgorgun/SmartSpare/blob/main/tools/ci_changes.py) said "weekly"; two comments placed an MLflow server in a CI job that had none | Corrected | [#635](https://github.com/sgorgun/SmartSpare/pull/635), [#636](https://github.com/sgorgun/SmartSpare/pull/636) |
| Prevention | [`tools/check_docs.py`](https://github.com/sgorgun/SmartSpare/blob/main/tools/check_docs.py) (CI "Docs and repository checks") fails on markers of finished work in [`docs/ml`](https://github.com/sgorgun/SmartSpare/tree/main/docs/ml), a coverage gate different from [`tools/check.sh`](https://github.com/sgorgun/SmartSpare/blob/main/tools/check.sh), E1 counts different from its card and recorded results, hyperparameters that are not in the code, a SHA-256 that is not E1's, and a link into [`docs/ml`](https://github.com/sgorgun/SmartSpare/tree/main/docs/ml) whose anchor is missing | [#634](https://github.com/sgorgun/SmartSpare/pull/634) |

## 3. Maximum items closed without visible evidence

| Finding | What changed | PR |
|---|---|---|
| Max 6: no local (per-prediction) explanation; the rubric names SHAP or LIME | ML.NET's `CalculateFeatureContribution` explains each forecast of the trained model: a tree-path attribution related to SHAP values but not additive, chosen because it is native to ML.NET, deterministic and needs no second runtime (ML_REPORT 8). Read-only; computed by the CI evaluation job for the busiest series of each class and over every validation row of origin 6, and reproduced exactly like every recorded figure (`contributions.csv`, `contributions-summary.csv`). The "Try a series" screen is unchanged: showing it there would change the public API after the code freeze | [#635](https://github.com/sgorgun/SmartSpare/pull/635) |
| Max 6 and Max 8: no feature-importance plot among the report's figures | Figures of the permutation importance per class (features and groups) and of one forecast's local explanation, drawn by [`tools/ml_figures.py`](https://github.com/sgorgun/SmartSpare/blob/main/tools/ml_figures.py) from the recorded results and checked in CI | [#635](https://github.com/sgorgun/SmartSpare/pull/635) |
| Max 3: no visible evidence of MLflow comparing runs | A workflow trains trial 0 and trial 21 on E1 into MLflow 3.18.0 and keeps MLflow's store as its artefact (CI run [50622088760](https://github.com/sgorgun/SmartSpare/actions/runs/50622088760)); screenshots of the runs list, one run's metrics and hashes, the comparison and the RMSSE per origin of both runs ([`docs/ml/figures/mlflow/`](https://github.com/sgorgun/SmartSpare/tree/main/docs/ml/figures/mlflow)) | [#636](https://github.com/sgorgun/SmartSpare/pull/636) |
| Max 7: no coverage report or screenshot attached | The text summary and a screenshot of the coverage report of main's latest green run (CI run [50553907806](https://github.com/sgorgun/SmartSpare/actions/runs/50553907806)) in [`docs/ml/figures/coverage/`](https://github.com/sgorgun/SmartSpare/tree/main/docs/ml/figures/coverage), linked from ML_CRITERIA Max 7 | [#636](https://github.com/sgorgun/SmartSpare/pull/636) |

## 4. Found on the way, outside the review

| Finding | What changed | PR |
|---|---|---|
| On Sunday 20 December main's date check failed: the demo data's training weeks differed between two days of one week (finding R30) | The demo generator flags exceptional demand in the imported history only, over 24 months counted from the week's Monday; the date check prints the lines that differ when it fails | [#635](https://github.com/sgorgun/SmartSpare/pull/635) |
| In the night of 20 December the demo's UC01 transfer came from Kaunas instead of Klaipėda (finding R31) | Demo stock levels only: the safety stock of the part at the five hubs outside the story equals their stock, so only Klaipėda can give. No demand series, training input, model, gate or E1 change | [#639](https://github.com/sgorgun/SmartSpare/pull/639) |
