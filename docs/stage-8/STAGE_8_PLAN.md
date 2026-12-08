# SmartSpare — Stage 8 Plan: Demand Forecasting and Recommendations

Status: **approved** (1 December 2026; questions Q1–Q7 approved as proposed, section 14.1). Stage 8 of the work plan ([ARCHITECTURE_DECISIONS.md, section 13](../architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)), tracked in #329. Release target: **v0.8.0**, window 7–11 December 2026, starting early.

**Progress** (kept current after every merge): merged 8a–8g1b3, E1 (#378), the F7/F8 fixes (#381), 8ci-a (#388), 8ci-b (#389), 8f3 (#390), 8g2a (#394), the F10 fix (#396), MLflow 3.18.0 (#399), 8g2p (#401), 8g2b1 (#403), 8g2b2 (#404), the docs consistency PR (#407), 8g2q1 (#409), 8g2q2 (#410), ML_SUMMARY and ML_CRITERIA (#412), 8g2q3 (#411, F12 and trial 21), the Azure first deployment (#413, #415–#422, #424; the application is live, 15.32–15.33),
the cloud documentation and evidence (#425–#440, 15.33–15.34), the first CI speed-up PR (#441, 15.35), 8g2c (#443,
15.4, 15.8), the workflow hardening (#445, 15.36 items f, i, j) and 8g2d (#393, 15.11, 15.36), the migration wait fix (#447, F26), 8h (#306, 5.3-5.4), 8i (#14, 6), 8j (#337, 9), 8k1 (#451, section 8, 15.37), 8k2 (#338, 15.37) and 8m (#340, ahead of 8l1, 15.38), #454 (the Azure demo-decisions job, 15.40), the Azure demo refresh with F29-F32 (#459, #461-#463, 15.40), 8l1's evaluator
(#464) and the final test, run once (15.41, ML_REPORT 7.1), then the forecast run's exit code (#473), the CI speed-up (#474, #475, #477, #482), the sign-in-page wake-up
(#478), the sales assumption (#481), the approved bumps (#487), the rest of 8l1 (#483, #484), 8l2 (#486) and 8n.
**Released as v0.8.0** (8 December 2026, 15.44); the 20,000-SKU measurement is in v0.9.0 (#488). **Handoff for the next session: 15.45.** The CI items not done in 15.43 (the rest of #375 and #444) follow after v0.8.0, and item 8 went into
#478 (ADR 0009 amendment 5).

**Overnight run, 3–4 December (summary; details on #329):**
- *Pipelines:* main was red on two independent tests (F7 demo refresh at midnight, F8 due-list paging); both were fixed in one PR (#381) after a GitHub Actions incident delayed it. Main stayed green after every later merge; every post-merge run was watched to the end.
- *CI speed:* host tests in four parallel collections on copies of a read-only template (#388, after three consecutive green manual runs; F9 found on the way), the database steps in their own job (#389). Integration 15–18 min → about 10–11 min, Database checks about 6.5 min beside it. The ruleset gained "Database checks" as its eleventh required check after it passed on main; nothing else changed (strict kept).
- *Stage 8:* 8f3 MLflow (#390), 8g2a planning policy and permissions (#394), 8g2 split into 8g2a–d; F10 (the single host's jobs ran as the API login) fixed (#396).
- *Figures:* coverage 76.1 % → 76.2 % (8,984/11,791 → 9,083/11,912; +99 lines added by tests, 0 moved out); SQL assertions 373 → 378.
- *Not started:* 8g2b waits for the owner's answer on D5 (how an API-started run executes); 8l1 (the final test on E1) was not touched.

**Status on 4 December, end of the day (handoff; details on #329):**
- *Merged today after the overnight run:* #399 (MLflow pinned at 3.18.0; one real incompatibility fixed: MLflow 3 ignores a
  chunked request body, so the client sends a Content-Length), #401 (8g2p: the gate judges the served per-series policy, ADR
  0034 amendment 6), #403 (8g2b1: the forecast run's computation) and #404 (8g2b2: forecast runs as asynchronous request-reply
  with a lease, ADR 0035). Main green after each merge.
- *Decisions (15.22, 15.23, 15.24):* D1 rejected (MLflow 3.18.0, local only, never public; the advisory GHSA-7gwp-5pfp-969j
  lists 3.3.0–3.14.x as affected, fixed in 3.15.0); D2 and D3 confirmed; D4 confirmed with its rationale (z is defined for every
  level in (0, 1), negative below 0.5; the bound 0.800–0.999 because lower targets are not meaningful for spare parts); D5
  accepted with seven requirements, built in 8g2b2 (a second POST returns the active run); the gate judges what is served
  (nested: choice on validation origins 1–4, scored on 5–6; ADR 0034 amendment 6, changed before the test set was opened; H1
  unchanged).
- *E1 gate result (ML_REPORT 3.2, `policy.csv`):* no class passes; the policy is −0.3 % (erratic, 17 series), +0.1 %
  (intermittent, 5,130), −0.1 % (lumpy, 1,878) and +1.4 % (smooth, 33) against the best BA benchmark on origins 5–6. The gate
  correctly withholds the model; the policy would serve 59.4 % of the series (4,189 of 7,058) if promoted. Limitation: two
  12-week origins per series. Every earlier E1 figure reproduced.
- *NFR02:* a run on E1 at 2,000 SKUs takes 1.68 s (read 756 ms, plan 49 ms, write 878 ms; budget 6 s, CI asserts 15 s), with no
  series served by the model, so inference is not in the figure yet (8g2c).
- *Findings (12.1):* F9 (test employee codes overflowed), F10 (the single host's jobs ran as the API login, fixed in #396).
  Found and fixed inside the day's PRs: the MLflow 3 chunked body (#399); a new enum value used in the transaction that adds it,
  and a non-immutable index predicate (#404).
- *Figures:* coverage 76.5 % (9,256 of 12,102); SQL assertions 387.
- *Remaining (about 10.0 PR-days, after 8g2q3 (#411); the Azure work of 15.29 item 4 comes out of the stage 8 window):*

  | Item | PR-days |
  |---|---:|
  | Azure first deployment: the infrastructure PR (phased bootstrap, cron and demo-refresh jobs, secrets script, budget start), the deployment with the owner, README "Cloud (Azure)" | 1.75 |
  | 8g2c (#392) | 0.5 |
  | 8g2d (#393) | 0.5 |
  | 8h (#306) | 1 |
  | 8i (#14) | 1.25 |
  | 8j (#337) | 1.5 |
  | 8k (#338) | 1 |
  | 8l1 (#339) | 0.75 |
  | 8l2 (#356) | 1 |
  | 8m (#340) | 0.25 |
  | Stage docs and v0.8.0 | 0.5 |

- *Next: 8g2c (15.25, 15.27).* 8g2c (#392): 15.4 inference optimisation, measured before and after. The model inference path must be timed
  explicitly: on E1 no series is served by the model, so force it in the measurement only, never in the gate. Then 15.8:
  structured input and output logs per training and run; invalid input logged with a code and listed in `forecast.run_issue`;
  a missing or corrupt model file falls back to the baselines and is recorded on the run.

**Status on 5 December, evening (handoff; details on #329):**
- *Azure:* the services topology runs in Azure (15.32): the platform, the secrets, all images, the apps and 11 cron jobs, the
  migrations, every service deployed through its workflow, the demo data, a training and a forecast run. Public URL in the
  README. Merged: #413, #415–#422, #424; the README "Cloud (Azure)" section and the always-on windows are in review.
- *Findings (12.1):* F13–F19, all from the deployment; two were real defects of the services topology that no test could see
  locally (F17: a job never delivered its events; F18: a service's deploy left its jobs on the old image).
- *Cold start measured:* first page 26.4 s, sign-in 29.2 s (warm 0.2 s and 2.1 s); decision in 15.33.
- *Remaining (about 10.25 PR-days):*

  | Item | PR-days |
  |---|---:|
  | Cloud: the README section and always-on (in review), the fault-tolerance workflow and its results, the load test, the uptime check, the evidence, #423 (in review) | 1.5 |
  | 8g2c (#392) | 0.5 |
  | 8g2d (#393) | 0.5 |
  | 8h (#306) | 1 |
  | 8i (#14) | 1.25 |
  | 8j (#337) | 1.5 |
  | 8k (#338) | 1 |
  | 8l1 (#339) | 0.75 |
  | 8l2 (#356) | 1 |
  | 8m (#340) | 0.25 |
  | Stage docs and v0.8.0 | 0.5 |
  | Redeploy from zero before the pre-defence (15.32 item 5f; stage 11 window) | 0.5 |

- *8 December checkpoint forecast:* 8g2c and 8g2d (1 PR-day) follow the cloud items on 7 December, so 8g2 is merged by the
  evening of 8 December if the expert reviews leave half of each day; the checkpoint holds with no margin. The stage as a whole
  needs about 9.75 PR-days before v0.8.0 against 6 working days to 11 December, so **11 December is at risk by about one day**
  at the stage-7 pace. The cut order is the owner's of 15.32 item 6: stage 9 further first, then the stage 10 extras (#16
  per-module roles, key rotation) to `future`; the stage 8 items of 13.2 only after those, and never the cron jobs.

**Status on 6 December, afternoon (handoff; details on #329):**
- *Merged since the last handoff* (main green after every merge, each post-merge run watched to the end):
  - *ML:* F11, the go-live weeks left out of scoring (#410, 15.25); F12 and trial 21 (#411, ADR 0034 amendment 8, 15.28–15.30;
    every E1 result re-recorded and reproduced exactly); the search's budget at 80 minutes (15.31); ML_SUMMARY and
    ML_CRITERIA for reviewers (#412).
  - *Azure first deployment* (15.32): the infrastructure with least privilege (#413), the gateway's HTTP scale-out (#415), the
    owner's bootstrap and secrets scripts and their fixes (#416–#420), the deploy smoke test with retries (#421), jobs that
    deliver their events (#422), azure/login v3 (#424). The services topology, 11 cron jobs, the demo data, a training and a
    forecast run are live.
  - *Cloud documentation and evidence* (15.33–15.34): always-on windows for the gateway and Identity (#425), the README
    "Cloud (Azure)" section keyed to the course's criteria (#426, #431), jobs follow their service's image (#427), the
    decisions and findings (#428), the load test and its scale-out (#429, #430), module cold starts measured and A + B + D
    built (#432, #433), the weekly registry cleanup and `DEPLOY_ON_PUSH=true` (#434), the fault-tolerance workflow and its
    fixes (#435, #436, #437, #438) with the results in the README (#439), the hourly uptime check (#440).
  - *CI speed-up, first PR* (#441, 15.35): change-based skipping from one path map (`tools/ci_changes.py`), the ablation only
    when features or preprocessing change, `tools/check.sh quick`.
- *Decisions recorded since:* 15.25 (the go-live weeks), 15.26 (the class rule, H2a, the validation–test overlap), 15.27
  (after 8g2q1), 15.28 (F12 option A), 15.29 (trial 21), 15.30 (after amendment 8), 15.31 (the search's budget), 15.32 (the
  first deployment), 15.33 (cold start and always-on windows), 15.34 (module cold starts **A + B + D**: background wake-up
  of every service, a 45-minute cool-down in the windows, the wait message; automatic deployment), 15.35 (the CI speed-up).
- *Findings (12.1):* F13–F21. F13 the immutable OIDC subject; F14 the scripts' input defects; F15 the log destination;
  F16 native az and openssl under Git Bash; F17 a job never delivered its events; F18 a deploy left the jobs on the old
  image; F19 429 from simultaneous warm-ups; **F20** a cold Identity turned the first sign-in into 503; **F21** a forecast run
  interrupted by a rolling update stayed Running. All fixed.
- *Fault tolerance* (`fault-tolerance.yml`, README "Cloud (Azure)"): all four scenarios pass (revision restart, failed liveness
  probe restarted after 92 s, a 3-minute broker cut during a forecast run (Succeeded 61 s after the broker returned), a
  redeploy of Identity and the gateway with the session kept). The first runs found F20 and F21.
- *Cold start of the module pages, before → after A + B + D:* Parts 19.6 → 11.1 s, Purchase orders 25.4 → 26.2 s (every
  service still starts at once on the first sign-in; 15.35 item 8 starts the wake-up when the sign-in page opens), Service
  orders 25.8 → 3.0 s, Forecasting 26.1 → 2.5 s.
- *Figures:* coverage 76.5 % (unchanged; no business logic changed since the last handoff); SQL assertions 387. Registry
  0.47 → 0.39 GiB after the first cleanup.
- *Remaining (about 9.25 PR-days before v0.8.0, plus the redeploy in the stage 11 window):*

  | Item | PR-days |
  |---|---:|
  | 8g2c (#392) | 0.5 |
  | 8g2d (#393) | 0.5 |
  | 8h (#306) | 1 |
  | 8i (#14) | 1.25 |
  | 8j (#337) | 1.5 |
  | 8k (#338) | 1 |
  | 8l1 (#339) | 0.75 |
  | 8l2 (#356) | 1 |
  | 8m (#340) | 0.25 |
  | Stage docs and v0.8.0 | 0.5 |
  | CI items 2b–2d (backtest origins in parallel, shared windows if the profile shows they matter, caches) | 0.5 |
  | CI item 3 (#375: profile, shard the integration tests, build once, coverage in parallel) and item 4 (demo dates as a matrix, caches) | 1 |
  | CI item 8 (wake-up when the sign-in page opens, the uptime check's path, Purchase orders re-measured) | 0.25 |
  | Redeploy from zero before the pre-defence (15.32 item 5f; stage 11 window) | 0.5 |

- *8 December checkpoint forecast:* 8g2c on 7 December, 8g2d on 8 December, so 8g2 is merged by the evening of 8 December
  if the CI items wait beside them (only what fits while a stage 8 PR is in CI goes in before the checkpoint; the rest right
  after it, as 15.35 allows). The stage needs about 9.25 PR-days against 5 working days to 11 December, so **11 December is
  at risk by about two days at the stage-7 pace**, less as the CI speed-up shortens each round. The cut order stays 15.34
  item 5: stage 9 further first, then #16 and key rotation to `future`; reported at the checkpoint.
- *Next, exactly: 8g2c (#392)* on the prepared branch `feature/8g2c-inference`, rebased onto main first:
  1. inference timed with the model forced on every series, batched against per-series prediction, in the CI backtest only
     (never in the gate; on E1 no series is served by the model);
  2. each series' horizon-independent forecast features computed once instead of once per horizon (exact, so every
     recorded E1 figure still reproduces);
  3. structured input and output logs per training and per run;
  4. `forecast.run_issue` with codes (`NEGATIVE_QUANTITY`, `UNKNOWN_HUB`, `UNKNOWN_PART`, `EMPTY_SERIES`,
     `UNKNOWN_KEY_PART`, `MODEL_UNAVAILABLE`), validated on the run's side only, never in the loader shared with training
     (that would change the training data);
  5. a missing or corrupt model file falls back to each class's best baseline and is recorded on the run.

  Then the CI items of 15.35 in order: 2b–2d, 3 (#375), 4, and 8 folded into a later PR; one open PR at a time.
  *Superseded the same evening (15.35 item 5): the CI items wait until v0.8.0 is released.*
- *Waiting on the owner:*
  - applying the hourly uptime check (a Synthetic Monitoring token, then `tools/grafana-cloud.sh`; infra/grafana README
    section 4);
  - the 24 screenshots of the shot list (`docs/cloud/images/README.md`);
  - turning on secret scanning and push protection in the repository settings;
  - switching the main checkout back to `main` (work goes on in the separate worktree meanwhile).

**Status on 7 December, morning (handoff; details on #329):**
- *Merged since the last handoff* (main green after every merge, every deploy watched to the end, no incident): 8g2c (#443),
  the workflow hardening (#445), 8g2d (#393), the migration wait fix (#447, F26), 8h (#306), and in the overnight run 8i (#449,
  #14), 8j (#450, #337), 8k1 (#451) and 8k2 (#452, #338), 8m (#453, #340). Production still holds the earlier demo data until
  the Azure refresh (below).
- *8l1:* stopped before the test set was opened (15.38); the owner answered both open choices on 7 December (15.38, ADR 0034
  amendment 9). No test figure has been read.
- *Figures:* coverage 76.8 % (12,838 coverable lines); SQL assertions 398.
- *Findings (12.1):* F27 (the single host had no `--job`), F28 (ML_CRITERIA Max 8 stale after 8j); both fixed.
- *Remaining (about 3.25 PR-days before v0.8.0):*

  | Item | PR-days |
  |---|---:|
  | 8l1 (#339): the evaluator (H1 with the sensitivity of amendment 9, H2, H2a, the paired bootstrap), wired into the E1 job, run once | 1 |
  | #454: the Azure job for the demo decisions (approved, 15.39), then the full Azure demo refresh before 10 December | 0.5 |
  | 8l2 (#356) | 1 |
  | 8n (#341): stage docs (DATA_DICTIONARY and diagrams regenerated, ADR 0032 amendment), the documentation pass, v0.8.0 | 0.75 |

- *Margin:* about 3.25 PR-days against 7–11 December, about 1.75 PR-days to spare. No cut proposed; if one is needed, the
  optional inventory simulation of 8l1, then the 20,000-SKU measurement, go to stage 11 (15.14).
- *Next, exactly:* 8l1 (#339) on a new branch from `origin/main`: the evaluator with tests on synthetic series, then the E1
  job, run once as pre-registered (15.17, ADR 0034 amendments 6–9, ML_REPORT 3.1).
- *Waiting on the owner:*
  - applying 8m's alert rules and dashboard together with the hourly uptime check (`tools/grafana-cloud.sh`, 15.39);
  - the Azure demo refresh once #454 is merged (the refresh job, then the pipeline jobs, then the decisions job);
  - the 24 screenshots of the shot list (`docs/cloud/images/README.md`);
  - turning on secret scanning and push protection in the repository settings.

Stage 8 is the core of the diploma topic: spare-parts demand forecasting coupled with maintenance planning. At the end of the stage:
- **demand is forecast per part and hub** from the stock ledger, pooled across analogues (ADR 0027), with an interval. Statistical baselines and an ML.NET model are compared by a rolling-origin backtest, and each series uses the method that won its backtest (sections 3–4);
- **maintenance-driven demand** from Fleet's plans and due list is an additive, deterministic component (section 2.3);
- **reorder point and safety stock** come from the forecast, its backtest error, the lead time and a service level (section 5);
- **recommendations** (transfer or purchase) explain every quantity (NFR08). A brand-scoped decision, checked in the API and the database, starts the transfer or the purchase through integration events (sections 5–6, #14);
- **the evaluation is stored**, so the thesis shows each model against the baselines on the same data (section 4.4).

Inputs, as on `main` (v0.7.0):
- [REQUIREMENTS.md](../requirements/REQUIREMENTS.md) and [TRACEABILITY.md](../requirements/TRACEABILITY.md): UC01, UC05, UC07, US07–US10, US13, US15, NFR02, NFR08, KPI-01, KPI-02 and KPI-04; issues #305 and #306;
- [ADR 0008](../adr/0008-mlnet-demand-forecasting.md) (ML.NET), [ADR 0027](../adr/0027-part-analogue-model.md) (analogue pooling: resolve the chain, then pool by group; history is never rewritten), [ADR 0030](../adr/0030-supplier-prices-currency-and-lead-times.md) (lead times as copies), [ADR 0024](../adr/0024-acting-user-of-integration-events-and-jobs.md) (acting user of events and jobs), [ADR 0029](../adr/0029-warehouse-copies-and-fleet-hub-references.md) amendment 2 (no synchronous read between modules) and amendment 4 (parked facts), ADR 0031 (full state with a revision);
- [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) section 8 (stage 8 input), 12.10 (handoff) and 14.21 (working rules);
- [MODULE_MAPPING.md](../database/MODULE_MAPPING.md) 3.1 X15–X17 and X21, 3.4 (UC01 as an event flow); [MAINTENANCE_PLANNING.md](../architecture/MAINTENANCE_PLANNING.md) (the due calculation);
- issues #218, #305, #306, #14, #104.

**What exists today (facts the plan builds on).**
- *Forecasting module.* The `forecast` tables are the V016 port, with no behaviour: `ml_model_version`, `benchmark_result`, `forecast_run`, `demand_forecast`, `recommendation`. Also present:
  - `promote_model`, the KPI-02 gate: at least 10 % lower series-weighted RMSSE than the best benchmark, with one active model per demand class;
  - `fn_classify_demand` (Syntetos–Boylan classes);
  - the NFR08 CHECK `ck_recommendation_net_position`;
  - the lead-time copies of ADR 0030.

  The only endpoint is `/ping`, and the web page says "coming in stage 8". ML.NET is not referenced yet.
- *Transitional objects (cross-module, stage 8):*
  - `forecast.fn_stock_position` (X15) reads Inventory, Fleet and Procurement;
  - `forecast.decide_recommendation` (X16) writes Inventory and Procurement, and checks a role, not a brand;
  - `forecast.v_recommendation_explained` (X17).
- *Demo data.* Every ML output in T001 is synthetic, documented as a stand-in: the model versions, the benchmark rows, the forecasts ("13-week mean × seasonal index") and the recommendations (a SQL simplification of the engine).
- *Demand in the ledger.* On the 2,000-SKU demo (measured, section 1) the ledger holds 190,488 demand rows:

  | Movement type | Rows |
  |---|---:|
  | `HISTORICAL_DEMAND` (104 weeks of ERP import) | 186,675 |
  | `ISSUE_SALE` | 3,785 |
  | `ISSUE_SERVICE` | 28 |

  There are 7,602 hub × part series, and 76.0 % of their weeks are zero. Classes over the 7,221 series with demand:

  | Class | Series | Mean ADI | Mean CV² |
  |---|---:|---:|---:|
  | Intermittent | 5,299 | 16.2 | 0.20 |
  | Lumpy | 1,875 | 5.2 | 0.84 |
  | Smooth | 30 | 1.3 | 0.28 |
  | Erratic | 17 | 1.3 | 0.85 |

  Seasonal weights come from `ref.agro_calendar_week` (0.50–1.80), one curve for every part. Maintenance demand is almost invisible in the history.
- *Fleet.* There are 505 machines and 26 maintenance plans with 69 kit lines. `MaintenanceDueCalculator` (C#) projects the **next** due date per machine and plan; `fleet.fn_maintenance_due` (SQL) is its twin.
- *Broker budget.* 28 module subscriptions against the pinned budget of 45 (`TopologyBoundaryTests`, ADR 0017 §5).
- *Permissions.* Only `Forecasting.Recommendation.Decide` and `.DecideAnyBrand` exist. `util.require_brand_scope` (platform 0013) is used by transfers and purchase orders, but not yet by recommendations.

---

## 0. Summary of decisions

| # | Decision | Section |
|---|---|---|
| F0 | **#218 measured:** `catalog.v_part_demand_key` takes 4–6 ms at 2,000 SKUs and 65–80 ms at 20,000 SKUs. **No materialized view**; the views stay as they are. | 1 |
| F1 | **Inputs reach Forecasting only as event-fed copies** (ADR 0029 amendment 2), each written by a SECURITY DEFINER apply function under full state with a revision (14.14). Weekly demand per hub and week, the non-trivial demand keys, parts, warehouses with routes, and primary suppliers with their order terms. Stock positions and maintenance demand come in a **planning snapshot** that each run requests: Inventory and Fleet answer by event. No synchronous call, and nothing in `forecast` reads another schema. X15–X17 are done; **X21 changes** from a Contracts query to the demand copy. | 2 |
| F2 | **Maintenance demand is an additive, deterministic component** (BA UC01 step 3 (a)+(b), NFR08 (b)): Fleet projects kit demand per hub, part and week over the horizon. The stochastic base is trained on **non-service demand** (`ISSUE_SALE`, `HISTORICAL_DEMAND`), so service demand is never counted twice. | 2.3 |
| F3 | **Baselines first:** zero, naive, seasonal naive (52 weeks), MA(3), SES, Croston, SBA and TSB, in pure C#. The BA's five (zero, MA(3), SES, Croston, SBA) stay the KPI-02 reference. SSA is dropped: it adds the Intel MKL dependency for a method that is weak on intermittent series. | 3.1 |
| F4 | **One global ML.NET model:** FastTree with the Tweedie loss, direct multi-horizon (the horizon is a feature), over lag, rolling, calendar, category, hub and demand-class features. **Gated per demand class** (KPI-02, US07 card A.2): since ADR 0034 amendment 6 the gate judges the served per-series policy, nested inside the validation origins (chosen on 1–4, scored on 5–6), through `forecast.promote_policy`; `promote_model`'s verdict on the standalone model is information only (15.24, 12.1 F4). | 3.2 |
| F5 | **Method per series by backtest, not by assumption.** Rolling origin: 8 origins, 4 weeks apart, horizon 12 weeks. Each series picks the method with the lowest RMSSE on validation origins 1–6. **The choice is scored on test origins 7–8**, reported once in 8l1 (15.17); weeks 102–103 are left out of scoring and the class is computed per origin (12.1 F11, 15.25). A series with too little history takes its class's best method. Groups are pooled only where pooling won its backtest. | 4 |
| F6 | **Metrics that work with zeros:** RMSSE (primary, BA), MASE and scaled bias; never MAPE. Stored per model version × method × class (`benchmark_result`) and per series × method (`backtest_series`). | 4.3–4.4 |
| F7 | **Forecast output:** weekly quantity per hub × part for 12 weeks, with an 80 % interval (empirical backtest error quantiles per class and horizon band), the method, the class and the pooling group. **ROP = d̄·L + z·σ·√L** and **SS = z·σ·√L**, with a weekly review period (section 5.1). | 5 |
| F8 | **Recommendations** (US09, US10, US13) are a pure C# engine. Every proposal stores and shows (a) base, (b) maintenance, (c) lead-time buffer and (d) safety stock, plus its inputs, model, method and route or supplier terms (NFR08). | 5.2–5.4 |
| F9 | **Brand-scoped decision** (pending since #53): accept, override with a reason, or reject. Checked in the API (`Decide` + brand scope, `DecideAnyBrand` overrides) and in the database (`util.require_brand_scope`). UC01 as events, per MODULE_MAPPING 3.4: `TransferRequested` → `TransferApproved` / `TransferRejected` / `TransferCancelled`; `PurchaseRequested` → `PurchaseRequestAnswered`. The transitional objects are removed. | 6 |
| F10 | **NFR02:** a full forecast run (inference, intervals, ROP, recommendations; not training) is timed per phase on every run. Budget: **≤ 6 s at 2,000 SKUs**, asserted in CI at ≤ 15 s for runner noise; **≤ 60 s at 20,000 SKUs**, measured and recorded. Training and backtest have their own budgets. | 7 |
| F11 | **Demo data tells the story:** seasonal profiles per part category, a superseded part whose history continues, an OEM ↔ aftermarket group, a maintenance cluster due inside the horizon, and an exceptional order. It is date-proof, with a guard that a seasonal peak or the maintenance cluster lies in the 12-week horizon on every checked date. The **synthetic ML outputs leave T001**: forecasts and recommendations come from the real pipeline after loading. | 8 |

---

## 1. #218: the demand key on the demo catalogue (done in this PR)

**Method.** A throwaway PostgreSQL 17 container (the CI image `smartspare/postgres-faketime:17`, default settings, `work_mem` 4 MB) was used:
1. built with the MigrationRunner;
2. loaded with T001 at 2,000 and at 20,000 SKUs;
3. given realistic links, on top of T001's one supersession:
   - 210 interchangeable links (60 groups of three and 60 pairs);
   - 161 supersessions (80 two-step chains);
   - 30 mixed cases (the newest part of a chain also interchangeable with another part);
   - 371 parts with a non-trivial key in all.

Each query ran three times with `EXPLAIN (ANALYZE, BUFFERS)`, timed on a warm cache.

**Queries.**
- **Q1:** `SELECT * FROM catalog.v_part_demand_key`.
- **Q1b:** the same, non-trivial keys only (`current_part_id <> part_id OR group_id <> part_id`): the set a key-change event carries (section 2.1).
- **Q2:** the training series exactly as a forecast would build it. The ledger's demand movements, minus flagged exceptions, are joined to the key and summed as `quantity × factor` per hub × `group_id` × ISO week (Europe/Vilnius), with the service quantity apart.
- **Q2b:** the same aggregation without the key: the cost of the ledger alone.

**Results (ms, three runs).**

| Data | Q1 key, whole catalogue | Q1b non-trivial keys | Q2 pooled training series | Q2b without the key |
|---|---|---|---|---|
| 2,032 parts, 7,602 series, 190,488 demand rows, 1 link | 4.0–4.8 | 3.5–4.4 | 428–441 | 261–292 |
| same, 371 linked parts | 4.6–5.2 | 4.7–6.3 | 402–467 | 267–332 |
| 20,032 parts, 74,081 series, 1,855,534 demand rows, 371 linked parts | 73–79 | 58–61 | 4,414–4,537 | 2,782–2,864 |

**Findings.**
- The recursive views are cheap: about 4 µs per part, linear in the catalogue size. The planner estimates 200 rows for the view whatever its real size, but the join order it picks is right.
- What pooling adds to Q2 (+150 ms at 2,000 SKUs, +1.7 s at 20,000) is the extra hash join and the aggregate spilling to disk, not the views. Raising `work_mem` to 64 MB does not change it (4.47–4.67 s); the sort stays external.
- Q2 is not the query the forecast will run. The ledger stays in Inventory, and Forecasting reads its own weekly copy (F1), already aggregated per hub × part × week: 189,693 rows at 2,000 SKUs. Pooling then joins about 190 k rows to a key copy of a few hundred rows.

**Decision.**
- No materialized view. `v_part_successor`, `v_part_analogue_group` and `v_part_demand_key` stay as they are, and the mixed-case test (`PartAnalogueTests.The_mixed_case_resolves_to_the_end_of_the_chain_then_pools_by_its_group_and_counts_demand_once`) is unchanged.
- Inventory evaluates Q1b **inside each analogue write's transaction** and publishes the set (section 2.1). That costs about 60 ms per write at 20,000 SKUs, for a write a person makes a few times a week.
- Re-measure if the catalogue passes 100,000 parts or 5,000 links: an issue in `future`, created with the plan.

This closes #218 (all three to-dos: measured, the materialized view not needed, the mixed-case test green).

---

## 2. Inputs

### 2.1 Copies (ADR 0029 amendment 2; full state with a revision, 14.14)

Each copy:
- is written only by a SECURITY DEFINER apply function, which applies an event only if its revision is newer;
- is filled the first time by a publish job, which is also the repair tool;
- gets grants, a T03 assertion that the application roles cannot write it, and a `schema_diff.allow` entry.

| Copy in `forecast` | Event (publisher) | Unit of full state and revision | Notes |
|---|---|---|---|
| `demand_week_copy` (hub, part, week, `sale_qty`, `repair_qty`, `planned_kit_qty`; 14.2) | **`DemandWeekChanged`** (Inventory, new) | one hub × ISO week: every part's demand in it | Triggers on demand movements, on `inventory.demand_exception` and on the planned-kit shares mark the hub × week dirty (`inventory.demand_week_publication`, which also holds the week's revision). The job `inventory.demand-publish` publishes dirty weeks every 15 minutes and everything on demand (initial fill). That is 7 hubs × 104 weeks = 728 events for the backfill, then a few per day. US08 flags therefore reach the training data. |
| `demand_key_copy` (part, current part, group, factor), non-trivial rows only | **`PartDemandKeysChanged`** (Inventory, new) | the whole non-trivial set (371 rows in the measurement) | A statement trigger on `catalog.part_analogue` marks the set dirty in the analogue write's transaction; `inventory.demand-publish` claims it with the next revision and publishes Q1b (section 1) within 15 minutes, so no separate job is needed (14.4). A part with no row maps to itself. |
| `part_snapshot` (part, brand id and code, OEM number, description, unit, active) | `PartCatalogChanged` (exists; `PartSnapshot` gains `BrandId`, an additive field) | per part | X17: the explain view and the brand scope read it. Brand names stay in the client. |
| `warehouse_copy` + `route_copy` (from, to, transit hours, cost) | `WarehouseCatalogChanged` (exists; gains the routes from each warehouse, an additive field) | per warehouse | Archived hubs are not planned. Routes travel with their origin warehouse, which saves a subscription. A row trigger on `inventory.warehouse_route` marks the origin warehouse; `inventory.demand-publish` sends it with its routes; an event without routes leaves the copied routes as they are (8c2b). |
| `primary_supplier_copy` (+ MOQ, pack size, price in effect, currency) | `PrimarySupplierChanged` (exists; `PrimarySupplierSnapshot` gains four additive fields) | per part | The price is an **estimate** shown on the card; Procurement fixes the real price on the order line (ADR 0030). `procurement.lead-time-publish` runs daily as well, so a future price that takes effect reaches the copy. |
| `lead_time_default_copy` | `LeadTimeDefaultChanged` (exists) | single row | Unchanged. |

**Why copies, not Contracts queries.** MODULE_MAPPING (written in stage 2) planned three synchronous reads:
- `IStockQueries.GetPositions` and `IFleetQueries.GetOpenMaintenanceDemand` (X15);
- `Reporting.Contracts.ITrainingDataQueries` (X21).

ADR 0029 amendment 2 later made event-fed copies the rule and requires an ADR change for any synchronous read. The copies also keep a training or forecast job working while Inventory or Reporting is scaled to zero. ADR 0034 records the change of X21; it is question Q1 for the owner (section 14).

### 2.2 Planning snapshot (stock positions and maintenance demand)

Stock and open service orders change all day. Copying them movement by movement would be chatty: about 1 M broker messages a month is the ceiling (ADR 0017 §5). Instead, **each run asks for a snapshot**:
1. The run starts in the new status `awaiting_inputs` and writes **`PlanningSnapshotRequested`** (run id, as-of time, horizon weeks).
2. Inventory answers per hub with **`StockPositionsCaptured`** (run id, hub, lines: part, available, in transit including expected receipts, and the levels: safety stock, maximum stock and the "set by planner" marker with who and when; 14.2).
3. Fleet answers per hub with **`MaintenanceDemandCaptured`** (run id, hub, lines: part, week, uncalibrated quantity, attach rate, source `projected` or `open_order`, machine count; 14.3). Lines carry machine model ids, never customers.
4. When every active hub has answered both, the run continues (section 5). A run whose inputs have not all arrived within 10 minutes fails with the missing hubs named.

The snapshot is stored with the run (`forecast.run_stock_input`, `forecast.run_maintenance_input`), so an explanation shows the inputs **as of the run** (NFR08). It may be minutes old when a person decides. That is safe: Inventory validates the donor's stock again when it receives `TransferRequested` (SS200/SS201 → `TransferRejected`, UC01 E1).

### 2.3 Maintenance-driven demand (Fleet)

`MaintenanceDueCalculator` gains a pure **`ProjectOccurrences(plan, machine, readings, horizon)`**. Every threshold the machine is projected to cross inside the horizon counts, not only the next one:
- by hours, t_k = t_last + ⌈(D + k·E − h) / u⌉ days, with the usage rate u as today;
- by calendar, every interval date.

Each occurrence contributes the plan kit's quantities in the week it falls in. An occurrence already covered by a drafted or open service order is not projected again. Instead, that order's **unreserved** kit quantity is sent as `open_order`, so a held quantity is never counted twice.

It is unit-tested on the worked example of MAINTENANCE_PLANNING.md, extended to several crossings. A parity test with `fn_maintenance_due` checks that the first occurrence stays identical.

**Attach rate** (14.3, ADR 0034 amendment 2). Not every due service becomes an order at the dealer. Fleet calibrates the projection, as of the snapshot, over the 52 weeks before it:
- per brand × machine type (`machine_model.brand_id`, `machine_type_id`): attach rate = completed planned orders / due events (the occurrences `ProjectOccurrences` replays over that window from the readings), capped at 1;
- a group with fewer than 20 due events uses the overall rate; with fewer than 20 in the whole fleet the rate is 1 (uncalibrated);
- projection = due occurrences × kit × attach rate; open orders keep rate 1.

The pure `AttachRate` calculator is unit-tested (thin groups, the fallback, the cap). Both variants are **backtested** on the base's rolling origins: Forecasting asks for a backtest snapshot at each origin (`PlanningSnapshotRequested` with that as-of; Fleet uses only readings, orders and rates from before it) and compares the 12 weeks after it with the planned kits of the demand copy. RMSSE, MASE and bias of both variants are stored in `forecast.maintenance_backtest` (section 4.4) for the thesis, whatever the result.

**Additive, not a feature** (question Q3):
- There is no history of what was due before go-live. As a feature, it would be zero in 98 % of the training rows, and the model would learn nothing from it.
- The BA (UC01 step 3) and NFR08 (b) describe it as a separate, deterministic part.

Therefore:
- the **base** is trained and backtested on sales and repairs (`sale_qty` + `repair_qty`): `ISSUE_SALE`, `HISTORICAL_DEMAND`, and the service issues of repair orders and of parts added beyond a plan's kit. Only the part of a service issue that the plan's kit prescribes (`planned_kit_qty`, sent by Fleet as `PlannedQuantity`) is left out (14.2);
- **(b) maintenance** is the projection;
- **total demand = base + maintenance**, with nothing counted twice.

`HISTORICAL_DEMAND` is taken to be counter and field sales from the legacy ERP: a documented assumption, which the synthetic data follows (CMP-4). This also respects CMP-2: the forecast never changes a service interval; it only uses the intervals.

---

## 3. Methods

### 3.1 Baselines (pure C#, `Domain/Forecasting/Methods`)

| Method | Definition | Role |
|---|---|---|
| Zero | ŷ = 0 | BA benchmark; strong on very sparse series under RMSSE |
| Naive | ŷ = last week | the scale of RMSSE and MASE |
| Seasonal naive | ŷ = same week last year | yearly seasonality without a model |
| MA(3) | mean of the last 3 weeks | BA benchmark |
| SES | α optimised on the training window (grid 0.05–0.5) | BA benchmark |
| Croston | separate SES of sizes and intervals, ŷ = z/p | BA benchmark, intermittent |
| SBA | Croston × (1 − α/2) | BA benchmark, the bias-corrected Croston |
| TSB | SES of size and of demand probability, updated every period | intermittent with obsolescence (ADR 0008) |

Each method is a few dozen lines with unit tests on hand-computed series, including all-zero, a single demand and leading zeros. The literature's worked examples are cited in the tests.

### 3.2 ML.NET model (`Infrastructure/Ml`, packages `Microsoft.ML` and `Microsoft.ML.FastTree` only)

- **One global model** over all series, FastTree with the Tweedie loss. Demand is non-negative and zero-inflated, and Tweedie fits that better than squared error.
- **Direct multi-horizon.** A row is (series, origin week t, horizon h ∈ 1…12) with target y(t+h). To keep training at the size of series × weeks, each series-week gets **one randomly drawn h**, with a fixed seed. Direct forecasting avoids feeding predictions back as lags, which compounds error on zero-heavy series.
- **Features** (computed only from weeks ≤ t, so nothing leaks):
  - lags: 1, 2, 4, 13, 52;
  - rolling means: 4, 13, 52;
  - non-zero rate: 13, 52;
  - weeks since the last demand;
  - mean demand size;
  - ISO week of t+h (sin/cos) and its `ref.agro_calendar_week` weight;
  - part category, brand, hub, demand class and h.
- **Training job** `forecasting.train`: weekly, and on demand by `POST /api/v1/forecasting/models/train`. It runs through `JobRunner`: Quartz in the single host, `--job` in the service image. It:
  1. trains on the copy (non-service demand);
  2. runs the backtest (section 4);
  3. stores the model through `IModelStore` in the database (`forecast.ml_model_artifact`, bytea, with its SHA-256 over the zip's entries; ADR 0034 amendment 4), trained single-threaded so the same data and seed give the same model;
  4. registers **one candidate row per demand class** in `ml_model_version`, all pointing to the same file, with the class's `benchmark_result` rows;
  5. calls `forecast.promote_policy` per class (since 15.24; `promote_model` was the gate first and is now information only).

  A class serves the per-series choice only where the served policy beats the best BA benchmark by ≥ 10 % (KPI-02), scored nested on validation origins 5–6. Elsewhere the benchmarks keep serving: a legitimate result for the thesis, not a failure.
- **Inference** uses a `PredictionEngine` pool over the active file, in batches.
- **Hyperparameters** (trees, leaves, minimum examples per leaf, learning rate, Tweedie power) are **chosen by a seeded random search on the validation origins 1–6** (section 15, item 1; ADR 0034 amendment 3). The values of ADR 0034 are trial 0, the starting point. The chosen set and every trial are stored with the model; the test origins 7–8 never influence the choice.
- `EvolvabilityTests.MachineLearningPackages_AreReferencedOnlyByForecasting` keeps ML.NET inside the module. The image stays linux-x64; without SSA it needs no MKL.

---

## 4. Evaluation

### 4.1 Series and pooling

- A series is a hub × **demand key**:
  - a superseded part's demand moves to the end of its chain, multiplied by the chain's factor;
  - an interchangeable group is pooled (ADR 0027 decision 5; STAGE_7_PLAN section 8).
- Forecasts are produced for current, active parts only. A group forecast is split back to its members by their share of the last 52 weeks; the stocked member takes the rest when a share is zero.
- The backtest runs each group **both pooled and per member**. Pooling is used for a group only if its pooled RMSSE is lower, and the comparison is stored (thesis material).

### 4.2 Rolling origin

- History: 104 weeks. The first origin needs 52 weeks of training (seasonal naive, lag 52).
- **Origins** at weeks 64, 68, …, 92 (8 origins). Horizon 12 weeks, so the last origin ends at week 104.
- At each origin, every method is refit on the weeks before it. **The ML model is retrained at every origin**, so it competes on the same terms.
- **Selection is honest:**
  - each series picks the method with the lowest mean RMSSE over **origins 1–6**;
  - the chosen methods are scored on **origins 7–8** only;
  - the thesis reports that score next to the best single method and the ML model on the same origins;
  - whether a class serves the choice at all is the gate on the served policy, nested inside origins 1–6 (15.24, ADR 0034 amendment 6).
- **Too little history** (fewer than 4 non-zero weeks before the selection origins): the series takes its class's best method on origins 1–6. A series without any demand gets zero, and the run reports it as such.
- **Train / validation / test** (section 15):

  | Set | What | Used for |
  |---|---|---|
  | **Training** | the weeks before each origin (expanding window; every method and the ML model are refit at each origin) | fitting |
  | **Validation** | the 12-week windows after **origins 1–6** (weeks 64–95 as forecast targets) | hyperparameter search (15.1), method selection per series, the gate on the served policy (`promote_policy`, nested 1–4 / 5–6), ablations (15.9) |
  | **Test (held out)** | the 12-week windows after **origins 7–8** (weeks 88–103) | the reported scores only; nothing is chosen on them. Weeks 88–95 are also validation targets of origins 5–6: the test origins differ by their origin, not by disjoint weeks (ML_REPORT 3.3) |

  The production model is then retrained on all 104 weeks with the chosen hyperparameters. Promotion moves from "scored on 7–8" to validation so that the test set stays untouched, and since 15.24 the gate judges the served policy; the thesis reports the test score of what is served.

### 4.3 Metrics

- **RMSSE** (primary, BA US07, KPI-02):

  RMSSE = √( Σₕ (y − ŷ)² / H ÷ ( Σₜ (yₜ − yₜ₋₁)² / (n − 1) ) )

  The denominator is the in-sample naive one-step error, counted from the series' first non-zero week (as in M5).
- **MASE:** the same scale with absolute errors.
- **Scaled bias:** Σ(ŷ − y) / H divided by the in-sample mean |yₜ − yₜ₋₁|. The sign shows over- or under-forecasting, which matters for stock.
- A series whose scale is zero (constant history) gets no score. It is counted and listed, never dropped silently.
- **Aggregation:** series-weighted means per class, as the gate uses them; a value-weighted figure is reported alongside for the thesis.
- MAPE is never used. It is undefined on zero weeks, which are 76 % of the demo's weeks.

### 4.4 Stored results

- `benchmark_result` (exists) gains `bias`, and `forecast_method` gains `naive`, `snaive` and `tsb`.
- New `forecast.backtest_series` (model version, hub, key, method, pooled, RMSSE, MASE, bias, origins scored, selected).
- New `forecast.backtest_point` holds actual against forecast per origin and week, but **only for the showcase series** of the demo (section 8), for the thesis charts. Storing all points would be millions of rows.
- New `forecast.maintenance_backtest` (model version, origin, hub, variant `uncalibrated` or `attach_rate`, RMSSE, MASE, bias, planned-kit weeks scored): the maintenance projection with and without the attach rate (14.3), reported by the evaluation endpoint.
- `GET /api/v1/forecasting/models/{id}/evaluation` (+ `.csv`) returns:
  - per class × method: series, RMSSE, MASE and bias;
  - the ML gain against the best of the BA's five;
  - selected against best single method on origins 7–8;
  - pooled against per part.

  `docs/forecasting/FORECASTING.md` records the method and the figures of the release.

---

## 5. Outputs

### 5.1 Forecast run (`forecasting.forecast-run`, weekly on Monday at 05:00, and `POST /api/v1/forecasting/runs`)

For every active hub × current part with a series, the run produces:
- **Weekly forecast** for 12 weeks: base from the selected method, maintenance from the snapshot, total = base + maintenance (`demand_forecast` gains `base_qty`, `maintenance_qty`, `lower_qty`, `upper_qty`).
- **80 % interval:** the 10 % and 90 % quantiles of the selected method's backtest errors, per demand class and horizon band (1–4, 5–8, 9–12), added to the forecast and floored at 0. Maintenance is deterministic and adds no width.
- **σ:** the series' backtest RMSE of one-week-ahead errors of its selected method. It is never below the class median, so a sparse series is not given false certainty.
- **Lead time L** (weeks) from `ILeadTimes`: the primary supplier's lead time, else the default (ADR 0030). The source is recorded.
- **Service level** from `forecast.planning_policy` (one row, audited, If-Match; default 95 % → z = 1.645, review period R = 1 week, horizon 12 weeks), edited with `Forecasting.Policy.Edit`.
- **Safety stock SS = z · σ · √(L + R)** and **reorder point ROP = d̄ · L + SS**, with d̄ the mean weekly total forecast over L.
  - With R = 0 these are exactly the formulas of STAGE_7_PLAN section 8.
  - The weekly run adds one review period, so stock must cover the week until the next run.
  - √(L + R) assumes independent weekly errors. FORECASTING.md states this, and the fill-rate check (section 4.4, cut item 7) tests it on the holdout.
- Everything is stored per run in `forecast.series_plan` (run, hub, part, key, pooled, method, class, d̄, σ, L, L source, z, SS, ROP, base and maintenance over R + L).

### 5.2 Net position and the NFR08 decomposition

The decomposition is per hub and part over the cover period R + L. It keeps the existing CHECK `net = available + in_transit − (a + b + c + d)`:

| Driver | Definition |
|---|---|
| (a) base demand | base forecast over the review period R |
| (b) maintenance reserve | projected kit demand over R + L, plus the unreserved quantity of open orders |
| (c) lead-time buffer | base forecast over L |
| (d) safety stock | z · σ · √(L + R) |

Safety stock (d) is the planner's level when a planner set it (the "set by planner" marker), else the computed z · σ · √(L + R); `max_stock_qty` caps the order-up-to level whenever it is set (14.2). Inventory validates its own level when a transfer arrives; a disagreement ends as `TransferRejected`, which is visible and compensated. Publishing the computed safety stock back to Inventory is `future` (#343).

### 5.3 Recommendation engine (pure C#, `Domain/Recommendations`)

1. **Shortage** where net < 0, with quantity ⌈−net⌉.
2. **Transfer** (US10): donors at other hubs, each with surplus = available − its own (a + b + c + d) > 0.
   - Only routes with transit ≤ 24 h are considered, the cheapest first.
   - One donor, the largest that covers the shortage; otherwise the remainder is proposed from the next donor or as a purchase.
   - The alternative cost (the purchase) is stored for "saving against the alternative".
3. **Purchase** (US13, UC01 A1) when no donor covers the shortage. It goes to the primary supplier, rounded up to MOQ and pack size, with expected arrival = today + L and an estimated cost from the copy. If no primary supplier exists, the recommendation is flagged "no supplier" and kept.
4. Every proposal stores:
   - its drivers (a)–(d);
   - available and in transit;
   - the run, model version, method, class, σ, z, L and its source;
   - the pooling group;
   - the donor and route (transit hours, cost) or the supplier terms (MOQ, pack, rounding).

   `ck_recommendation_net_position` stays the database's guarantee that the parts add up.
5. Open recommendations of earlier runs are expired when a newer run covers the same hub and part (`expire_open_recommendations`).

Unit-tested on hand-made positions: the UC01 example (CP-4821, KLP 38 / PNV 6), no donor, donor below its buffer, route over 24 h, MOQ rounding and the no-supplier case.

### 5.4 Explanation (US09, NFR08)

`GET /api/v1/forecasting/recommendations/{id}/explanation` returns:
- the four drivers with their shares;
- the inputs as of the run;
- the method chosen and why: its backtest RMSSE against the runner-up and the best of the BA's five, and whether the ML model is active for the class;
- the history and the forecast with the interval;
- the maintenance lines (week, model, machine count);
- L and its source, the service level and z;
- the donor and route, or the supplier terms.

It is computed from Forecasting's own tables. A new local `forecast.v_recommendation_explained` reads `part_snapshot` and `warehouse_copy` and replaces the transitional view (X17). Names of people (decided by) are resolved in C#, as elsewhere.

---

## 6. Decisions as events (#14) and the brand scope

- **API.** `POST /api/v1/forecasting/recommendations/{id}/accept`, `/override` (quantity and reason) and `/reject` (reason), with If-Match. Permission `Forecasting.Recommendation.Decide`, plus brand scope on the part's brand unless the user holds `DecideAnyBrand`. The rule is the `BrandScopedActionHandler`, as for transfers and purchase orders.
- **Database twin.** `forecast.record_recommendation_decision(id, decision, qty, reason)` is SECURITY DEFINER. It calls `util.require_permission('Forecasting.Recommendation.Decide')` and then `util.require_brand_scope('Forecasting.Recommendation.DecideAnyBrand', <brand of the part from part_snapshot>, 'recommendation')`. It writes the decision and the outbox row in one transaction. Parity is mapped in `PolicySqlPermissionParityTests`. T03 asserts:
  - an own brand passes;
  - a foreign brand is refused;
  - a mixed set of brands is refused;
  - `DecideAnyBrand` overrides the brand check;
  - each refusal states its fixture (`pg_temp.expect_error` with the recommendation's existence and status).
- **Transfer flow** (MODULE_MAPPING 3.4):
  1. Accept or override writes `TransferRequested`, carrying the decision itself (ADR 0024: the consumer acts as the user for attribution only).
  2. Inventory's consumer creates and approves the transfer (`recommendation_id` on the transfer order).
  3. It writes `TransferApproved`, or on SS200/SS201 `TransferRejected`, and Forecasting returns the recommendation to `open` with the attempt in the audit trail.
  4. `TransferCancelled` is written from now on, as #14 lists it.

  An integration test covers each step, and the topology test does the round trip over RabbitMQ.
- **Purchase flow.** `PurchaseRequested` goes to Procurement's consumer, which adds a line to the consolidated draft order of the supplier and hub (as the transitional function did). It answers **`PurchaseRequestAnswered`** (accepted with the order id and number, or rejected with code and message). This is one event instead of the two named in MODULE_MAPPING, which saves a subscription.
- **"Awaiting fulfilment"** (#14 Q3): `status = accepted AND document id IS NULL`, shown as its own label in the UI. No new status is needed.
- **Removed:** `forecast.decide_recommendation`, `forecast.fn_stock_position` and the transitional `v_recommendation_explained`, together with the replaced `TransferApiTests` no-outbox test. CHANGELOG lists them under "Breaking changes".

**Broker budget.** New subscriptions:

| Module | Subscriptions | Count |
|---|---|---:|
| Forecasting | `DemandWeekChanged`, `PartDemandKeysChanged`, `PartCatalogChanged`, `WarehouseCatalogChanged`, `StockPositionsCaptured`, `MaintenanceDemandCaptured`, `TransferApproved`, `TransferRejected`, `TransferCancelled`, `PurchaseRequestAnswered` | 10 |
| Inventory | `PlanningSnapshotRequested`, `TransferRequested`, `PlannedKitSharesStated` (8c1b, 14.3) | 3 |
| Fleet | `PlanningSnapshotRequested` | 1 |
| Procurement | `PurchaseRequested` | 1 |
| **Total** | | **15** |

That gives **43 of 45** (42 at approval; the planned-kit backfill of 14.3 adds one). The routes ride on `WarehouseCatalogChanged`, the brand id on `PartSnapshot`, and the purchase answer is one event. Without these three savings the total would be 46, over the limit.

---

## 7. NFR02: timing

- **What is timed.** The BA's NFR02 is "ML batch inference: full multi-warehouse forecasting run across all 20,000 SKUs ≤ 60 s". The timed run covers:
  - reading the copies and the snapshot;
  - building features;
  - inference for every series and week;
  - intervals, ROP and recommendations;
  - writing the results.

  Training and the backtest are a separate weekly job with their own budget. Every run records its phase timings (`forecast_run.timings` jsonb) and the OpenTelemetry histogram `smartspare.forecast.run.duration` with a phase tag.
- **Budgets:**

  | Scope | Series | Budget | Where measured |
  |---|---:|---|---|
  | Run, 2,000 SKUs | ~7,600 | **≤ 6 s** (CI asserts ≤ 15 s for runner noise; the measured figure is in every PR touching the run) | integration test on T001 |
  | Run, 20,000 SKUs | ~74,000 | **≤ 60 s** (NFR02) | `workflow_dispatch` job with T001 at 20,000; recorded in FORECASTING.md and on the stage issue |
  | Training + backtest, 2,000 SKUs | ~7,600 × 8 origins | ≤ 5 min | the same integration run |
  | Training + backtest, 20,000 SKUs | backtest on a stratified sample of 7,600 series; final model on all | ≤ 30 min | the same `workflow_dispatch` job |

- **Hardware.** The BA names an Azure B2s (2 vCPU, 4 GiB). Production runs Container Apps jobs (ADR 0009), so stage 10 repeats the 20,000 measurement in Azure on a job of the same size (#85). The reference point today: reading 1.86 M ledger rows takes 2.8 s in PostgreSQL alone, and the copy is read in about a tenth of that at 2,000 SKUs.
- **If 20,000 exceeds 60 s,** the run is parallelised per hub before anything else is changed (the series are independent).

---

## 8. Demo data (T001, date-proof)

The story T001 must make visible, every date relative to go-live as today:

1. **Seasonality before the season:** four seasonal profiles per part category, as a T001 table by ISO week:

   | Profile | Weeks | Parts |
   |---|---|---|
   | Winter workshop overhaul | 1–9 | belts, bearings, seals |
   | Spring sowing and tillage | 10–19 | tillage tools, seed-drill parts |
   | Harvest | 26–35 | chopper blades, knife sections, concaves |
   | Autumn tillage | 36–44 | |

   About 120 **showcase parts** get higher volume (lumpy and erratic) and a peak of 3–5× the base in their profile. Calendar and category features let the ML model learn the peaks; MA(3) and SES lag behind them. This is honest: the generating process has structure that only some methods can use.
2. **Intermittent parts:** the existing 75 % zero weeks stay. The expected and acceptable result is that SBA or TSB wins many of them.
3. **A superseded part:** a CLAAS filter with 94 weeks of history is superseded 10 weeks before go-live by a new number with 10 weeks of history (ADR 0027 chain). The demo compares the pooled and the unpooled forecast of the new part (US15).
4. **An interchangeable group:** an OEM part and its Baltic AP aftermarket equivalent with split demand, pooled.
5. **A maintenance cluster:** 12 Lexion combines based at PNV, with readings that reach 500 h in 2–6 weeks from today. Their oil and fuel filters show a visible (b) in PNV's recommendations.
6. **An exceptional order** (US08): one bulk export row above mean + 3σ, flagged with a reason and excluded.
7. **UC01 kept:** CP-4821 has surplus at KLP and a shortage at PNV.
8. **A service history with kits** (14.3): the completed planned orders of the backtest window carry their kit lines, issued as `ISSUE_SERVICE` with the planned share recorded, and about 75–85 % of the due events become orders (varying by brand and machine type), so the attach rate and the projection backtest have something to measure. Planned kits never enter the base series.

**The synthetic outputs leave T001:** model versions, benchmark rows, `demand_forecast`, recommendations and their decisions.
- After T001, "Load demo data" and the demo refresh (ADR 0032) run `forecasting.train` and `forecasting.forecast-run` through `JobRunner`.
- KPI-04 decisions are made by a short demo step through `forecast.record_recommendation_decision`, as demo users with their real brand scope: about 80 % accepted, some overridden with a reason, some rejected, some left open.
- Every new insert keeps an explicit `ORDER BY` (stable ids).
- `PsqlScript` gets no new meta-command, and `DemoRefreshTests` stays green.

**Date-proof.**
- The existing date checks (300 SKUs on 8 dates; 2,000 SKUs on today and the key dates) gain a T001 guard: the 12-week horizon from next Monday overlaps at least one seasonal peak or the maintenance cluster. The four profiles and the cluster, which is placed relative to today, make this true on every date. On the defence date (16 February 2027) the horizon covers weeks 8–19: the spring peak and the winter overhaul tail.
- An integration test runs the real pipeline on T001 at 300 SKUs and asserts the story:
  - the showcase seasonal series' forecast rises into their peak;
  - the superseded part's forecast uses the pooled history;
  - PNV's filters carry a maintenance reserve;
  - CP-4821 yields the KLP → PNV transfer.

---

## 9. Screens (`Features/Forecasting`, MudBlazor, mobile-first)

| Screen | Content | Permission |
|---|---|---|
| Forecasting overview `/forecasting` | last runs (status, phase timings, series, inputs as of), "Run now", the active model per class | `Forecasting.Forecast.View`; run: `Forecasting.Run.Start` |
| Models `/forecasting/models` | versions, status, the evaluation table per class × method (RMSSE, MASE, bias, ML gain against the best of the BA's five), pooled against per part, selected against best single; CSV | `Forecasting.Forecast.View`; train: `Forecasting.Model.Train` |
| Series `/forecasting/series?hub&part` | history (sale and service), forecast with the 80 % band and the maintenance part stacked, method chosen and backtest scores, pooling group | `Forecasting.Forecast.View` |
| Recommendations `/forecasting/recommendations` | list by hub, brand, kind and status; card with (a)–(d) and "Explain calculation" (section 5.4, a stacked bar with numbers and text, not colour alone); accept, override with reason, reject; "awaiting fulfilment" | view: `Forecasting.Forecast.View`; decide: `Decide` (+ brand scope) |
| Planning policy | service level, review period, horizon (If-Match) | `Forecasting.Policy.Edit` |
| Exceptional demand `/inventory/demand-exceptions` (#104) | candidates (mean + 3σ), flag or unflag with a reason, history | `Inventory.Demand.Flag` |

- **Permissions.** New: `Forecasting.Forecast.View`, `Forecasting.Run.Start`, `Forecasting.Model.Train`, `Forecasting.Policy.Edit`, each added by a migration through `iam.grant_default_permission`, with codes pinned in the internal-token bitset (ADR 0028). Defaults:

  | Permission | Holders |
  |---|---|
  | View | every planning role: brand manager, planner, directors, administrator |
  | Run.Start | planner, administrator |
  | Model.Train | administrator |
  | Policy.Edit | administrator |

  Reads are not brand-scoped (stage 3 decision); deciding is.
- **Charts** use MudBlazor's chart component with an accessible table beside each chart (WCAG 2.1 AA, CMP-3); icons sit next to status colours.
- **bUnit.** Every screen has a bUnit test, waiting after every click (`TestStyleTests`). One test asserts that every recommendation card renders all four drivers (NFR08's "automated UI rendering assertion").
- **E2E scenario D** (three people, three widths, 14.17):
  1. the planner (820, tablet) runs the forecast;
  2. the brand manager (1280, desktop) opens CP-4821's recommendation, explains it and accepts it;
  3. the KLP keeper (390, phone) sees the approved transfer and dispatches it;
  4. the scenario ends by checking the firm reservation at KLP in Inventory.

  A layout-check entry is added for every new screen at 390, 820 and 1280 px.

---

## 10. Standing rules, applied

- **API documentation in the same PR as each endpoint:** a row in API_DOCUMENTATION.md, an OpenAPI summary and description, and ProblemDetails examples and error codes. A smoke sample goes into `EndpointSmokeTests` for every new GET and required query parameter.
- **Every API guard has a DB twin:**
  - the decision (section 6);
  - starting a run: `forecast.start_forecast_run`, which needs `Forecasting.Run.Start`;
  - starting training: `Forecasting.Model.Train`;
  - the policy: `util.trg_require_write_permission` on `planning_policy`;
  - the US08 flag: the existing `inventory.flag_exceptional_demand` with `Inventory.Demand.Flag`.

  Every new write path gets a T03 assertion; every copy gets a "not writable by the application roles" assertion.
- **Any SQL change:** `schema_diff.allow` entries, the pinned SQL assertion count in `tools/verify_database.sh`, README, ARCHITECTURE_DECISIONS and BACKEND_REQUIREMENTS. New migrations only; applied scripts are never edited (`db/sql/applied.sha256`). Cross-module order uses `[MigrationDependsOn]`. The database steps run in CI.
- **Readers live in Infrastructure.** Decisions are pure Domain code:
  - the methods, metrics, backtester, selector, interval, ROP and safety stock;
  - the engine and the occurrence projection.

  Readers only load (`ReadModelPlacementTests`).
- **Time from `TimeProvider`** in the jobs, the run and the consumers. ML.NET seeds are fixed, so training is reproducible in tests.
- **Jobs.** The new jobs are `forecasting.train`, `forecasting.forecast-run`, `inventory.demand-publish` and `inventory.demand-key-publish`. They run through `JobRunner`: Quartz only in `SmartSpare.Host`, `--job` in the service images. Their Container Apps cron entries are added to #85 for stage 10, next to the existing ones.
- **A refused fact is parked and visible** (ADR 0029 amendment 4). A demand week or key for a part the copy does not know yet is applied anyway, because ids are plain values and the part arrives by its own event. A `TransferRejected` is a designed answer and returns the recommendation to open; it is not a parked fact.
- **Generated deploy workflows:** if a project reference changes (ML.NET packages are package references, not project references), run the generator and `tools/check.sh deploy-paths`.
- **Breaking changes** go into CHANGELOG `[Unreleased]` in the same PR: the removed transitional SQL objects, the changed `demand_forecast` and `recommendation` columns, and T001 no longer writing ML outputs.
- **Traceability:** every PR that builds a traced requirement updates its row in TRACEABILITY.md (UC01, UC05, UC07, US07–US10, US13, US15, NFR02, NFR08, CON-1).
- **Coverage:** the gate stays 74. Target **≥ 76 %** at v0.8.0 (77 at the freeze): the methods, metrics, backtester, engine and projection are pure and tested on real behaviour, with no mock-only tests. Every PR and log entry reports the figure in two lines: "added by tests" and "moved out of the metric".
- **Local checks:** only the affected steps, one at a time. Integration, database and E2E run in CI. The 20,000-SKU measurement runs as a `workflow_dispatch` job, not on the owner's machine (14.21 item 1).
- **One PR at a time** where PRs share the SQL manifest, the matrix or pinned counts (14.21 item 2).

---

## 11. Documentation

| Document | Content | PR |
|---|---|---|
| ADR 0034 Forecasting pipeline | F1–F10: inputs as copies and the planning snapshot (X21 changed), methods, model, per-series selection, evaluation, decomposition, decisions as events | 8b |
| ADR 0008 amendment | SSA dropped, TSB/naive/seasonal naive added, selection per series with promotion per class | 8b |
| MODULE_MAPPING, MODULE_INTEGRATION | X15–X17 and X21 done; new copies, snapshot and decision flows (Mermaid) | 8b (plan), 8i (as built) |
| `docs/forecasting/FORECASTING.md` | method, features, metrics, formulas, assumptions (√L, non-service base, ERP history as sales), measured timings, evaluation tables | 8f, 8l |
| API_DOCUMENTATION, FRONTEND.md user flows | every new endpoint and error code; flows for run, explain and decide | per PR |
| REQUIREMENTS / TRACEABILITY, CHANGELOG, README, ARCHITECTURE_DECISIONS §9/§11/§13, BACKEND_REQUIREMENTS, DATA_DICTIONARY/DDL/ERD | release state and evidence | 8n |

---

## 12. Pull requests

Effort: **S** ≈ a quarter day, **M** ≈ half a day, **L** ≈ a full day, at the pace of stage 7. Each PR:
- CI green (the full gate), then rebase-merge;
- a 3-line log entry on the stage issue, only after `MERGED`;
- locally, only the changed steps, one at a time.

| PR | Scope | Effort | Depends on | Acceptance |
|---|---|---|---|---|
| **8a** | This plan; the stage issue; #218 measured and closed | S | — | merged after the owner's review; on approval: per-PR issues, the `future` issue for re-measuring #218, a #85 comment for the cron jobs |
| **8b** | ADR 0034, the ADR 0008 amendment, MODULE_MAPPING X15–X17 and X21 as planned | M | 8a | ADRs accepted by the owner before any SQL |
| **8c1** | Demand copy: dirty-week queue (trigger on demand movements and exceptions), `DemandWeekChanged`, `inventory.demand-publish`, `forecast.demand_week_copy` with its apply function and consumer; the double-counting rule (14.2: `PlannedQuantity` from Fleet, sale/repair/planned split) | L+ (1.25) | 8b | backfill equals the ledger per hub × part × week (a test sums both); out-of-order and redelivery tests; T03 copy not writable |
| **8c1b** | Planned-kit backfill (12.1 F1, 14.3): `fleet.service_order_line.qty_planned` set at completion by a trigger with `fleet.planned_kit_share` (the rule of `PlannedKitShare`) and backfilled by the migration; `PlannedKitSharesStated` from the manual job `fleet.planned-kit-publish`, recorded by Inventory; `PlannedQuantity` nullable; T001 records the demo shares; ADR 0034 amendment 2 (the `HISTORICAL_DEMAND` limitation) | M (0.5) | 8c1 | SQL rule cases, live trigger and backfill (T02), owner-only backfill and no app write (T03); end-to-end: a kit without its share counts as repair, the job restores it in Forecasting's copy |
| **8c2a** | `PartDemandKeysChanged` (dirty mark by a trigger on the analogue links, published by `inventory.demand-publish`); `forecast.demand_key_copy`; `forecast.part_snapshot` (+ `BrandId`) | M (0.5) | 8c1 | the mixed case pooled from the copy sums to the ledger total; newest revision wins; subscriptions ≤ 45 |
| **8c2b** | `warehouse_copy` + `route_copy` (routes on `WarehouseCatalogChanged`); `PrimarySupplierSnapshot` + order terms and price | M (0.5) | 8c2a | newest event wins; routes and terms in the copies; subscriptions ≤ 45 |
| **8d** | #104: exceptional-demand API (candidates, flag, unflag with reason) and screen; a flag republishes its week | M | 8c1 | flagged row excluded from the copy; T03 permission assertion; bUnit |
| **8e** | Pure forecasting domain: series and pooling/split, classification (parity with `fn_classify_demand`), the 8 baselines, RMSSE/MASE/bias, rolling-origin backtester, selector, interval, SS/ROP and decomposition calculator | L | 8b | hand-computed tests for every method and metric; coverage figure up |
| **8f1a** | The model (15.13 docs included): ML.NET 6 packages; `FeatureBuilder` (direct multi-horizon rows, nothing from the target period on, frequency-aware); `FastTreeModel` (FastTree-Tweedie, one-hot categories, single-threaded and seeded, batched prediction, a hash over the zip's entries); `forecast.ml_model_artifact` with the database `IModelStore` and the pinned columns (ADR 0034 amendment 4); a Forecasting integration-test project | M+ (0.75) | 8e | same data and seed give the same model hash and forecasts; no feature leaks; a missing or altered model is never loaded; T03: only the training job stores a model, no direct pinning |
| **8f1b** | Training and evaluation: `forecasting.train` (weekly, Sunday 03:00) over the demand and key copies; the backtest of the eight baselines and the model, retrained at every origin; `benchmark_result` with the set (validation/test) and bias, `backtest_series`, `forecast_method` gains `naive`, `snaive`, `tsb`; promotion per class on validation against the BA's five (`promote_model`); retention of model files; the full 2,000-SKU backtest as its own CI job (`tools/ml_backtest.sh`, 45-minute budget, results as the job summary) | L (1.0) | 8f1a, 8c2b | training on a small slice is reproducible end to end; promotion follows the gate on validation (T02); the 2,000-SKU job green within its budget |
| **8f1c** | The models API: `GET …/models`, `GET …/models/{id}` (metrics per class and set, the reproducibility record), pin and unpin with `Forecasting.Model.Manage` (API and DB, audited), API docs and smoke samples; FORECASTING.md (the job, its schedule, rerunning, failures) | M (0.5) | 8f1b | pinned models survive retention; T03 for the pin function; docs complete |
| **8f2a** | The features of 15.15: the part category (`PartSnapshot.CategoryCode`, additive; `forecast.part_snapshot.category_code`), the agricultural calendar of the target week (`ref.agro_calendar_week`), the peers' demand (other series of the same hub and category); the TSB + model combination as a method (`tsb_fasttree`); the ablation on the validation origins in the CI backtest job | M (0.75) | 8f1 | features leak-free (tests); the ablation table with all groups, each left out and none; the combination scored per series and class |
| **8f2b1** | The search of 15.1: 24 seeded trials (trial 0 ADR 0034's set) scored on validation origins 1–6, the chosen set (lowest validation RMSSE, ties to fewer trees) and its learning curve per tree count, stored (`forecast.hyperparameter_search`, `hyperparameter_trial`, `learning_curve`); job `forecasting.tune` (on demand) and the CI job "Hyperparameter search at 2,000 SKUs"; the training job uses `FastTreeSettings.Chosen` | M (0.5) | 8f2a | same seed, same scores; the trial table and curve in the CI summary and ML_REPORT.md |
| **8f2b2** | Permutation Feature Importance (15.3, `forecast.feature_importance`) and the reproducibility record (15.7: git commit, data-snapshot SHA-256, seed on `ml_model_version` and in `GET …/models/{id}`) | M (0.5) | 8f2b1 | PFI reproducible with the seed; the same commit, data and seed give the same model hash |
| **8f3** | Experiment tracking (15.2): MLflow in the AppHost, `IExperimentTracker` over MLflow's REST API (run per training, parameters, metrics per origin and class, model version, chart artefacts), a no-op where it is not configured | M (0.5) | 8f2 | unit tests against a recorded HTTP exchange; one CI run against an MLflow service container in the evaluation job (8l1) |
| **8g1a1** | The "set by planner" marker and "Revert to computed" in Inventory (API + DB twin, audited; 14.2), shown on the stock position screen | S (0.25) | 8c2 | marker and revert tests in API and DB (T03) |
| **8g1a2** | Planning snapshot, stock side: `PlanningSnapshotRequested`, Inventory `StockPositionsCaptured` with the levels and the marker; run input tables | M (0.5) | 8g1a1 | all-hubs-answered and timeout tests |
| **8g1b1** | Maintenance projection: Fleet `MaintenanceDemandCaptured` with `ProjectOccurrences` and the attach rate per brand × machine type with its fallback (14.3), as of the snapshot's moment; Forecasting's maintenance input and a run's snapshot waiting for both sources | M (0.5) | 8g1a2 | occurrence tests on the worked example, several crossings, first occurrence equal to the due calculation; `AttachRate` tests (thin group, fallback, cap) |
| **8g1b2** | Backtest snapshots at the rolling origins; `forecast.maintenance_backtest` with and without the rate | M (0.5) | 8g1b1, 8e | both backtest figures stored |
| **8g1b3** | Grouped permutation importance (15.18), the final validation table, the final configuration fixed and its models pinned; the copy-leak guard (12.1 F6, 15.19); the installed base recorded, not built (15.19) | S (0.25) | 8g1b2 | grouped importance in the CI summary next to the per-feature table and the ablation; the guard fails on a leaked copy row |
| **8ci-a** | CI speed A (15.20 item 3, #386): one migrated template database, a copy per host test collection (database grants re-applied from the bootstrap, privilege self-check on a copy, read-only template, leak guard per copy), the host tests in four parallel collections | S | 8g1b3 | three consecutive green integration runs via workflow_dispatch, recorded here |
| **8ci-b** | CI speed B (15.20 item 3, #387): the database steps (SQL suite, schema diff, upgrade, demo dates) in their own job; the new job added to the ruleset's required checks after it passed on main | S | 8ci-a | the job green on main; ruleset read back |
| **8g2a** | Split from 8g2 for size (4 December, #391): `forecast.planning_policy` (one audited row, If-Match, DB twin `util.trg_require_write_permission`), `GET`/`PUT /api/v1/forecasting/policy`; permissions `Forecasting.Forecast.View`, `Forecasting.Run.Start`, `Forecasting.Policy.Edit` (`identity/0032`; `Forecasting.Model.Train` is not added: `Model.Manage` already covers training on demand, 8f1c) | S | 8f1c | T03 refusal and audit assertions; host tests for every role, If-Match and the DB twin |
| **8g2p** | The gate judges the served per-series policy (owner, 4 December, 15.24, #400): nested choice on validation origins 1-4, scored on 5-6 against the best BA benchmark; fallback to the best baseline; `forecast.policy_gate`, `forecast.promote_policy`; ADR 0034 amendment 6; the result in ML_REPORT and `policy.csv` with E1 | M (0.5) | 8g2a | per-class result reported to the owner; recorded E1 figures unchanged |
| **8g2b1** | The forecast run's content (#336): the training also stores σ per series and the interval calibration for both serving policies; `ForecastComputation` serves each series as the gate decided (choice or fallback; the model in one batch where served), splits pooled series by share, adds the snapshot's maintenance, computes SS/ROP with the policy, lead times and planner levels, writes `demand_forecast` (base, maintenance, interval) and `series_plan` by COPY, timings and the duration metric; NFR02 at 2,000 SKUs asserted (≤ 15 s) in the E1 backtest job | L | 8g2p, 8g1b1 | timing in the job summary and the PR |
| **8g2b2** | The run's lifecycle (#402, ADR 0035): `POST /runs` 202 + Location, `GET /runs/{id}`, `forecast.start_forecast_run` (DB twin; a second POST returns the active run), claim `FOR UPDATE SKIP LOCKED`, lease and heartbeat, one active run per scope by a partial unique index, the trigger and the job through `JobRunner` | M | 8g2b1 | concurrent claims, expired lease, crash mid-run, second POST |
| **8g2q1** | F11 (1), 15.25: the demand class at each origin from the weeks before it (feature, gate grouping, class-best fallback); ADR 0034 amendment 7; the recorded E1 results re-recorded and every moved figure of ML_REPORT updated (the guard trigger's stale message is #408, stage 11, to keep this PR free of SQL) | M (0.5) | 8g2b | a test that changes the weeks after an origin and shows the class, the features and the choice do not move; the moved figures reported to the owner |
| **8g2q2** | F11 (2), 15.25: weeks 102–103 excluded from scoring at every origin for every method (the scored horizon of origin 8 is its first 10 weeks); the 8l1 sensitivity pre-registered (ML_REPORT 3.1, 15.17) | S (0.25) | 8g2q1 | validation figures unchanged by this PR (it touches only test origin 8); a scoring test with excluded weeks |
| **8g2c** | 15.4 inference optimisation (measured before and after) and 15.8 structured model I/O logging, `forecast.run_issue` and the fallback for a missing or corrupt model file (#392) | M | 8g2b | both timings in ML_REPORT and FORECASTING_JOBS; invalid-input and corrupt-file tests |
| **8g2d** | 15.11 "try a series": `POST /api/v1/forecasting/predictions` with `Forecasting.Prediction.Try`, limits, rate limiting, plain-language validation, docs and smoke sample (#393); each call recorded in `forecast.prediction_try` with a 90-day retention, the model's forecast shown for comparison (15.36) | M | 8g2b | API, DB twin and limit tests |
| **8h** | Recommendation engine and explanation: transfers (≤ 24 h, cheapest, donor surplus), purchases (MOQ/pack, no-supplier flag), local `v_recommendation_explained`, `GET …/explanation`; `fn_stock_position` removed | L | 8g2 | UC01 and edge cases unit-tested; every proposal satisfies the NFR08 CHECK |
| **8i** | Decisions as events (#14): decide endpoints with brand scope and DB twin; `TransferRequested` and the three transfer events written by Inventory; `PurchaseRequested` → `PurchaseRequestAnswered` in Procurement; consumers in Forecasting; `decide_recommendation` removed; topology round trip | L+ (1.25) | 8h | #14's acceptance list ticked; brand-scope T03 set; compensation test |
| **8j** | Screens of section 9 (except #104, done in 8d), bUnit, layout-check entries, E2E scenario D | L+ (1.5) | 8i | bUnit incl. the four-driver assertion; scenario D green at three widths |
| **8k1** | Demo story data (section 8 items 1–8): seasonal profiles and showcase parts, the superseded filter, the OEM/aftermarket group, the PNV cluster, the service history with kits; the horizon guard (15.37) | M (0.5) | 8i | `demo-dates` green on every date; `DemoRefreshTests` green |
| **8k2** | Synthetic outputs removed; the pipeline after load and refresh; demo decisions; story integration test; seed snapshot | M (0.5) | 8k1 | `demo-dates` green on every date; `DemoRefreshTests` green; story integration test green |
| **8l1** | Evaluation for the thesis: evaluation endpoint and CSV, pooled vs per part, selected vs single, the maintenance projection with and without the attach rate, KPI-01 fill-rate check on the holdout; the 20,000 `workflow_dispatch` job; FORECASTING.md figures | M+ (0.75) | 8k | figures recorded from CI runs, not typed in |
| **8l2** | The real-data backtest (15.10): a download script for the Car Parts dataset (Zenodo, doi:10.5281/zenodo.4656022, SHA-256 checked, data not committed), the frequency-aware backtest (monthly, period 12) as the job `forecasting.carparts-backtest`, results stored with `dataset = 'carparts'` and reported next to the synthetic ones | L (1.0) | 8f2 | class mix and the six baselines' MASE/RMSSE agree with the earlier analysis (`carparts_analysis.py`, single holdout) before the rolling-origin figures are reported |
| **8m** | Observability: run metrics, model and promotion gauges, Grafana panels, alert on a failed or missing weekly run (Terraform rule count in `infra/grafana/tests`) | S | 8g2 | alert test green |
| **8n** | Docs, traceability, CHANGELOG, release v0.8.0 | M+ (0.75) | all | exit criteria 13 with evidence; tag and release published |

**Total at the approval of section 15:** about 23.5 PR-days (8f1 split into 8f1a, 8f1b and 8f1c, +1.0): 16.5 before section 15 (14.75 in 8a, 0.5 for 14.2, 0.5 for 8c1b, 0.5 for the attach rate of 14.3, 0.25 for the 8c2 split) plus **6.0** for the university's ML assessment criteria (section 15). The effort column above includes them: 8f2 and 8f3 and 8l2 are new rows; 8g2 grows by 1.0 (15.4, 15.8, 15.11), 8j by 0.5 (15.5) and 8l1 by 2.0 (15.3 note, 15.6, 15.9, 15.12), stated in their issues. Later decisions grew the stage to about 25.75 (15.21), 26.25 (8g2p, 15.24) and **27.25** with the docs consistency PR, 8g2q1 and 8g2q2 (15.25); the remaining work is in the status at the top.

### 12.1 Found during the stage

Every real finding of the stage, with its fix (the standing rule of STAGE_7_PLAN 12.1). Findings are cited as "12.1 Fn"; the F-labels of section 0 are decisions, not findings.

| # | Found | Finding | Fix |
|---|---|---|---|
| F1 | 2 Dec, owner review of 8c1 | An older `ServiceOrderCompleted` without `PlannedQuantity` read as 0, so the planned kits of every order completed before 8c1, the T001 demo history included, stayed in the statistical series: the double counting survived in the training history. | 8c1b: the share kept on Fleet's lines (trigger at completion, migration backfill with the same rule), the manual job `fleet.planned-kit-publish` → `PlannedKitSharesStated` → Inventory; `PlannedQuantity` nullable (unknown, not 0); T001 records the shares. Before any training code. `HISTORICAL_DEMAND` cannot be split: a recorded limitation (ADR 0034 amendment 2). |
| F2 | 2 Dec, 8c2b | T001 fills every other module's copies directly ("as if the publish jobs had run"), but none of Forecasting's: after "Load demo data" or a demo refresh, `forecast.part_snapshot` (8c2a) and the lead-time copies (7k3c2) stayed empty until a real event arrived. | 8c2b: T001 fills `forecast.part_snapshot`, `warehouse_copy`, `route_copy`, `primary_supplier_copy` (with terms and the price in effect) and `lead_time_default_copy`, dated at the epoch; the demand weeks and keys are sent by `inventory.demand-publish` from their trigger marks. |
| F3 | 2 Dec, 8d | bUnit waits time out after bUnit's default 1 s: `StockPagesTests.A_search_reloads_from_the_first_page_with_the_text` failed once in a full local run, and one slow run (47 s against 3–10 s) failed five different tests. A loaded machine or CI runner renders slower than the default allows; the search test also waited on the wall clock for MudBlazor's debounce. | 8d: `ClientTestContext` sets bUnit's `DefaultWaitTimeout` to 5 s (a wait still returns as soon as it holds); the search test advances a `FakeTimeProvider` past the debounce; `UserPagesTests` waits once for the whole rendered state. Then 8 full runs in a row green, three of them slow (52 s to 81 s). |
| F4 | 2 Dec, the ML rubric review (section 15) | ADR 0034 decision 4 promoted the ML model per class by its score on origins 7–8, the same origins the thesis reports as the held-out test: choosing on the test set leaks it into the result. | Promotion, method selection, hyperparameter search and ablations all run on the validation origins 1–6; origins 7–8 are only reported (4.2, ADR 0034 amendment 3), approved by the owner on 2 December. |
| F5 | 3 Dec, 8g1a1 | Changing the safety and maximum stock was checked only by the API (`Inventory.Stock.EditLevels`): `app_write` could update `inventory.warehouse_part`'s levels directly, an API guard without its database twin. | 8g1a1: `trg_warehouse_part_levels` (`inventory/0043`) requires the permission for any change of the levels or of the new "set by planner" mark and stamps the mark from the session; T03 assertions for the refusal, the stamp, a forged mark and the revert. |
| F6 | 3 Dec, owner's local run | `UserAdministrationTests.The_form_offers_roles_brands_and_active_hubs` failed with 8 hubs instead of 7 when it ran after `WarehouseRouteTests`: since 8c2b the route publication sends the origin hub with its routes, so the test hub reached Identity's, Fleet's and Procurement's copies, and the test's cleanup removed it only from Inventory and Forecasting. Order-dependent, so CI passed. | `WarehouseRouteTests` removes its hubs from every copy and their unsent events, as `WarehouseCopyTests` does; the form test compares the offered hubs with Inventory's active hubs instead of the literal 7, so a leaked copy still fails it. The class is guarded since 8g1b3: after the shared database's tests, `CopyLeakGuard` fails the run on any copy row or undelivered catalogue event whose source is gone (15.19 item 2). Its first CI run found four more leaks of the same class: `PurchaseOrderApiTests` left its deleted parts in Fleet's part copy (41 rows) and Forecasting's primary-supplier copy (5), and its lagging hub and `WarehouseCatalogTests`' hub in Forecasting's and Procurement's warehouse copies (2 each); both cleanups now call `CopyLeakGuard.RemoveCopiesAsync`, which removes the copies of the deleted ids from every copy found in the catalogue. The guard's message then named the rest: fixtures that write a copy row for a record that exists nowhere else (`FleetSeed`'s kit part, now also a catalogue part; an inactive part and an archived hub, now removed in their tests' cleanups), the made-up parts of `PartSupplierTests` and `ProcurementCsvTests` in Forecasting's supplier copy, and `WarehouseCopyTests`' hub in Forecasting's warehouse copy. |
| F7 | 4 Dec, main's run after #378 | `DemoRefreshTests.A_refresh_rebuilds_the_demo_exactly_as_psql_loads_it_and_restores_it_after_a_demo` failed with 23 tables "content differs": the run started at 23:59:21 UTC and compared T001 loaded by psql with T001 loaded by the refresh at 00:00:28, and T001 dates everything from `current_date`, so the two loads were of different days. A date-boundary flake, possible on any run across midnight. | The test's database runs on the date check's faketime image (built by Testcontainers from `tools/docker/postgres-faketime`) with its clock started at noon of the run's day, so both loads always see the same day; the comparison itself is unchanged. |
| F8 | 4 Dec, #381's CI run | `MachineCatalogTests.An_inactive_machine_takes_readings_and_stays_on_the_due_list_flagged` looked for its new machine in the first 100 rows of a shared hub's due list (`pageSize=100`); other tests keep adding machines to the shared hubs, so it could land on page 2: order-dependent, like F6. With F7 it kept main red; both fixes go in one PR (#381), because neither could pass alone. | The test reads every page (`DueRowsAsync`) and checks the machine's rows as before. The audit of other unfiltered first-page reads is #384. |
| F9 | 4 Dec, CI speed A's second verification run (#388) | Nine tests in one collection failed with `uq_employee_code`: the fixture and `SuperadministratorTests` gave each new employee "the highest code plus one", but codes follow `^E[0-9]{4,6}$` (they end at E999999) and other tests add random high codes (`EmployeeCopyTests` E9xxxxx, `UserAdministrationTests` E1xxxxx-E9xxxxx), so the next code overflowed and `lpad` truncated it into a code in use, after which every insert collided. In one shared database the counter happened to stay clear; with four copies the classes sharing a database, and their order, decide. | Both take a random free code from E100000-E899999 in one transaction and retry only on that code's collision (`IdentityDatabaseFixture.InsertEmployeeAsync`). The verification runs started again from zero. |
| F10 | 4 Dec, designing 8g2b (#395) | The single host gave every module one connection, the API login `smartspare_api` (`app_write` only), and its Quartz jobs used it too; storing model versions, benchmark rows and search results is granted to `app_ml` only, so in the AppHost the weekly `forecasting.train` and an on-demand `forecasting.tune` failed with "permission denied" once their computation was done. The services topology was not affected (`smartspare_forecasting` holds `app_ml`), and the training tests run as the owner, so no test saw it. The bootstrap and ARCHITECTURE_DECISIONS section 5 already said the single host's jobs connect as `smartspare_jobs`. | `JobRunner` marks the job's scope (`JobScope`) before it resolves the job; inside it the module contexts use `ConnectionStrings:smartspare-jobs` where configured. The AppHost sets it for the single host; API requests keep `app_write` only; the service images keep their own logins. `JobLoginTests` runs the real `forecasting.train` through `JobRunner` in the host and pins the two logins' privileges. |
| F11 | 4 Dec, verifying the go-live weeks before 8l1 (15.25) | **(1) fixed in 8g2q1 (#409); (2) and the clean-weeks check built in 8g2q2.** (1) The demand class looked ahead: `ModelTrainer` classifies each series once over all 104 weeks, test weeks 88–103 included, and the class is a model feature at every origin, the gate's and the tables' grouping and the class-best fallback. On E1, 87 of 7,219 series change class without weeks 102–103, 513 without the test weeks, 1,125 on the weeks before origin 1. (2) Weeks 102–103 (2026-11-16, 2026-11-23) are the demo's live sales after go-live: no seasonal weight, capped by stock, so censored sales from a different generator; they lie only in test origin 8's horizon. (3) Also stated: the validation targets reach week 95, so test weeks 88–95 were validation targets of origins 5–6 (by design, 4.2). The guard trigger's message "only through forecast.promote_model()" is stale since `promote_policy` activates too (#408). | Owner, 4 Dec (15.25, 15.26): (1) 8g2q1 computes the class at each origin from the weeks before it (R1-R3, amendment 7); the recorded E1 results are re-recorded in that PR (data and model hashes unchanged; no class passes the gate before or after; the mean is best on validation in 2 of 4 classes after it, 3 before; H2a frozen at -0.139 intermittent, +0.010 lumpy); (2) 8g2q2 excludes weeks 102–103 from scoring for every method at every origin (origin 8 on its first 10 weeks); 8l1 reports H1/H2 with and without, the exclusion primary; both in ADR 0034 amendment 7 before the test origins are scored. E1 unchanged. Generator fix #406 (v0.11.0). |
| F12 | 4 Dec, 8g2q2's learning-curve evidence (15.27 item 2) | **A numerical defect, fixed in 8g2q3 (15.28).** Evidence (`tree-stop.md`, E1 origin 6): at round 132 one row's score is −901.8, so exp((1 − p)·s) = exp(748) overflows, its label is 0 and its gradient 0 · ∞ = NaN; the root gain is NaN and FastTree grows no tree, and every later round sees the same scores (ML.NET: "19 of the boosting iterations failed to grow a tree"). Not convergence: without that row the best root split at round 132 still gains 39.7. Cause: FastTreeTweedie sets a zero-only leaf to log(0) = −∞, clamped to −MaximumTreeOutput (ML.NET's default 100), so such rows fell by 100 a round (−702, −802, −902 at rounds 125–132). Origins 1–4 trained 86, 103, 119 and 115 trees; origins 5, 7, 8 and the final model 150. Before the F11 fix the curve kept improving to 600 trees, consistent with the leaked class feature giving the model extra signal to fit. First recorded: On E1 after the F11 fix, origin 6's FastTree model trains exactly 25, 50 and 100 trees when asked, but **131 trees for every setting from 150 to 600**; the 131st tree has 24 leaves and a positive summed split gain (1,907), and no `EarlyStoppingRule` is set. So `NumberOfTrees` reaches the trainer, and the boosting ends by itself before the setting; the chosen set (150 trees) trains 131 at origin 6. Before the F11 fix the curve kept improving to 600 trees. Neither case of 15.27 item 2 fits (the count follows the setting up to 100 and stops at 131), so the work stopped for the owner before 8g2c. | `MaximumTreeOutput` = 1 (`FastTreeModel`): a score moves at most one unit a tree, so trees × 1 × max(abs(1 − p), abs(2 − p)) stays below exp's overflow (709.8) for every set of the search (at most 540), and training refuses a set that could overflow; a unit test reproduces the stop with ML.NET's default and passes with the fix. The E1 results, the curve and the search are re-recorded in 8g2q3. |

---
| F13 | 5 Dec, phase 1 of the first deployment | Azure refused the pipeline's sign-in (AADSTS700213): the federated credential named the subject `repo:sgorgun/SmartSpare:environment:production`, but this repository's OIDC tokens use GitHub's immutable format `repo:<owner>@<owner id>/<repo>@<repo id>:…`. | #417: `tools/azure-bootstrap.sh` reads the repository's subject prefix (`actions/oidc/customization/sub`) and writes the credential for whichever format it uses. |
| F14 | 5 Dec, the owner's bootstrap runs | Two input defects in the owner's scripts: a missing GitHub variable's 404 JSON was offered as the prompt default (gh writes the error body to stdout), and arrow keys typed into a plain `read` stored their escape sequences in `BUDGET_EMAIL`, which the checklist's loose e-mail check accepted. az on Windows also ends its output lines with CR. | #417, #418: only a successful call's output counts; visible prompts use `read -e`; any value with a control character is refused and asked again; a strict e-mail pattern; the same rule and shape checks for every value in `tools/azure-secrets.sh`; CR stripped from az output. |
| F15 | 5 Dec, phase 1 | Azure's preflight refused the environment's `appLogsConfiguration.destination: 'none'`. | #418: the setting is omitted (no destination); telemetry goes to Grafana Cloud as before. |
| F16 | 5 Dec, the owner's secrets step | Git Bash's az and openssl are native Windows programs: `az role assignment create --assignee … --assignee-principal-type` is a usage error (the type needs `--assignee-object-id`), and openssl could not open a POSIX temp path once `MSYS_NO_PATHCONV=1` was set, failing silently with its stderr discarded. | #419: the README's command uses `--assignee-object-id`. #420: every openssl call reads stdin and writes stdout, errors are shown, a self-test runs first; works with the variable set or unset. |
| F17 | 5 Dec, the first training and forecast run in Azure | **A job never delivered its events.** A `--job` run in a service image never starts the host, so the outbox dispatcher (a hosted service) never ran: `inventory.demand-publish`'s demand weeks waited in Inventory's outbox until the inventory app woke (an outbox row does not wake an app at zero), and the first `forecasting.train` found no demand; the forecast run's planning-snapshot request never left, and the run timed out after 10 minutes. The single host and every test run the dispatcher, so no test saw it. | #422: job mode runs the dispatcher for the job's whole duration and drains the rest before exiting (`OutboxDispatcher.DrainAsync`, `OutboxDrainTests`). The forecast run then succeeded in 63 s without a warm-up. |
| F18 | 5 Dec, deploying #422 | `deploy-<service>.yml` updated only the app; the service's cron and manual jobs kept the image of the last phase-2 deployment, so a fix in a service image did not reach its jobs. | #427 (#423): `tools/update-jobs.sh` moves every job that runs the service's image to the new tag after the new revision; `deploy-migrations.yml` does the same for the migrations and demo-refresh jobs. |
| F19 | 5 Dec, the seven first service deploys | Deploy fleet and Deploy inventory failed their smoke test with HTTP 429: seven deploys called `/warmup` (two calls a minute in total) in the same minute. The revisions were fine. The old step also could not catch a broken service, because `/warmup` answers 200 and lists each service's readiness in its body. | #421: `tools/smoke-test.sh` waits for the revision, retries through cold starts and 429 within 10 minutes, and requires the app's own 200 and a Healthy revision. Both reruns green. |
| F20 | 6 Dec, the fault-tolerance rerun | **The first sign-in after an idle period could fail with 503.** With every app at zero, the gateway's credential check waited for Identity's cold start, and the standard resilience handler of ServiceDefaults gave up after 10 s per attempt and 30 s in total; earlier cold sign-ins took 21–30 s, right at the limit. | #437: `ColdStartTolerance` allows every app-to-app call 60 s per attempt and 90 s in total (one service starts in about 21 s, several together in up to 45 s); `ColdStartToleranceTests`. |
| F21 | 6 Dec, the fault-tolerance rerun | **A forecast run interrupted by a rolling update stayed Running.** A new Forecasting revision (a redeploy, a restart, a configuration change) stopped the replica mid-run; the new replica's start-up pass skipped the run because the old worker's two-minute lease was still valid, and nothing passed again until a new request or Monday's cron job; a second request meanwhile returned the stuck run. | #438: `ForecastRunTrigger` passes once more when such a lease has run out; `RunTriggerTests`. The broker scenario then passed: Running during the outage, Succeeded 61 s after it. |
| F22 | 6 Dec, the owner's workflow review (15.36 f) | **A pull request's branch could reach production's credentials.** `infra.yml` ran its Azure what-if on every infrastructure PR in the `production` environment, with the OIDC login and `POSTGRES_ADMIN_PASSWORD`, and the environment accepted any branch, so any branch's workflow could obtain the Azure token. | The what-if runs only by hand from `main`; the environment accepts only `main` (deployment branch policy, set by the owner); `tools/check_docs.py` fails on a production job that runs for pull requests. |
| F23 | 6 Dec, the same check | `db-schedule.yml` had no concurrency group, so a manual start and the evening stop could overlap. | A `db-schedule` group with `cancel-in-progress: false`; the check requires it of every workflow that uses `production`. |
| F24 | 6 Dec, the owner's workflow review (15.36 g) | The README said a failed revision never serves, but that holds only for a revision that fails its startup or readiness probe: one that becomes ready and then fails the smoke test already has the traffic (single revision mode). | README corrected, with the rollback command; blue-green or an automatic rollback after v0.8.0 (#444). |
| F25 | 6 Dec, writing 8g2d | ML_CRITERIA still marked Min 6 (structured logs, runtime errors) "partly met" and Max 5 (inference before and after) "planned" after 8g2c had built both, and CHANGELOG had no entry for #443. | 8g2d: both rows "met" with their evidence, Min 5 "met" with "try a series", and the 8g2c entry added to CHANGELOG `[Unreleased]`. |
| F26 | 7 Dec, the deployments after #446 | **Four service deployments failed at their migration step.** #446 carried an Identity migration; the Inventory, Fleet, Procurement and Reporting deployments started their `--module` runs in parallel with Identity's and were refused because an earlier module still had a pending migration (ADR 0020 decision 3). Nothing ran out of order, and production kept the previous revisions (an older service ignores permission bits it does not know). | The four runs re-run once Identity's had applied it. The runner now waits up to 10 minutes for earlier modules' migrations, checking every 15 s, then refuses as before (ADR 0020 amendment 2; `MigrationScopeTests`). |
| F27 | 7 Dec, building 8k2 | **The single host had no `--job` mode**, although FORECASTING_JOBS.md ("Running a job again") documented `dotnet run --project src/Bootstrapper/SmartSpare.Host -- --job forecasting.train`; only the service images (`ServiceHost`) had it. **Fixed in 8k2:** `HostJobMode` runs one job (or `--demo-pipeline`) with the outbox dispatcher running and drained before exit, so a job's events are delivered in process. |
| F28 | 7 Dec, the ML_CRITERIA pass of the overnight run | **ML_CRITERIA's Max 8 still listed the model comparison screen as "planned 8j"** after 8j (#450) built it (the model screen with the importance chart, the series chart): the rule of 7 December (every PR that changes a criterion's status updates ML_CRITERIA) was missed in #450. **Fixed in 8m (#453):** the row names what the screens show and what 8l1 still owes. |
| F29 | 7 Dec, the Azure demo refresh (15.40) | **A cold forecast run cannot complete: Fleet and Forecasting never wake.** Not the cause of the first failure (that was F31), but proven separately after the F31 fix: a job process starts only the outbox dispatcher, never the RabbitMQ consumers, so the planning snapshot's answers are applied only by the Forecasting app, and Fleet must answer it; of the three only Inventory wakes on its queues. Evidence: with all seven apps at zero (`run-job.yml` `require_idle`, run 47816573248) the run took 11 min 30 s, the snapshot's 10-minute timeout, and Fleet and Forecasting were still at zero afterwards; warm, the same job took 1 min 38 s (run 47819238063). The same gap failed `forecasting-train` in about a minute after a refresh (run 47812930344: the demand weeks waited in Forecasting's queue), and it succeeded once a warm-up let Forecasting consume them (run 47814656972). The job reported success when its run ended failed (the 8m alert covered it); since 15.41 item 4 it exits with code 1. The wake rule's queue regex also matched `<module>.dead-letter`, so a parked message could keep an app up. | Owner, 7 Dec (conditional, met by the evidence above): Fleet and Forecasting wake on their event queues like Inventory (`infra/modules/apps.bicep`, the same http-mode RabbitMQ scaler); the regex matches event queues only (`<module>.<Event>.v<N>`); the warm-up timing is unchanged. **Proven after deployment (#463, 7 Dec):** with all seven apps at zero (`require_idle`, run 47827702203) the forecast run took 2 min 40 s and afterwards Inventory, Fleet and Forecasting were up, woken by their queues; then `demo-decisions` succeeded (run 47828299273), completing the Azure demo refresh. |
| F30 | 7 Dec, the Azure demo refresh (15.40) | **`demo-decisions` failed once in Azure** (run 47784523613, 40 s) with no trace in Grafana Loki (F32), and T002 had been tested at 200 SKUs only (the host tests, E2E). | The full-size demo job runs the pipeline and T002 on today's date at 2,000 SKUs (`DECISIONS=1 tools/demo_dates.sh 2000`): green (3,647 accepted, 383 overridden, 262 rejected, 677 open), so T002 itself works at full size. T002 opens one connection from the configured migrator string (not the F31 pattern). The Azure job succeeded on its rerun (run 47790038539); the first failure's cause is unknown, and F32 makes the next one visible. |
| F31 | 7 Dec, the owner's reading of the forecast run's log in Grafana Loki | **The forecast run's heartbeat connected without a password.** `ForecastRunStore.RenewAsync` opened its own connection from `db.Database.GetConnectionString()`; Npgsql removes the password from an opened connection's string (Persist Security Info off), so the first renewal threw "No password has been provided but the backend requires one (in SASL/SCRAM-SHA-256-PLUS)" (08:47:29 UTC), surfaced when the run ended, and the job failed. A run shorter than one heartbeat (30 s) succeeded. No test renewed a lease: the host tests' `FakeTimeProvider` never advances, the real-clock demo run at 200 SKUs ends before its first heartbeat, and the CI backtest computes the run without the executor. | `ModuleConnectionString<TContext>` (BuildingBlocks) holds the configured string the context uses in that scope (the jobs login inside a job); the heartbeat takes it. Persist Security Info stays off. A search of `src/`, `tools/` and the MigrationRunner found no other string read back from a connection or a context. `ForecastRunHeartbeatTests` runs the real executor on the SCRAM migrator login with a fake clock past several heartbeats and the snapshot timeout: it fails on the old code (no renewal) and passes on the fix. |
| F32 | 7 Dec, F30 | **A MigrationRunner job's failure left no log in Grafana Cloud.** Only `migrate` logged its exception; `demo-decisions`, `refresh-demo-data` and `set-demo-passwords` let it escape to stderr, which Container Apps does not keep without Log Analytics. The service images' jobs already log through `JobRunner` (that is how F31 was found). | Every MigrationRunner command logs its start, its end, a refusal and a failure with its exception through `ILogger` (event ids 9001-9005), exported over OTLP with `service_name` = the job name (`OTEL_SERVICE_NAME`, set per job in `apps.bicep`). Azure runs after the deployment: `demo-decisions` 47819843064 (12:27 UTC) and 47828299273 (13:16 UTC); their records under `service_name` `demo-decisions` in Grafana Loki are checked by the owner. |
| F33 | 7 Dec, the final test's run (15.41) | **The backtest job does not fit its 45-minute limit on manual and scheduled runs.** These runs add the ablation (about 19 min) and the smoke check on demo data (about 13 min) to the E1 training. The final-test run 47865185043 was cancelled at 45 min in the smoke check: the E1 step, with the final test, had taken 32 min 14 s and passed, and the results had been uploaded. On `main`'s push run 47839387067 the E1 step alone took 30 min 44 s, so the weekly scheduled run would hit the same limit. | No test figure was lost, and there was no rerun (the owner's rule). Fixed (owner, 7 Dec, 15.42): the job's limit is 75 minutes on scheduled and manual runs and 45 on pull requests and pushes (#471). |
| F34 | 7 Dec, the deploys after #475 | **Every deploy stopped with "Permission denied".** `tools/wait-for-ci.sh` (and `tools/release-gate.sh` of #474) were committed without the executable bit: on Windows the mode lives only in the index, and unstaging to split the commits dropped it. Nothing was deployed (the wait step failed before the build), so production kept its revisions. | Both scripts are committed executable, and `tools/check.sh quick` (`tools/quick_checks.py`) fails when a workflow runs a `tools/*.sh` script directly that is not committed executable; the deploys run again with this fix's merge. |
| F35 | 7 Dec, the deploy after #478 | **A change merged just before another stayed undeployed.** Since #475 a deploy waits for its own commit's green CI run, but CI still cancelled a push run when the next commit reached `main`. #481 (docs only) landed four minutes after #478, so #478's run was cancelled, the gateway's deploy saw it and correctly deployed nothing, and #481 triggered no gateway deploy: the sign-in-page wake-up was not live. | Push runs are never cancelled: each commit on `main` has its own concurrency group, so its run always finishes and its deploys follow (pull requests still cancel their older runs). The gateway was redeployed by hand from `main` (`Deploy gateway`, workflow_dispatch). |
| F36 | 8 Dec, the owner's morning review | **Scheduled runs were delayed or never started, and nothing failed.** After 7 December 18:03 UTC no schedule-triggered run started; the 7 December nightly CI ran 9 hours late, and Always on did not run on 8 December. GitHub may delay or drop schedule events under load, most often at the top of the hour, and a run that never starts fails nothing. "Database schedule: skipped" is by design (`DB_SCHEDULE_ENABLED` is not set). | Crons moved off the hour and out of 00:00-08:00 UTC where the work allows; Always on, Warm-up and the maintenance runs repeated and idempotent (the first Always on success of a UTC day applies it); `schedule-watchdog.yml` fails when a scheduled run or a production cron job is late, started by other workflows so it does not depend on the schedule; fallbacks in [SCHEDULES.md](../operations/SCHEDULES.md) (#492). |
| F37 | 8 Dec, the release run for v0.8.0 | **The release's manual CI run timed out in the backtest job.** Manual run 48006938084 on `0ef8f14`: the search passed, but the backtest job hit its 75-minute limit (F33) in the smoke check, because E1's backtest took 42.5 minutes against 32 in the night's run (66 minutes in all). The limit left no margin for a slower runner, and the 20:41 nightly would hit it too. | Manual and scheduled runs get 110 minutes; a push keeps 75 and a pull request 45. The release run is repeated on the fixed commit. |

## 13. Schedule, cut order and exit criteria

### 13.1 Schedule

| Day | PRs | State of `main` at the end of the day |
|---|---|---|
| Tue 1 Dec | 8a | plan proposed; #218 measured |
| Wed 2 – Sun 6 Dec | 8b, 8c1, 8c1b, 8c2a, 8c2b, 8d, 8e, (8k inputs) | **expert-review fixes first**; inputs copied, US08, pure methods and metrics |
| Mon 7 Dec | 8f | the model trains and is evaluated against the baselines |
| Tue 8 Dec | 8g1a, 8g1b, 8g2 | real forecast runs with intervals and ROP; NFR02 at 2,000 |
| Wed 9 Dec | 8h, 8i | recommendations with explanation; decisions as events |
| Thu 10 Dec | 8j, 8k | screens, E2E, the demo story from the real pipeline |
| Fri 11 Dec | 8l, 8m, 8n | evaluation figures, observability, **release v0.8.0** |

**Does 11 December hold?**
- About 14.75 PR-days are spread over 2–11 December. Stage 7 delivered its 17-plus PR-days between the plan on 27 November and the release on 1 December, so at that pace the work takes about 4–5 days of the 10 available. The expert reviews (2–10 December) take priority, so the real margin is whatever they leave: about **two days** if they take up to half of each day from 2 to 6 December.
- The riskiest items are 8f (ML.NET training time in CI and reproducibility) and 8i (the event flows in both topologies).
- **Checkpoint: Tuesday 8 December, evening.** If 8f and 8g2 are not merged by then, the cut order applies from the next morning, and the owner is told the same day.

### 13.2 Cut order (each cut becomes an issue in v0.11.0 or `future`)

Item 3 below (the exceptional-demand screen) is done (8d). The assessment items of section 15 add three cut candidates, used only after items 1–7 and in this order: (8) MLflow (15.2) reduced to the database record (trials, metrics and the reproducibility record are kept; the REST logger becomes an issue); (9) the model screen (15.5) reduced to its tables, without charts; (10) the residual charts (15.6) kept in ML_REPORT.md only, not on the screen. **Never cut:** 15.1, 15.3, 15.9 and 15.10 (owner, 2 December 2026).

1. The "covered by an interchangeable part at the same hub" note on recommendations (STAGE_7_PLAN section 8): not in the PR list above. It is the first thing not to add.
2. The planning-policy **screen**. The table and default stay; the policy is edited through the API only.
3. The exceptional-demand **screen** (#104). The API and the exclusion stay.
4. E2E scenario D at phone width. The keeper's step runs at tablet width.
5. The purchase **event** flow. Accepting a purchase recommendation records the decision and links to a prefilled purchase-order draft that the planner creates; `PurchaseRequested` becomes an issue. Transfers stay events.
6. The 20,000-SKU `workflow_dispatch` automation. One manual measurement is recorded instead.
7. The KPI-01 fill-rate check and the CSV of the evaluation (the tables stay readable through the endpoint).

**Never cut:**
- the model, the backtest and the explanation core: 8e, 8f, the stored evaluation, the run with intervals, ROP and safety stock, the engine with the four drivers and the explain endpoint and card;
- the inputs as copies (8c), the brand-scoped decision with its DB twin, and the transfer event flow (#14);
- NFR02 measured at 2,000;
- the demo story from the real pipeline (the thesis needs it), and the docs and traceability.

### 13.3 Exit criteria for v0.8.0

1. #218 measured and decided (section 1); the mixed-case test green.
2. Forecasting reads only its own schema. Every input arrives as an event-fed copy or in the planning snapshot. X15–X17 and X21 are done, the transitional objects are removed, and the architecture tests and the broker budget (≤ 45) are green.
3. The rolling-origin backtest runs every baseline and the ML model on the demo. Results are stored per class × method and per series with RMSSE, MASE and bias. The selection is scored on held-out origins, and promotion goes through `promote_model` per class (KPI-02 reported, whatever the result). The maintenance projection is backtested on the same origins with and without the attach rate, and both figures are stored (14.3).
4. Each run produces per hub × part a 12-week weekly forecast with an 80 % interval, method and class, plus safety stock and ROP from the service level and the lead time (primary or default).
5. NFR02: the 2,000-SKU run measured in CI within budget; the 20,000-SKU run measured and recorded against 60 s.
6. Every recommendation shows (a)–(d), its inputs, model, method and route or supplier terms, in the API and on the card (NFR08: the DB CHECK and the bUnit assertion). Transfers respect donor surplus, ≤ 24 h and the lowest cost; purchases respect MOQ and pack.
7. Deciding is brand-scoped in the API and in the database. UC01 runs as events in both topologies, with compensation on `TransferRejected`. #14's acceptance list is done.
8. US08: candidates, flag and unflag through the API and the screen; a flag reaches the training data.
9. The demo story is visible from the real pipeline and date-proof on every checked date. The demo refresh and "Load demo data" produce forecasts and recommendations.
10. Screens with layout checks at three widths; E2E scenario D green.
11. API documentation, OpenAPI examples, smoke samples, DB twins with T03 assertions, schema diff, SQL suite and coverage (gate 74, figure ≥ 76 % reported in two lines) are green; TRACEABILITY rows are updated.
12. FORECASTING.md with the evaluation figures and timings from CI; ADR 0034; CHANGELOG with the breaking changes; release v0.8.0 published.
13. **Documentation** (section 15.13), with evidence per document: README (the "Forecasting (ML)" section, "For reviewers" and the quality lines at stage 8, install and launch verified from a clean clone), `docs/ml/ML_REPORT.md`, API_DOCUMENTATION.md and OpenAPI for every new endpoint, ARCHITECTURE_DECISIONS, MODULE_MAPPING and the event-flow diagrams, DATA_DICTIONARY, ERD and DDL regenerated, FRONTEND.md, REQUIREMENTS.md and TRACEABILITY.md (US07–US10, NFR02, NFR08 and the ML rubric; the drift test green), the forecasting jobs and MLflow in docs/operations, CHANGELOG 0.8.0.

### 13.3a Exit criteria with evidence (8n, 8 December 2026)

| # | Met | Evidence |
|---|---|---|
| 1 | yes | #218 measured: `catalog.v_part_demand_key` takes 4–6 ms at 2,000 SKUs and 65–80 ms at 20,000, so no materialized view (F0). The mixed-case test `PartAnalogueTests.The_mixed_case_resolves_to_the_end_of_the_chain_then_pools_by_its_group_and_counts_demand_once` is green. |
| 2 | yes | Forecasting reads only `forecast`: event-fed copies (demand weeks, demand keys, parts, warehouses, routes, supplier terms) and the planning snapshot per run (ADR 0034; MODULE_MAPPING X15–X17 and X21 done). The architecture tests and the broker budget are green on every CI run. |
| 3 | yes | `ModelTrainer`: the eight baselines and the model on every origin, results per class × method and per series (RMSSE, MASE, bias), the choice on validation scored on held-out origins. Promotion goes through `promote_policy` on the served policy (ADR 0034 amendment 6; `promote_model` is recorded for information); KPI-02 is reported. The maintenance projection is backtested with and without the attach rate (`forecast.maintenance_backtest`). |
| 4 | yes | `ForecastComputation`: per hub × part a 12-week forecast with its 80 % interval, method and class, plus safety stock and reorder point (`StockPolicy`, `PlanningMathTests`). |
| 5 | **partly** | 2,000 SKUs: every CI backtest times the run per phase (about 2.5 s on E1, budget 6 s, asserted at 15 s; `FullBacktestTests`). **20,000 SKUs: not measured.** Cut from v0.8.0, confirmed by the owner on 8 December (15.44): v0.9.0, #488, as a 4-hour measurement. |
| 6 | yes | (a)–(d), the inputs, model, method and route or supplier terms in the API and on the card (NFR08: `ck_recommendation_net_position`, `ForecastingPagesTests.Every_recommendation_card_shows_all_four_drivers_with_their_numbers`). Transfers respect surplus, at most 24 h and the lowest cost; purchases respect MOQ and pack (`RecommendationEngineTests`). |
| 7 | yes | Decisions are brand-scoped in the API and in `forecast.record_recommendation_decision` (T03). UC01 runs as events in both topologies, with compensation on `TransferRejected` (8i). #14 is closed. |
| 8 | yes | US08: candidates, flag and unflag through the API and the screen (#104, PR 8d). A flag leaves the line out of Forecasting's copy. |
| 9 | yes | The demo story comes from the real pipeline (8k): T001 holds no ML output, and "Load demo data", the refresh and the Azure jobs run the pipeline and T002 (ADR 0032 amendment 1). Date-proof on every checked date; the full-size job runs the pipeline and T002 at 2,000 SKUs (F30). |
| 10 | yes | The forecasting screens have layout checks at 390, 820 and 1280 px. E2E scenario D (`ForecastingScenarioTest`) is green. |
| 11 | yes | API_DOCUMENTATION rows, OpenAPI examples and smoke samples for every new endpoint; DB twins with T03 assertions; the schema diff and the SQL suite (398 assertions) green. Unit coverage of business logic 77.1 % (gate 74 %), reported in two lines in every PR. TRACEABILITY rows updated (US07, US10, US13, US15 built; NFR02 partial). |
| 12 | **partly** | The evaluation figures and timings from CI are in ML_REPORT and FORECASTING_JOBS (FORECASTING.md is not a separate document, 15.14a item 2). ADR 0034 has amendments 1–10. The CHANGELOG lists the breaking changes. Release v0.8.0 published (15.44) after `tools/release-gate.sh` passed on the release commit. |
| 13 | yes | Documentation, per document:<br>- README: "Forecasting (ML)", "For reviewers" with the state since the release, the quality lines. Install and launch: CI's clean checkout builds the solution, and the E2E job launches the real host and signs in.<br>- ML_REPORT 1–10, ML_SUMMARY and ML_CRITERIA (every criterion met except where stage 11 is named).<br>- API_DOCUMENTATION and OpenAPI; ARCHITECTURE_DECISIONS §9 and §13; MODULE_MAPPING and MODULE_INTEGRATION (8i).<br>- DATA_DICTIONARY, the ERDs and the DDL regenerated (8n, 166 relations, 202 routines); FRONTEND (8j and the ethical-use note).<br>- REQUIREMENTS and TRACEABILITY (summary: 27 built, 22 partial, 0 planned of 52 BA requirements); FORECASTING_JOBS and MLflow in docs/operations; ADR 0032 amendment 1.<br>- The CHANGELOG `[Unreleased]` holds stage 8, to become 0.8.0 at the tag. |

---

## 14. Questions for the product owner

| # | Question | Proposal |
|---|---|---|
| Q1 | How does Forecasting get its inputs without synchronous reads? MODULE_MAPPING X15 and X21 planned Contracts queries before ADR 0029 amendment 2. | **Event-fed copies plus a planning snapshot per run** (section 2), recorded in ADR 0034. The alternative, an ADR 0029 amendment allowing the training and run jobs to read Inventory and Reporting through Contracts queries, is less work (about −1 PR-day). But it makes the weekly run depend on two other services being awake, and it reverses a rule from four days ago. |
| Q2 | Model choice: the BA promotes per demand class; the owner asks for per part by backtest. | **Both, at two levels:** the ML model is promoted per class by the KPI-02 gate; each series then uses whichever method (baselines, plus ML where promoted) won its own backtest on origins 1–6, scored on origins 7–8. SSA is dropped (no MKL); naive, seasonal naive and TSB are added; the gate compares against the BA's five. |
| Q3 | Maintenance demand: a feature or an additive component? | **Additive and deterministic** (section 2.3). The base is trained on non-service demand, and ERP history counts as sales. A feature would be zero in almost all training rows, because no due list exists before go-live. |
| Q4 | Safety stock: the computed z·σ·√(L+R) or the hub's configured `safety_stock_qty`? | **Computed in recommendations.** The configured value stays Inventory's donor rule and validation. Publishing the computed value to Inventory is a `future` issue. |
| Q5 | T001 loses its synthetic ML outputs (model versions, benchmarks, forecasts, recommendations, decisions). | **Yes:** the demo gets them from the real pipeline after loading, and the decisions through the real decision function. The demo then shows only what the system computes. |
| Q6 | NFR02 scope and hardware. | The run (inference to recommendations) is ≤ 60 s at 20,000; training is separate. 2,000 is measured in CI and 20,000 by a manual CI job now; it is measured again on Azure Container Apps in stage 10 in place of the BA's B2s. |
| Q7 | Purchase answer as one event `PurchaseRequestAnswered` instead of two, to stay within the broker budget (42 of 45). | **Yes;** MODULE_MAPPING 3.4 is updated in 8b. |

### 14.1 Plan approval (product owner, 1 December 2026)

Q1–Q7 are **approved as proposed**; 8a (#330) is merged and 8b starts. Recorded in [ADR 0034](../adr/0034-forecasting-pipeline.md) and the [ADR 0008](../adr/0008-mlnet-demand-forecasting.md) amendment (8b). On approval:
- one issue per PR in milestone v0.8.0: 8b #331, 8c1 #332, 8c2 #333, 8d #104, 8e #334, 8f #305, 8g1 #335, 8g2 #336, 8h #306, 8i #14, 8j #337, 8k #338, 8l #339, 8m #340, 8n #341;
- `future`: re-measuring the demand key at 100,000 parts or 5,000 links (#342), publishing the computed safety stock to Inventory (#343);
- the stage 8 cron jobs and the NFR02 measurement in Azure are noted on #85.

### 14.2 Before 8c1 (product owner, 2 December 2026)

1. **The double-counting rule** (amends ADR 0034 decision 2; built in 8c1, #332). Planned maintenance kits are left out of the statistical series; repairs and parts added beyond the kit stay in it. The approved Q3 had left out every service issue, which also dropped repair demand, a stochastic part of the demand.
   - Fleet sends, on every completed line, `PlannedQuantity`: the part of the line the plan's kit prescribes (at most the kit's quantity of that part; 0 for a repair order and for an added part; issued quantities count as planned first). The rule is the pure `PlannedKitShare`.
   - Inventory records it (`inventory.service_line_plan`) before it issues the kit, and splits each week's demand into `sale_qty`, `repair_qty` and `planned_kit_qty`. The base series is sale + repair.
   - Tests: `PlannedKitShareTests` (Fleet), the T02 assertions of 8c1 (a planned order with 2 kit filters and an added belt, a repair order with 1 filter) and `CompletionApiTests.Planned_kits_stay_out_of_the_forecasting_series_while_repairs_and_added_parts_count` end to end into Forecasting's copy.
2. **Q4 amended: the planner's manual stock level wins** (amends ADR 0034 decision 8; built in 8g1, #335, used in 8h, #306). Inventory's `safety_stock_qty` is NOT NULL and filled on every row, so a manual level needs a marker:
   - an explicit "set by planner" marker (who, when) on `inventory.warehouse_part`, set whenever a planner saves the level; marked → the manual safety stock wins, unmarked → the computed z · σ · √(L + R);
   - a "Revert to computed" action clears the marker: the same permission as saving the level, audited, in the API and the database;
   - the marker travels in Forecasting's event-fed copy of the levels: `StockPositionsCaptured` of the planning snapshot (no new subscription);
   - the explanation states which level was used, and by whom and when for a manual one;
   - T001 marks only a few showcase rows, so both cases show in the demo (8k);
   - `max_stock_qty` caps the order-up-to level whenever it is set.

   Publishing the computed value back to Inventory stays `future` (#343).

### 14.3 Before 8c2 (product owner, 2 December 2026)

1. **Backfill the planned-kit share** (8c1b, #346; finding F1 in 12.1; ADR 0034 amendment 2). "Older messages without the field read as 0" put every past planned kit into the statistical series, the T001 demo history included.
   - A migration sets the share for already completed orders from the maintenance plan each was drafted from, with the same rule as the live path (`fleet.planned_kit_share` = `PlannedKitShare`); Fleet now keeps it on the line, and a trigger sets it at every completion. The manual job `fleet.planned-kit-publish` sends it to Inventory (`PlannedKitSharesStated`, one more subscription: 43 of 45 planned), which records it and republishes the affected weeks. It runs once after the first deployment (#85).
   - SQL tests: the rule's cases, the live trigger and the backfill (T02), the owner-only backfill and no app write to the share (T03).
   - T001 records the share of each demo completion before its kit is issued.
   - `HISTORICAL_DEMAND` (the legacy ERP) cannot be split and stays in the statistical series: the limitation is recorded in ADR 0034 amendment 2.
   - Lands before any training code (8e/8f).
2. **Calibrate the maintenance projection with an attach rate** = completed planned orders / due events, per brand and machine type, falling back to the overall rate when data is thin; projection = due services × kit × attach rate (section 2.3).
   - It fits: it is in the projection PR, now **8g1b** (#347; 8g1 is split into 8g1a, the stock side, still #335, and 8g1b, the maintenance projection; +0.5 PR-day), so it needs no issue of its own beyond the PR issue.
   - The projection is backtested with and without the rate, and both figures are stored (`forecast.maintenance_backtest`) and reported in 8l for the thesis.
   - The demo needs a service history with kits for it to measure anything (section 8, item 8; built in 8k).

### 14.4 Broker budget (product owner, 2 December 2026)

1. **Where 45 comes from.** It is our own rule, enforced by `TopologyBoundaryTests.Subscriptions_stay_within_the_broker_queue_budget`, not a broker number. The broker's hard limit is the CloudAMQP Little Lemur plan's "Max 100 queues" (ADR 0017 §5). The rule was derived as 45 subscription queues + 45 retry queues held for the classic-queue fallback + 6 dead-letter queues = 96 ≤ 100. On 25 November the fallback proved unnecessary (docs/operations/BROKER.md), so the hard ceiling is about 94 subscriptions today, and 45 is kept as headroom. Connections (20) do not depend on subscriptions.
2. **One queue per consuming service** (queues ≈ services, not subscriptions) is assessed in #349: an ADR 0017 amendment, a subscriber that binds one module queue to every routing key it needs and dispatches by event type, inbox dedupe unchanged (message id, consumer name), and migrating existing queues, which is trivial before the first deployment (#85). It belongs to stage 11 unless the budget runs out first.
3. **A 46th subscription stops the work.** If a stage 8 PR would need one, the owner decides; events are not merged just to fit.
4. **8c2 is split** into 8c2a (demand keys and the part copy) and 8c2b (warehouse and route copies, supplier order terms). In 8c2a the key set is marked dirty by a trigger on `catalog.part_analogue` and published by the existing `inventory.demand-publish` (within 15 minutes), instead of evaluating Q1b in each write's handler: one path covers the API, the CSV import, T001 and any direct write, and no new job or cron entry is needed. Subscriptions after 8c2a: 32 of 45 (Forecasting `PartDemandKeysChanged` and `PartCatalogChanged`).
5. **8c2b as built:** routes are marked by a row trigger on `inventory.warehouse_route` and published with their origin warehouse by the existing `inventory.demand-publish` (no new job); `WarehouseSnapshot.Routes` is null when an event does not state them, so a warehouse rename never clears the copied routes. `procurement.lead-time-publish` runs daily (02:45) so a future price reaches the copy when it takes effect: one more cron entry for #85. A price that takes effect today, or a change of the primary, is published at once. Subscriptions after 8c2b: 33 of 45.

## 15. University ML assessment criteria (product owner, 2 December 2026)

The owner checked this plan against the university's assessment criteria for the ML part (the minimum for a 5, the maximum for a 10, the penalties) and listed ten gaps; the rubric itself (the owner's `ML_Requrements.pdf`) adds two more (15.11, 15.12). They are built in the PRs below, after this amendment is merged; 15.1, 15.3, 15.9 and 15.10 are never cut. ADR 0034 amendment 3 records the model decisions. **Approved by the owner on 2 December 2026**, including moving promotion to the validation origins (finding F4 in 12.1); built only after this amendment is merged.

| # | Criterion | How | PR | Effort |
|---|---|---|---|---:|
| 15.1 | Hyperparameter optimisation | Seeded **random search**, 24 trials, over trees (100–600), leaves (8–64), minimum examples per leaf (5–50), learning rate (0.02–0.2, log scale) and Tweedie power (1.1–1.9), scored by mean RMSSE on the **validation origins 1–6**. Trial 0 is ADR 0034's set. Every trial is stored (`forecast.hyperparameter_trial`); the chosen set is the lowest validation RMSSE, ties to fewer trees, and the report justifies it with the trial table and the gain over trial 0. Random search over AutoML: a fixed, reproducible budget that CI can run at 300 SKUs, no extra package, and every trial visible. | 8f2 | 0.5 |
| 15.2 | Experiment tracking | **MLflow** 3.x (3.18.0, see 15.22 D1) as a container in the AppHost. .NET has no official client, but MLflow's REST API is small and stable: `runs/create`, `runs/log-batch` (parameters, metrics with a step per origin and a key per class), `runs/set-tag` (model version, git commit, data hash), artefacts through the tracking server's proxied artefact endpoint. `IExperimentTracker` with an MLflow implementation and a no-op one where no URL is configured (production on Azure: the database record in 15.7 stays the source of truth, MLflow would cost a hosted service). Workable from .NET, so no substitute is proposed. | 8f3 | 0.5 |
| 15.3 | Explainability and ethics | ML.NET **Permutation Feature Importance** on the validation rows (seeded, 3 permutations, RMSE change per feature), stored (`forecast.feature_importance`) and drawn as a bar chart (report, model screen). **Bias and ethical-use note** in ML_REPORT.md and on the model screen: the data are synthetic (and Car Parts is one US retailer); brand and hub skew of the demo; seasonality learned from two years only; the forecast supports planners and never decides alone (decisions stay brand-scoped human acts); it must not be used to judge staff or customers, to set prices, or outside the parts and hubs it was trained on. | 8f2 (PFI), 8l1 (note) | 0.5 |
| 15.4 | Inference optimisation | Measured on the 2,000-SKU run: a `PredictionEngine` per series against one batched `Transform` over an `IDataView` of all rows, plus feature building with shared rolling windows. Before and after timings in ML_REPORT.md and FORECASTING_JOBS.md (FORECASTING.md is not a separate document, 15.14a item 2); the faster path is the one used. | 8g2 | 0.25 |
| 15.5 | Metrics in the app | A **model comparison** screen: per demand class and method, RMSSE, MASE and bias on validation and on test; the promotion decision per class; the chosen method per series (searchable); the PFI chart and the reproducibility record. | 8j | 0.5 |
| 15.6 | Visualisations | **Learning curve** of the FastTree model: validation RMSSE against the number of trees, computed from the trained ensemble's first k trees at k = 25, 50, … (no retraining). **Forecast vs actual** for the showcase series and **residuals** (histogram, residual against forecast). Drawn as SVG by a small report tool from the evaluation endpoint's CSV into `docs/ml/figures`; forecast vs actual also on the model screen. | 8l1 | 0.5 |
| 15.7 | Reproducibility | Each trained model records the **git commit** (stamped at build), the **data-snapshot hash** (SHA-256 over the ordered training rows and the demand-key revision) and the **seed**, on `ml_model_version`, in `GET /api/v1/forecasting/models/{id}` and on the model screen. Retraining with the same commit, hash and seed gives the same file hash (a test). | 8f2 | 0.25 |
| 15.8 | Structured logging and invalid input | Per training and run, one structured log record each for the inputs (series, rows, hubs, weeks, the copy revisions) and the outputs (forecasts, recommendations, timings). **Invalid input** (negative or missing quantities, a hub or part missing from the copies, an empty series, a key pointing to an unknown part) is logged with a code and the series is skipped and listed in `forecast.run_issue`; a **missing or corrupt model file** (hash mismatch) is logged, the affected classes fall back to their best baseline, and the run records it. Alerts in 8m. | 8g2 | 0.25 |
| 15.9 | `docs/ml/ML_REPORT.md` | Dataset description and source; preprocessing with **measured impact** (ablations on the validation origins: with and without exceptional-demand cleaning, with and without pooling by the demand key, with and without the planned-kit split); architecture and hyperparameters (15.1); metrics and comparison on validation and test; the bias note (15.3); usage guide (training, promotion, the screens and the API); future improvements. Figures from CI runs, not typed in. | 8l1 | 0.75 |
| 15.10 | Real data: Car Parts | The public **Car Parts** dataset (Godahewa et al., Monash Forecasting Archive, Zenodo, doi:10.5281/zenodo.4656022: 2,674 monthly series of a US car-parts retailer, about 51 months, many intermittent). A **download script** in the repository fetches and checks the archive; the data stay out of the repository unless the record's licence allows it (checked in 8l2 and stated in the report). The same pipeline runs **frequency-aware**: monthly, seasonal period 12, origins every 2 months over the last 26 months (8 origins, validation 1–6, test 7–8, horizon 12), calendar features by month instead of ISO week. The results sit next to the synthetic data's in ML_REPORT.md and the evaluation endpoint. The owner's earlier single-holdout analysis (`carparts_analysis.py`: class shares, six baselines) is the cross-check. ML_REPORT.md cites the dataset with its DOI and licence; the repository holds only the download script. | 8l2 | 1.0 |

| 15.11 | An interface that takes new input (rubric minimum 5) | `POST /api/v1/forecasting/predictions`: a weekly demand history (and optionally part category, hub and lead time) in, the 12-week forecast with its interval, method and class out, by the active model or the class's best baseline; the call logged as in 15.8. The model screen gets a "Try a series" form on it. Owner's conditions: **its own permission** (`Forecasting.Prediction.Try`, granted by default to planners and administrators); **limits** on the series (at most 260 weeks, at least 1 non-zero week) and on the request size (64 KB); **rate limiting** like the import endpoints; **validation errors in plain language**; API_DOCUMENTATION.md, OpenAPI examples and an `EndpointSmokeTests` sample. | 8g2 | 0.5 |
| 15.12 | Preprocessing justified by impact (rubric minimum 3) and a confusion matrix (maximum 8) | Each step stated with its measured effect on validation RMSSE: cleaning (exceptional demand, planned kits), the demand-key pooling, **scaling** (none for the trees, which are invariant to monotone scaling; the baselines and metrics work on the raw scale and RMSSE/MASE scale per series; stated and justified), **encoding** (category, brand, hub and class as one-hot against ML.NET's categorical handling, compared once), and **feature selection** (dropping the features PFI ranks last, measured). A **confusion matrix of demand occurrence** (week forecast ≥ 0.5 vs actual non-zero, on the test origins) for the intermittent classes, next to the regression metrics. | 8l1 | 0.5 |

**The rubric, item by item** (`ML_Requrements.pdf`, the owner's copy):

| Rubric | Where it is met |
|---|---|
| Min 1: a modern ML method in a framework | ML.NET FastTree (Tweedie), 3.2 |
| Min 2: dataset ≥ 1,000 records, train/validation/test split, source justified | 190,488 demand rows at 2,000 SKUs (section 1); the split of 4.2; Car Parts as real data (15.10); ML_REPORT.md |
| Min 3: cleaning, scaling, encoding, feature extraction or selection, with impact | 15.12, 15.9 |
| Min 4: hyperparameters explained, metrics, validation results, learning curves | 15.1, 4.3, 15.6 |
| Min 5: an interface that accepts new input | the web app and API; 15.11 |
| Min 6: structured logging of model input/output, runtime errors handled | 15.8 |
| Min 7: Git history, installation and launch instructions | the repository and README (existing); ML_REPORT.md usage guide |
| Min 8: report with dataset, architecture, preprocessing, usage | 15.9 |
| Max 1: deployed as a web service with predictions and metrics | the app (stage 10 on Azure); 15.5, 15.11 |
| Max 2: hyperparameter optimisation, several models compared, final choice justified | 15.1; the baselines and the ML model per class and series (4.2) |
| Max 3: MLflow or equivalent | 15.2 |
| Max 4: CI/CD with model and code versions in sync | GitHub Actions (existing); 15.7 |
| Max 5: inference optimisation measured before/after | 15.4 |
| Max 6: feature importance, bias and ethics note | 15.3 |
| Max 7: unit and integration tests, coverage ≥ 70 % with CI evidence | the coverage gate (74 %, figure in every PR), CI reports; ML_REPORT.md links them |
| Max 8: visualisations (feature importance, learning curves, confusion matrix) and a demo app | 15.3, 15.6, 15.12; the demo (8k) |
| Max 9: several approaches compared, differences analysed, future work | 15.9 |
| Penalties: no training or valid predictions, no metrics, missing docs, outdated frameworks, no bias/explainability, hardcoded outputs, poor structure, coverage < 70 % | the exit criteria of 13.3 and the items above; T001's synthetic ML outputs leave (Q5), so nothing shown is hardcoded |

The reproducibility record (15.7) and the trials (15.1) are written by the training job, so MLflow (15.2) only mirrors them: if MLflow is down, training still succeeds and logs the tracking failure.

**Effort and margin.**
- Added: **6.0 PR-days** (the twelve rows above), so the stage is about **22.5 PR-days**.
- Merged or in CI: 8a, 8b, 8c1, 8c1b, 8c2a, 8c2b, 8d, about **4.0 PR-days** in the first day and a half (1 December afternoon to 2 December).
- Remaining: about **18.5 PR-days**. At the pace so far (about 3 PR-days a working day, measured from the merge times) that is about 6 days: **done around 9 December, about 2 days of margin**.
- If expert-review fixes take half of each day until 10 December, the pace halves and the stage ends around **13–14 December, 2–3 days late**. Then the cut order of 13.2 applies from the 8 December checkpoint: items 1–7 save about 2.5 PR-days and the new items 8–10 about 0.75 more, which brings it back to about 11–12 December; if that is still late, the owner decides on the next cut (proposal: the Car Parts backtest keeps the six baselines and the ML model but drops the hyperparameter search on it). 15.1, 15.3, 15.9 and 15.10 are not cut.

**Issues.** 8f2 #354, 8f3 #355 and 8l2 #356 in v0.8.0; 8f1 (#305), 8g2 (#336: 15.4, 15.8, 15.11), 8j (#337: 15.5) and 8l1 (#339: 15.3 note, 15.6, 15.9, 15.12) get the items above as comments.

### 15.13 Documentation in every PR (product owner, 2 December 2026)

Documentation is part of every PR of the stage, not only 8l1 and 8n, and exit criterion 13 checks it. Each PR updates what it changes:
- **README:** a "Forecasting (ML)" section (what the model does, how to run training and the backtest locally, where the results and MLflow are, a link to ML_REPORT.md); the "For reviewers" and quality lines at stage 8; the install and launch instructions verified from a clean clone (rubric minimum 7).
- **docs/ml/ML_REPORT.md** as in 15.9, with the Car Parts citation (15.10).
- **API_DOCUMENTATION.md and OpenAPI** for every new endpoint in the same PR (standing rule).
- **ARCHITECTURE_DECISIONS, MODULE_MAPPING** and the event-flow diagrams (MODULE_INTEGRATION.md) for the pipeline, the copies and the new events.
- **DATA_DICTIONARY, ERD and DDL** regenerated for the new Forecasting tables.
- **FRONTEND.md:** the new screens and user flows (model comparison, recommendations with the explain view, "try a series").
- **REQUIREMENTS.md and TRACEABILITY.md:** US07–US10, NFR02, NFR08 and the ML rubric items traced to code and tests; the drift test stays green.
- **docs/operations:** the forecasting jobs (schedule, how to rerun, what happens on failure) and the MLflow container.
- **CHANGELOG** 0.8.0 with the breaking changes, and the exit evidence of 13.3 for v0.8.0.

### 15.14 If the schedule slips (product owner, 2 December 2026)

The order replaces the general rule of section 13.2 where they differ:
1. **Stage 10 (Azure) is never cut:** deployment as a web service is rubric maximum 1 and the pre-defence demo.
2. **The ML items that affect the grade come before stage 9.** If stage 8 cannot finish by 11 December, stage 9 gives first: the audit-ledger screen (#307) moves to stage 11; the forecast report is already in stage 8.
3. Only then the three cut candidates of section 15 (MLflow reduced to the database record, the model screen without charts, the residual charts in ML_REPORT.md only), then the cut list of 13.2.
4. The freeze on 15 December does not move. **Never cut:** 15.1, 15.3, 15.9, 15.10 and the documentation of 15.13.

The checkpoint on 8 December stays; the report there gives the actual margin.

### 15.14a As built: notes from 8f1b to 8g1b3

Recorded with the PRs they describe; they were numbered on from 15.14 before this heading was added (15.25), so older
references "15.14 item 6" to "item 15" mean items 1 to 10 here.

1. **8f1b as built** (2 December): the training reads the category of a part nowhere yet (`forecast.part_snapshot` has the brand, not the category), so the category feature is constant until 8f2 adds it to the part copy with the feature work of 15.1/15.3; `backtest_point` (the showcase series' points for the thesis charts) moves to 8l1, which draws them; training on demand (`POST …/models/train`) moves to 8g2, which builds the same on-demand trigger for runs. Model versions per class each keep a copy of the model file (a few hundred KB), which keeps promotion and retention per class simple.
2. **8f1c as built:** the models API and `Forecasting.Model.View`/`Forecasting.Model.Manage` (administrators and planners manage; brand managers and the sponsor read; Manage also covers training on demand when 8g2 adds it). The operations of the forecasting jobs are in `docs/operations/FORECASTING_JOBS.md` (15.13). FORECASTING.md is not a separate document: the method and the figures are in ML_REPORT.md (15.9), the operations in FORECASTING_JOBS.md, so nothing is written twice.
3. **8f2 split** (2 December): 8f2a builds the features and the combination of 15.15 and measures them by ablation; 8f2b the hyperparameter search, PFI, the learning curve and the reproducibility record (15.1, 15.3, 15.7), on the feature set the ablation keeps. The ablation is reported by the CI job (`ablation.csv`) and recorded in ML_REPORT.md, not stored: nothing reads it back. The combination is a candidate method per series; promotion still decides on the model alone, by the rule fixed before any result. Existing part copies get their category when `inventory.part-catalog-publish` runs once (#85 note).
4. **8f2b split** (2 December): 8f2b1 is the search and the learning curve, 8f2b2 importance and the reproducibility record. The search runs as its own CI job at 2,000 SKUs, not at 300 as 15.1 first said, so the chosen set is tuned on the data it serves; the trials run in parallel (each training single-threaded and seeded, so the scores do not depend on the parallelism). The search is not scheduled (`forecasting.tune` runs on demand); the training job uses `FastTreeSettings.Chosen`, set from the CI search and reported by it when the code no longer matches.
5. **8f2b2 as built** (3 December): permutation importance is computed by every training on the validation rows of origin 6, per demand class, and stored with each version; a categorical feature is shuffled as a whole. The git commit comes from the informational version the SDK stamps at build (null when an image is built without git history); the data hash covers the ordered series, the window and the demand-key revision. ML_REPORT.md also says why the raw-unit and scaled validation errors part on the learning curve, and that validation figures are optimistic by construction (owner, 3 December).
6. **8g1a split** (3 December): 8g1a1 is the "set by planner" marker and "Revert to computed" with their database twin (12.1 F5), 8g1a2 the snapshot request and Inventory's answer; same effort in all. The mark is stamped by the database (the session's account and time), so the API's values cannot forge it; the stock position screen says who set the levels and offers the revert. A revert keeps the stored levels: Inventory's donor rule (US10) still reads them until the next save, while Forecasting computes its own safety stock.
7. **8g1a2 as built** (3 December): the snapshot is its own record (`forecast.planning_snapshot`, status awaiting, complete or timed_out, with the hubs active in the warehouse copy at the request), and the events carry its id instead of a run id: 8g1b's backtest snapshots at the rolling origins belong to no forecast run, and 8g2's run refers to its snapshot and waits on it, so `run_status` needs no `awaiting_inputs`. The inputs are kept per snapshot (`forecast.snapshot_stock_input`, `forecast.snapshot_answer`, in place of `run_stock_input`). Inventory does not answer a backtest snapshot. The planner is carried by name as record history shows it ("Rasa K."), since Forecasting keeps no employee copy. The 10-minute timeout is decided by whoever waits (the run, or the on-demand job `forecasting.planning-snapshot`, which checks the path after a deployment, #85), so no scheduled job is added. Subscriptions after 8g1a2: 35 of 45.
8. **8g1b split and 8g1b1 as built** (3 December): 8g1b becomes the projection (8g1b1), its backtest (8g1b2) and the installed base with grouped importance and the final table (8g1b3); same effort in all. The projection runs as of the snapshot's moment (readings, orders and completions from before it), so 8g1b2's backtest snapshots need no other code. One visit serves both intervals: an overdue service is visited at the snapshot, and a visit within 50 h of the engine-hour threshold serves it too (the drafting horizon of US05), so a plan with both intervals is not counted twice (MAINTENANCE_PLANNING.md section 5). The due events of the attach rate are the thresholds crossed by the readings or the calendar intervals ended in the 52 weeks, whichever are more. An open order's unheld kit is the part of its kit lines the plan prescribes, less what is already held. Subscriptions after 8g1b1: 37 of 45.
9. **8g1b2 as built** (3 December): the job `forecasting.maintenance-backtest` (on demand) requests the 8 backtest snapshots at the weekly design's origins (as-of the origin's Monday) and scores each origin and hub, both variants, with the base's measures; a series is a part with a planned kit or a projection in the horizon, scaled by its planned kits before the origin (one without any is left out of the means). The results belong to a backtest run (`forecast.maintenance_backtest_run`), not to a model version as section 4.4 first said: the projection does not depend on the model. Rows are stored for every origin, hub and variant even with nothing scored, so both figures always exist.
10. **8g1b3 as built** (3 December): grouped importance shuffles five groups (calendar, category, peer demand, seasonal history, recent history) with one permutation each, computed by every training and listed in the CI summary (`importance-groups.csv`), not stored: nothing reads it back. The final configuration is `FastTreeSettings.Chosen` with `FeatureGroups.All`; its model versions are pinned with `POST /api/v1/forecasting/models/{id}/pin` on the database the thesis figures come from (the CI database is discarded after each run, so the CI summary records the configuration and the model hash; the pin on the deployed database is a step of #85). The copy-leak guard runs in the shared host database's teardown (`CopyLeakGuard`) and finds the copies in the catalogue: every `*_snapshot` or `*_copy` table keyed by a warehouse, part, brand or employee id, and every outbox's undelivered catalogue events.

11. **8g2c as built** (6 December): the inference path (15.4) is measured in the CI backtest job on E1 with the model forced
    on every series (a measurement only; the gate decides what a run serves, and on E1 no class serves the model), median of
    three runs after a warm-up: the history features (lags, rolling windows, rates, peers) are built once per series instead of
    once per horizon, identical row for row (a unit test compares every field; every recorded E1 figure reproduces), and one
    batched `Transform` is compared with a `PredictionEngine` called row by row; the job fails if the path the run uses is not
    the faster one. The run's input check (15.8) is pure Domain code (`RunInputCheck`), run on the run's side only, so the
    training data never change; it adds `MISSING_QUANTITY` to the codes of the handoff, so 15.8's "negative or missing
    quantities" have one code each. Neither can reach the copy today (its CHECK and NOT NULL refuse them): they guard the run
    against a future source, and 8g2d's "try a series" validates its input in plain language at the API. A series with a
    member part or a demand key's part missing from `forecast.part_snapshot` is skipped, which the run's integration test
    shows with a hub, a part and a key the copies do not know. A missing or corrupt model file (hash mismatch, or not a zip)
    sends each series the model would serve to its stored best baseline with that policy's σ and interval, one
    `MODEL_UNAVAILABLE` row per class; before 8g2c such a series silently took TSB. The structured records carry event ids
    (training 8001/8002, run 8101/8102) so Loki can select them; the alerts on them are 8m (#340).
12. **8g2d as built** (6 December, 15.36): `POST /api/v1/forecasting/predictions` with the pure `SeriesTrial` (Domain), which
    uses the run's own arithmetic: the served forecast (`ForecastMethods.Served`, moved from the run's computation into Domain
    so both share one rule) and `RunPlanner` for one part. A typed-in series is served by `RunServing.ForTypedSeries`. Where
    its class failed the gate, that is the class's most common best baseline, which is also what a run gives a series it has
    never seen (`Unseen`). Where the class passed, it is the class's most common choice. A run keeps the baseline for a series
    it has never seen even in a passed class, because it has no backtest of that series; the owner's decision covers the typed-in
    series only. The model scores every typed-in series, with the given hub and category, brand `UNKNOWN` (as training
    stores a part without one), no peer demand and the season position of its weeks. Its forecast and the TSB + model mean
    come back under `Comparison`; when the model file is unavailable, the series takes its class's baseline without a
    comparison (8204). The retention is applied by every forecast run (`purge_prediction_tries`, at least 90 days), not by
    Reporting's audit-purge job, which would reach into Forecasting's schema across the module boundary. The rate limit is a
    per-user fixed window like the imports', 10 calls a minute (the imports allow 5), since the form is interactive.
    `EndpointSmokeTests` calls GET endpoints only, so the POST is covered by `TrySeriesApiTests` instead. The test host does
    not enforce request size limits, so the 64 KB limit is checked on the endpoint's metadata.
13. **8h as built** (7 December): the engine is pure (`Domain/Recommendations/RecommendationEngine`, decimal arithmetic so
    the stored drivers and net satisfy `ck_recommendation_net_position` exactly) and runs inside the forecast run's write
    phase when the run has a planning snapshot (`RecommendationWriter`). Its inputs are Forecasting's own:
    - the run's `series_plan` gives (a)-(d);
    - the snapshot gives the stock available and in transit, and the planner's maximum;
    - the route copy gives the transfers, and the supplier copy the purchases.

    Choices the plan left open:
    - A donor gives whole units of its surplus (available minus its own a + b + c + d); a hub with stock and no plan has no
      requirement, so all its stock is surplus.
    - A shortage is ⌈−net⌉. The planner's maximum caps what a hub is sent (position plus quantity never above it).
    - A price counts only in EUR; otherwise the cost is unknown, so `estimated_cost_eur` became nullable.
    - A part without a primary supplier is a purchase with `no_supplier` set (the purchase CHECK accepts a supplier xor the
      flag).
    - The run's method, class, σ, z, lead time and its source are not copied onto each proposal: they stay in `series_plan`
      for the same run, hub and part, which the view joins.
    - The explanation's class scores are the training's validation RMSSE per method in the class (`benchmark_result`) plus
      the series' own validation RMSSE.
    - The supplier is shown by id: Forecasting holds no supplier names. The person who decided is an id until 8i.
    - The transitional `fn_stock_position` and `v_recommendation_explained` go in this PR. The migration depends on
      Reporting's transitional migration, so a fresh database creates them before dropping them.
14. **8i as built** (7 December): the decide endpoints check If-Match and the brand scope, and
    `forecast.record_recommendation_decision` repeats both in the database. The outbox gets `TransferRequested` or
    `PurchaseRequested` in the same transaction. The consumers act as the deciding user for attribution only (ADR 0024),
    so they cannot call permission-checked functions:
    - Inventory's `fulfil_transfer_request` creates the order with `recommendation_id` and reserves it through
      `reserve_transfer`, the core `approve_transfer` now shares;
    - Procurement's `fulfil_purchase_request` drafts the line into the oldest non-urgent draft of the supplier and hub
      (US13 consolidation) and records `purchase_request`, so a redelivery never adds it twice;
    - both return a business refusal (an SS code) as a row inside a plpgsql exception block, so the answer event is written
      in the same transaction.

    Choices the plan left open:
    - `TransferCancelled` of a recommendation's transfer returns the recommendation to open (the shortage is uncovered
      again; the next run supersedes it if it is out of date).
    - A purchase flagged "no supplier" cannot be accepted (409).
    - Overriding with the proposed quantity is refused (400), since the CHECK `ck_recommendation_override_qty` would
      refuse it anyway.
    - T001 keeps the demo's one-step decisions in a script-only helper (`pg_temp.t001_decide`), so the demo data is
      unchanged.

    The topology fixture now starts the Forecasting service, and the round trip runs over RabbitMQ.
15. **8j as built** (7 December): four screens under `/forecasting`, each needing `Forecasting.Forecast.View`.
    - **The area in the menu** now needs that same permission instead of `Decide`, so the sponsor sees it too (section 9:
      every planning role).
    - **Three list endpoints were added for them:** runs, recommendations, series.
    - **The planning policy** is edited on the overview, not on a screen of its own.
    - **"Model.Train" in the section 9 table** does not exist: training on demand is `Forecasting.Model.Manage` (8f1c).
      The model screen offers no training button; the weekly job and `run-job.yml` train.
    - **The series chart** is MudBlazor's line chart (history, total, both bounds), with the last 12 weeks and the forecast
      in a table beside it.
    - **The model screen** (15.5) shows the evaluation per method on validation and test, the promotion decision of the
      class (`GatePassed`, added to the model details), the methods the series chose, the reproducibility record, the PFI
      chart with its table, and the chosen method per series (searchable, `GET /models/{id}/series`). The learning curve
      and forecast against actual are 15.6, in 8l1.
    - **Scenario D** prepares CP-4821's open transfer recommendation by SQL, so it does not depend on a training in the E2E
      environment. The planner's run is requested and listed (it fails there with "no training yet").

### 15.15 After the first backtest (product owner, 2 December 2026)

The first full backtest (8f1b, untuned, 7,216 series) promoted the model in no class; a valid, reportable result. To keep the
figures honest from here on:
1. **The 10 % promotion gate does not change** now that results are known: that would be tuning to the answer.
2. **The test origins 7–8 were seen** at the untuned stage (the 8f1b job summary printed them). ML_REPORT.md says so. From now
   on every decision (the search, features, the combination, promotion) uses the **validation origins 1–6 only**; the CI job's
   summary shows validation figures only, the test figures stay stored, and **test results are reported once, at the end, for
   the final configuration**.
3. **8f2 gains** (each measured on validation with the ablation ML_REPORT.md needs anyway):
   - **part category** as a feature (the part copy gains the category; 8f1b had it constant);
   - **calendar and seasonality**: the ISO week's season phase and weight from `ref.agro_calendar_week` and the distance in
     weeks to the harvest phase;
   - **pooled analogue demand**: series are already pooled by the demand key (ADR 0027), so the added signal is the demand of
     the other series of the same hub and category (rolling 13-week mean, excluding the series itself);
   - **forecast combination**: the mean of TSB and FastTree as one more candidate method per series and class;
   - then the hyperparameter search (15.1).
   - **Installed base** (machines at the hub whose models' plans use the part, their engine hours and due services) comes from
     Fleet, whose planning snapshot (`MaintenanceDemandCaptured`, 8g1b) already carries machine counts per part and hub: the
     feature is added and measured in 8g1b from that snapshot, with no new subscription (a separate Fleet copy now would take
     the broker budget from 43 to 44 of 45).
4. **If the model is still promoted nowhere after 8f2**, the owner is told before 8g and decides the thesis framing then; the
   rules do not change.

Effort: 8f2 grows by about 0.75 (category, calendar, pooled analogue demand, combination) and 8g1b by 0.25 (installed base):
**about 24.5 PR-days** in all.

### 15.16 The evidence for the combination (product owner, 2 December 2026)

8f2a accepted. The TSB + model mean is best or tied on validation in three classes and has the lowest bias in all four, so the
model already serves forecasts through the combination, chosen per series. The evidence for that framing is collected now, on
validation only (PR 8f2a2):
1. **The ML share**: the share of series whose chosen method uses the model (alone or in the mean), per class and in total
   (`MethodChoices`).
2. **Bias next to RMSSE** per class and method; ML_REPORT.md section 5 explains why systematic bias matters for inventory
   (permanent over- or understock).
3. **The small-sample caveat** for erratic (18 series) and smooth (28): every table marks a class under 30 series.

They are shown in the CI backtest summary and returned by the models API (`MlShare`, `SmallSample`, `MethodChoices`) for the
model-comparison screen of 15.5 (8j, #337). Then 8f2b; installed base follows in 8g1b. The thesis framing is decided after both;
the rules of 15.15 do not change. Effort: 0.25 (8f2a2): **about 24.75 PR-days** in all.

### 15.17 The final test, pre-registered (product owner, 2 December 2026)

8f2a2 accepted. Before any test figure is looked at again, the final test is pre-registered in ML_REPORT.md section 3.1
(PR 8f2a3, docs only):
1. **Selection benefit** on test origins 7–8: the per-series chosen method against the best single method per class (both
   chosen on validation), overall (primary, H1), per class and on the ML-served series; paired bootstrap over series.
2. **Bias stability**: the test bias of the TSB + model mean against TSB and SES (H2), and its validation sign and size (H2a).
3. The hypotheses, how each is judged, the classes judged (intermittent, lumpy; erratic and smooth reported, not judged) and
   the final configuration (after 8f2b and 8g1b, pinned) are fixed before the run; the test origins are evaluated once.
4. **Added before the test set is opened (4 December, ADR 0034 amendment 7, 15.25, 15.26):** test tables and H1/H2 group
   series by their class as of origin 7; weeks 102–103 are not scored (origin 8 on its first 10 weeks), with H1/H2 also
   reported without the exclusion as a sensitivity (the exclusion primary); H1 is also scored on the clean weeks 96–101, and a
   result for the per-series choice counts as supported only if it also holds there; H2a is judged against the mean's E1
   validation bias as re-recorded by 8g2q1.

The run belongs to **8l1** (its "selected vs single" item becomes H1; +0.25 for H1b, H2 and the bootstrap). Optional, if time
allows in 8l1: an inventory simulation on the test weeks (reorder point and safety stock per method; stock-outs, fill rate,
average stock), reported descriptively; if 8l1 has no time it becomes a stage 11 issue at that point (cut candidate 11, after
the ten of 13.2). Then 8f2b and 8g1b. Effort: **about 25.0 PR-days** in all.

### 15.18 Grouped permutation importance (product owner, 3 December 2026)

8f2b2 accepted. Optional, if cheap in 8g1b or 8l1: **grouped permutation importance**, shuffling each feature group at once
(calendar, category, peer demand, installed base), reported next to the per-feature table and the ablation, because correlated
features hide each other when shuffled one at a time. It is built in 8g1b with the installed-base group, from the same
`FeatureImportance` routine (a group is a list of features shuffled with one permutation). Then 8g1b; after it the final
validation table is reported and the model versions of the final configuration are pinned, and the owner decides the thesis
framing. The order is 8g1a1 → 8g1a2 → 8g1b, because 8g1b's snapshot needs 8g1a2's request.

### 15.19 After 8g1b2 (product owner, 3 December 2026)

1. **The installed base is recorded, not built.** The demo fleet's plan kits use about 30 of the 2,000 SKUs (about 1.5 % of
   the series), planned kits are already outside the base series (Q3) and enter additively through the projection, which is
   backtested on its own (8g1b2), and measuring the feature would need Fleet's snapshots inside the CI backtest job. ML_REPORT.md
   says so, and a `future` issue holds it. 8g1b3 keeps grouped importance (calendar, category, peer demand), the final
   validation table and the pinned models.
2. **Copy-leak guard** (12.1 F6): order-dependent leaks are a class. After every test of the shared host database, a check
   fails, naming the table, when any module's copy holds a warehouse, part, brand or employee whose source record is gone, or an
   outbox still holds an undelivered catalogue event for one. The copies are found in the catalogue, so a new copy is guarded
   too. Built in 8g1b3.
3. **The hyperparameter search does not gate every PR.** The CI job runs when the forecasting code or data change (the
   Forecasting module and its SQL, T001, the backtest script, the search's own tests, the CI workflow, the package versions),
   weekly (Monday 02:30 UTC) and on demand; otherwise it is skipped, which counts as passed. A small PR before 8g1b3.
   Narrowed after 8g1b3 (15.20 item 1).
4. **No background CI watchers** (standing rule): CI status is read with one foreground call when needed.
5. **The `main` ruleset** (applied 3 December after #372; the ruleset existed since stage 4 with two required checks). The
   process rests on settings, not discipline:
   - changes only through pull requests (no approval required: one developer; review threads must be resolved), merged by
     **rebase only**; squash merge is also turned off in the repository settings, merge commits were already off;
   - linear history, no force-push, no deletion, no bypass actors (the owner included);
   - **ten required checks** from GitHub Actions (eleven since 4 December: Database checks, added after #389 passed on main,
     nothing else changed), the branch up to date before merging (`strict`): Build and test, Integration tests, End-to-end smoke test, Topology test, Coverage report, Forecasting changes, Hyperparameter search at
     2,000 SKUs (skipped, so passing, when the gate finds no forecasting change), Forecast backtest at 2,000 SKUs, Demo dataset
     at full size on key dates (it protects the 3 January and 16 February demos) and Container images (it protects stage 10).
     A check that does not block a merge eventually fails and gets ignored, so every CI check is required.
   - If the end-to-end runner times out again, it is investigated, not re-run.

### 15.20 After 8g1b3 (product owner, 3 December 2026)

1. **The search trigger is narrowed** now that the configuration is frozen. The search runs only when what it searches over
   changes: the search code and its tests (`HyperparameterSearch`, `ModelTuner`, `HyperparameterSearchTests`,
   `FullSearchTests`), the model settings (`FastTreeModel.cs`, `FastTreeSettings`), the feature construction (`FeatureBuilder`,
   `SeasonFeatures` with the feature groups), the CI workflow, `tools/ml_backtest.sh` and `Directory.Packages.props` (an ML.NET
   bump can change training), plus weekly and on demand. T001 stays out: the backtest on every PR and the weekly search cover
   data effects. On every other PR the search is skipped and the skip passes (15.19 item 3). The Forecast backtest at 2,000
   SKUs runs on every PR as the guard against a broken training. The weekly run reports whether a better set appears; per
   15.15 the frozen configuration does not change before the final test.
2. **A near tie moves with the demo data.** The 8g1b3 run chose trial 21 (validation RMSSE 0.6508) over the frozen trial 1
   (0.6525, 0.26 % apart; trial 1 won in 8f2b1 with 0.6495). T001 is generated relative to the day it is loaded, so "the same
   data" holds within a day, not across days, and near-tied trials can swap. The frozen set stays (15.15); the weekly run's
   "differs" line is read with that in mind.
   On the frozen evaluation dataset E1 (15.21) the search picks **trial 1**, the frozen set (validation RMSSE 0.6504 against
   0.6526 for trial 21): the 8g1b3 swap came from the demo data's drift, not from the configuration.
3. **CI speed** (measured 3 December): a normal PR took 17-20 minutes, Integration tests (15-18 min, of which the host tests'
   single shared collection 8.4 min) then the Coverage report. Next: (A) a template database and the host tests split into
   parallel collections, each on its own copy (grants re-applied by the bootstrap script, the privilege self-check asserted on
   a copy, the template never connected to, the leak guard on each copy; stable over three CI runs before merging), then (B)
   the database steps in their own job (the ruleset change shown first). Coverage inside the test jobs, build once and the two
   uncached .NET setups are #375 (stage 11).

### 15.21 The thesis framing and a frozen evaluation dataset (product owner, 4 December 2026)

1. **Framing** (restated by the owner on 4 December 2026 after the F11 fix, 15.27): "SmartSpare forecasts with a hybrid system: for each series it chooses among statistical methods for intermittent demand, an ML model (FastTree with Tweedie loss) and their combination. The model is put into service only through a pre-registered gate: the policy that would actually be served must beat the strongest benchmark by at least 10 % RMSSE, scored with nested selection and without look-ahead. On the frozen evaluation dataset, whose only exogenous signal is one seasonal curve on demand occurrence, the per-series policy lands within 1.8 % of the best benchmark in every class (1.5 % better in the intermittent class, 0.2–1.8 % worse in the others), far from the 10 % the gate requires, so the gate keeps the statistical methods in service; if promoted, the policy would hand 58.4 % of series to the model or the combination. On validation, the TSB + model mean had lower bias than TSB and SES in the intermittent and lumpy classes. On the held-out test origins, evaluated once as pre-registered, per-series choice did not beat one method per class overall (H1 inconclusive: Δ RMSSE −0.0017, 95 % CI [−0.0036, +0.0005]); it was better in the intermittent class and on the series the model serves (H1a intermittent and H1b supported), by less than 1 % of RMSSE, consistent with the 10 % gate withholding the model. The combination's lower bias held on the test set in the lumpy class only; in the intermittent class its absolute bias was higher than TSB's and SES's, so H2 is contradicted overall, while the bias stayed within the pre-registered tolerance of its validation value (H2a supported). H1 and H2 are judged once on held-out test origins (8l1), and the approach is checked on real data (Car Parts, 8l2)." Recorded in
   ML_REPORT.md section 1.1; numbers of trial 21 since the F12 fix (15.29; the 15.27 numbers were "within 0.1–2.5 % ... (slightly
   worse) in every class ... 58.7 % ... in the intermittent, lumpy and smooth classes"). H1 and H2 ran once in 8l1 as
   pre-registered (ML_REPORT 7.1). *History:* on 7 December 2026, after the final test, the owner replaced the
   sentence "On validation, the TSB + model mean is the most accurate single method in all four classes (erratic
   indicative), and it has lower bias than TSB and SES in the intermittent and lumpy classes." with the test result
   (15.42). The framing first recorded here on
   4 December 2026, before the F11 fix: "a hybrid forecasting system: per-series automatic choice among statistical methods, the ML model and their combination; the model serves 59 % of series, the TSB + model mean is best in 3 of 4 classes and has markedly lower bias; the standalone model meets the 10 % gate in no class, and the system detects that."
2. **Every reported figure reproduces exactly** (ADR 0034 amendment 5). The evaluation dataset **E1** (what the training
   reads, exported once as of 2026-12-04, at 2,000 SKUs) is committed as versioned gzip CSVs with a SHA-256 manifest and a
   dataset card under `db/evaluation/E1/`; the loader refuses a changed file; every figure of ML_REPORT.md and the thesis
   (the validation table, the search, the ablations, the importance tables, the final test) comes from it, and the CI
   backtest and search fail when a recorded result does not reproduce. The demo data stay relative to the load day for the
   application only; training on them is a weekly smoke check within a sane band. If the search's pick differs on E1, 15.20
   records it and the frozen configuration stays (15.15). Order: #376, this, then the CI speed items A and B. Effort 0.75
   PR-day: **about 25.75 PR-days** in all.
3. **Operating on real data** (ML_REPORT.md 9.1, FORECASTING_JOBS.md): the weekly training reads the live demand copy, the
   HISTORICAL_DEMAND import feeds the same copy, and a short series takes its class's best method. Two gaps: adopting a
   search result without a code change (an approved hyperparameter set in the database, `Forecasting.Model.Manage`, audited,
   the code default as fallback) is **#379, stage 11**: it completes "retrain on real data without code changes"; the
   degradation alert against the previous model version is **#380, in 8m if time allows**, otherwise stage 11.

### 15.22 Decided overnight, pending confirmation (4 December 2026)

Cheap, reversible choices taken during the owner's overnight run, each the most conservative option; the owner confirms or changes them.

| # | PR | Decision | Alternatives |
|---|---|---|---|
| D1 | 8f3 | **Rejected by the owner (4 December 2026):** no MLflow 2.x. Pinned at **3.18.0**, the current release, which contains the fix of CVE-2026-64849 (GHSA-7gwp-5pfp-969j, critical: an unauthenticated full-read SSRF through the webhooks API of a default `mlflow server`; the advisory lists 3.3.0 up to 3.14.x as affected and 3.15.0 as fixed). The server is local development only and reachable only from localhost or an internal network, never publicly. Every REST call of the client was rerun against 3.18.0 (recorded exchange in the unit tests, the live test against the container): all unchanged except that MLflow 3 ignores a chunked body, so the client now sends a Content-Length. SQLite and artefacts in a volume, as before | MLflow 2.x (rejected) |
| D2 | 8f3 | **Confirmed (owner, 4 December 2026).** Only `forecasting.train` is mirrored to MLflow; the search (`forecasting.tune`) keeps its trials and learning curve in the database only | Mirror each search as a parent run with a child run per trial (24 runs per search) |
| D3 | 8f3 | **Confirmed (owner, 4 December 2026).** The CI run against an MLflow service container stays in the evaluation job of 8l1, as the plan row says; 8f3 is verified against an exchange recorded from MLflow 3.18.0 (first recorded from 2.22.4, D1) and once by hand against the container | Add an MLflow service container to the backtest job now (about 1.2 GB pulled per run) |
| D4 | 8g2a | **Confirmed by the owner (4 December 2026).** The planning policy's service level is bounded to **0.800–0.999** (three decimals) because lower targets are not meaningful for spare-parts planning. The normal quantile z is defined for every level in (0, 1); below 0.5 it is negative, which would mean a negative safety stock. The form, the API, the domain and the database CHECK share the bounds | 0.501–0.999 |
| D5 | 8g2b | **Accepted with requirements (owner, 4 December 2026, 15.23); built in 8g2b2 (#404) and recorded as [ADR 0035](../adr/0035-forecast-runs-as-asynchronous-request-reply.md).** **Who executes a run started from the API.** As built: `POST /runs` calls `forecast.start_forecast_run` (the DB twin, `Forecasting.Run.Start`), which stores the run as `pending` (a second POST returns the active run); a small hosted trigger in the Forecasting module (like the outbox dispatcher: in the single host and the Forecasting service while they are awake) runs the job `forecasting.run-pending` through `JobRunner`, so the run gets the job's scope, system user and, after F10, the jobs login. That job claims pending runs and runs whose lease expired (`FOR UPDATE SKIP LOCKED`, `pending` → `running`, a 2-minute lease renewed by a heartbeat), waits for the snapshot and executes the run; the Monday job `forecasting.forecast-run` stores a `scheduler` run unless one is active and does the same. (The text first proposed here, a status `awaiting_inputs` and "ADR 0034 amendment 6", was superseded: amendment 6 is the gate of 15.24.) | Run inside the request (the snapshot can take up to 10 minutes, the gateway times out at 90 s); a cron every minute for pending runs (a Container Apps job each minute costs more than the free grant); starting the Container Apps job from the API (needs Azure rights in the application) |

### 15.23 Morning review of the overnight run (product owner, 4 December 2026)

1. **D1 rejected:** no MLflow 2.x; pin **3.18.0**, the current release, after checking every REST call against the MLflow 3
   notes and the REST reference and proving it with the tests; the server is reachable only from localhost or an internal
   network, never publicly; stated with the CVE in 15.22 and FORECASTING_JOBS.md. Small separate PR before 8g2b. (The
   advisory GHSA-7gwp-5pfp-969j itself lists 3.3.0 up to 3.14.x as affected and 3.15.0 as fixed.)
2. **D2, D3 confirmed. D4 confirmed** with its rationale corrected everywhere: the normal quantile exists for every level in
   (0, 1); below 0.5 it is negative, which would mean a negative safety stock; the bound 0.800–0.999 is because lower targets
   are not meaningful for spare-parts planning.
3. **D5 accepted** as an Asynchronous Request-Reply design, with these requirements for 8g2b:
   1. `POST /runs` answers 202 Accepted with a Location header to `GET /runs/{id}`; the status endpoint returns the state
      (Pending, Running, Succeeded, Failed), timestamps and, on failure, a plain-language error. Both documented in the same PR.
   2. The claim is one conditional UPDATE that only one worker can win (or `FOR UPDATE SKIP LOCKED`).
   3. A claimed run holds a lease with an expiry, renewed by a heartbeat while it runs; a run whose lease expired (the container
      died or scaled to zero) is claimed again by the next trigger or the Monday cron. A run never stays Running forever.
   4. At most one active run per scope, enforced by the database (a partial unique index), not only in C#; what a second POST
      gets while one is active is decided and documented (the existing run, or 409 with a clear message).
   5. The run executes under `smartspare_jobs` (F10), and the DB twin guards apply as usual.
   6. Tests: two concurrent claims, exactly one wins; an expired lease is reclaimed; a crash mid-run ends as Failed or is picked
      up again, never stuck; the second POST's behaviour.
   7. D5 is recorded as an ADR.
4. **Order:** the D1 PR, then 8g2b, 8g2c, 8g2d, aiming at the 8 December checkpoint.
5. **Pace:** about 9.25 PR-days remain for 5–11 December with zero buffer. After each merge the remaining-work estimate is
   updated; the moment the forecast shows stage 8 will not fit by 11 December, work stops and the owner is told, citing the
   slip priorities of 15.14. 8l1 is never cut or reordered (exactly once, after 8k, on E1) without the owner's approval.

### 15.24 The gate judges what is served (product owner, 4 December 2026, before the test set is opened)

Asked while starting 8g2b, because ADR 0034 decision 4 (the model serves only gated classes) and 15.16 (the model serves through
the per-series choice) disagreed for E1, where the standalone model passes in no class:
1. The gate (same 10 % threshold, same BA benchmarks, per class) judges the per-series choice policy, not the standalone model.
   A class that passes serves each series' own choice on validation origins 1-6; one that fails falls back to each series' best
   of the eight baselines.
2. No selection optimism: each series chooses on validation origins 1-4 and the policy is scored on 5-6 (nested). The test
   origins 7-8 are never used. The stored backtest data were not enough to compute this afterwards, but the training already
   scores every method at every origin, so one ordinary training computes it (no extra retraining).
3. The standalone model's gate result is reported too, as information only.
4. ADR 0034 amendment 6, dated and recorded before 8l1: a change of what the gate judges, made before the test set was opened.
   H1 is unchanged.
5. Limitation, stated in the amendment and in ML_REPORT: the honest score rests on two origins of 12 weeks each, with the
   per-class series counts next to each result.
6. The thesis framing follows the result: if the policy passes, "the system serves the model through per-series choice in
   classes X"; if not, "the gate correctly withholds the model; the policy would serve N % if promoted". Separate PR (8g2p) before
   8g2b; about 0.5 PR-day, so about 9.75 PR-days remain for 5-11 December.

### 15.25 The go-live weeks, finding F11 and the docs consistency PR (product owner, 4 December 2026, before the test set is opened)

Asked after the review of the synthetic generator (ML_REPORT 2.2): the data's only covariate is the common seasonal weight,
which explains the gate result.

1. **The go-live weeks.** Weeks 102–103 (2026-11-16 and 2026-11-23) of E1 come from the demo's live sales: no seasonal
   weight, capped by the stock on hand. Verified from the code: they lie only in test origin 8's horizon (origins at weeks
   64–92, horizon 12), in no validation horizon and in no training history of an origin. But the demand class is computed over
   all 104 weeks (12.1 F11), so they and the other test weeks reach the class used in selection; reported, and the owner chose:
   - **8g2q1 (option A):** the class at each origin from the weeks before it: the model feature, the gate's grouping and the
     class-best fallback. Validation figures move; the recorded E1 results are re-recorded in that PR and the moved figures
     reported. About 0.25–0.5 PR-day, accepted.
   - **8g2q2:** weeks 102–103 excluded from scoring at every origin for every method (the model, the mean, every baseline and
     the BA benchmarks), so H1 and H2 are scored on origin 7 in full and origin 8 on its first 10 weeks. Rationale: stock-capped
     sales are censored demand from a different generator without seasonality; the evaluation is of demand, not of censored
     sales. Pre-registered sensitivity: 8l1 reports H1/H2 with and without the exclusion side by side; the exclusion is primary.
     This PR touches only origin 8; if a validation figure changes, the work stops and the owner is told.
   - Both recorded in **ADR 0034 amendment 7** (dated), 15.17 and ML_REPORT 3.1, stating that they were decided before the
     test origins 7–8 were scored. H1 and H2 are unchanged. **E1 stays frozen**: same data, same hashes.
   - **#406 (v0.11.0):** the live-sales generator has no seasonal weight and records stock-capped sales as demand; fixed in the
     demo generator later, never touching E1. Real sales are censored at stock-outs too: retraining on real data should flag
     stock-out weeks and exclude them from training and scoring. A known limitation, not built now (ML_REPORT 9.1, #406).
2. **Docs consistency PR (this one), before 8g2q1:** ML_REPORT 2 describes the generator as built, with the signal table
   (2.2); every figure in ML_REPORT comes from E1 or says where it comes from; `promote_policy` decides and `promote_model` is
   information only, everywhere; D5 as built; section 0 F4/F5; 15.14 split from the as-built notes (15.14a); the totals and the
   remaining work; ADR 0034 decision 1, its consequences and amendment 3's reference; class counts from E1; ML_REPORT's
   section order; F11 recorded as open in 12.1 and ML_REPORT 3.3.
3. **Order:** this docs PR → 8g2q1 → 8g2q2 → 8g2c. The remaining-work table is updated after each merge; the owner is told
   the moment the 8 December checkpoint is at risk.

### 15.26 The class rule, H2a and the validation–test overlap (product owner, 4 December 2026, before 8g2q1 runs)

1. **R1–R3 confirmed** as proposed after #407 and recorded in ADR 0034 amendment 7 before 8g2q1 runs anything. R2 is read
   as: everything that scores methods on origins groups by the class at the set's first scored origin; everything that
   describes serving (the registered class, `backtest_series`, σ, the interval calibration, the ML share) keeps the
   whole-window class (R3).
2. **H2a** is judged against the mean's E1 validation bias as re-recorded by 8g2q1 after the F11 fix, frozen in ML_REPORT 3.1
   and amendment 7 in that pull request; the demo-era (−0.022, −0.171) and pre-F11 E1 (−0.095, −0.187) values stay visible.
3. **The 88–95 overlap is more than a disclosure** (amendment 7 point 4): the gate keeps the disclosure with the reasoning
   that the overlap can only flatter the policy, which still fails; H1 gains a pre-registered clean-weeks check on test weeks
   96–101, built in 8g2q2 with the same scoring mask as the 102–103 exclusion (tell the owner first if it costs more than about
   0.1 PR-day). A result for the per-series choice counts only if it also holds on the clean weeks.
4. **Order unchanged:** 8g2q1 → 8g2q2 → 8g2c → 8g2d. The new per-class gate result is reported to the owner after 8g2q1,
   before 8g2q2 starts. Long CI watches stay in the foreground, polling under the shell's limit.

### 15.27 After 8g2q1 (product owner, 4 December 2026)

1. **Go on 8g2q2**, as pre-registered in amendment 7 (points 3 and 4).
2. **The learning curve's flat end** (identical figures at 200, 400 and 600 trees after the F11 fix) is suspicious: FastTree
   stops early only when `EarlyStoppingRule` is set, which the code does not set. Before 8l1 the curve records what each
   trained ensemble holds (`TrainedTreeEnsemble.Trees.Count`, the last tree's leaves and summed split gain) at 150, 200 and 600
   trees and the other curve points, in the CI search job on E1 (built in 8g2q2, under 0.1 PR-day). If the count does not
   follow the setting, it is a bug in how `NumberOfTrees` reaches the trainer: it is fixed, recorded as a finding, the curve
   and the search are rerun, and the work stops for the owner if the search no longer picks trial 1. If it follows, the flat
   curve is explained with that evidence, not a guess.
3. **The framing is restated** (15.21 item 1 and ML_REPORT 1.1; the earlier wording kept with its date): the gate keeps the
   statistical methods in service; the policy is within 0.1–2.5 % of the best benchmark (slightly worse) in every class; if
   promoted it would hand 58.7 % of series to the model or the combination; the combination's measured benefit is lower bias
   than TSB and SES in the intermittent, lumpy and smooth classes.
4. **Erratic stays labelled indicative** (12–17 series by origin) wherever it appears.
5. **CI rule** (owner, 4 December 2026): when a required job fails, read its log and start the fix at once while watching the
   other jobs, so one commit fixes every failure shown; push as soon as the fix is ready and local checks pass (the workflow's
   concurrency cancels the old run); never cancel a run by hand to save time; never merge before a full green run on the final
   commit.

### 15.28 Finding F12: option A (product owner, 4 December 2026)

Its own PR before 8g2c (8g2q3). ML.NET's source (`FastTree.cs`, `LeastSquaresRegressionTreeLearner.FitTargets`) ends below
`NumberOfTrees` only when a round fails to grow a tree, which happens only when the root split's gain is NaN or −∞; every later
round then sees the same scores and fails too. Two hypotheses are tested explicitly on E1 at origin 6 (the diagnostic in the
backtest CI job, `tree-stop.md`), and the tree count is recorded at all six origins and for the final model:
1. **Convergence:** at round 132 no candidate split meets the constraints (minimum leaf count 47): ML.NET's log for the round,
   the best root-split gain at round 132 against the threshold, the gradient magnitudes at rounds 125–132.
2. **Numerical failure:** non-finite or exploding gradients or scores at round 132 (Tweedie, learning rate 0.197): the count of
   non-finite scores and gradients per round near the stop.

Convergence is documented as expected behaviour in ML_REPORT 4 and F12 closed, with the chosen 150 trees read as "up to 150";
a defect is fixed, the curve and the search rerun, and the work stops for the owner if the search no longer picks trial 1.
Either way F12 gains the line: before the F11 fix the curve kept improving to 600 trees, consistent with the leaked class
feature giving the model extra signal to fit. Then 8g2c.

### 15.29 F12 resolved: trial 21 (product owner, 5 December 2026)

1. **Option A:** the configuration becomes trial 21, recorded as ADR 0034 amendment 8 (the defect, the fix, the evidence, the
   distorted earlier searches with the before/after table), chosen on validation only as 15.15 allows. All E1 results are
   re-recorded with it and the per-class gate table is reported before continuing; H2a is frozen again on the trial-21 figures
   with its history (demo, before F11, after F11, after F12). The framing keeps the owner's wording and structure with the
   numbers of trial 21; if the result changes in kind (a class passes the gate), the work stops for the owner.
2. **CI time:** the backtest and the search are measured with trial 21 against their budgets (45 minutes for the backtest job);
   over budget, the work stops with options, and the configuration, the origins and the data are not changed to make it fit.
3. **Order:** a docs-only PR with `docs/ml/ML_SUMMARY.md` and `docs/ml/ML_CRITERIA.md` first (#412, merged), then #411 with
   amendment 8 and the re-recorded results, then 8g2c.
4. **Stage 10 moves forward:** the first Azure deployment happens this weekend (the university's cloud reviewer was told the
   README holds the public URL and the cloud documentation afterwards; the application stays reachable from 11 December). The
   plan goes to the owner before anything runs; the Azure work comes out of the stage 8 window, and what slips follows 15.14
   (stage 9 gives first; stage 10 and the never-cut ML items stay).

### 15.30 After amendment 8 (product owner, 5 December 2026)

1. **Framing confirmed** with its final wording for the last part (15.21 item 1, ML_REPORT 1.1): the TSB + model mean is the
   most accurate single method on validation in all four classes (erratic indicative) and has lower bias than TSB and SES in
   the intermittent and lumpy classes.
2. **CI time with trial 21:** the search job's limit goes from 60 to 90 minutes (56 minutes measured); the backtest test's
   ablation budget from 15 to 25 minutes (16.0 minutes on one run), the job's 45 minutes still holding (26 minutes measured).
   The next small PR runs the five ablation feature sets in parallel (each training single-threaded and seeded, the recorded
   results reproducing exactly, the 25 minutes kept as headroom); if memory or reproducibility fails, it is reverted.
3. **Azure plan accepted with conditions:** the pipeline's identity gets Contributor on `rg-smartspare-prod` only (created by
   the owner) and Role Based Access Control Administrator there, constrained to the roles the Bicep assigns and to service
   principals; anything at subscription scope (resource providers) the owner does. PostgreSQL keeps public access with the
   "Allow Azure services" rule (no fixed outbound IP exists on this environment type without a virtual network): TLS required,
   per-service logins only, the admin login never used by the apps, passwords in Key Vault; the trade-off and the upgrade path
   (private access in a virtual network, about €24 a month more) go into ADR 0009 and the README. The €35 budget stays; the
   teardown after the review deletes `rg-smartspare-prod`. Cold start is measured after deployment (first page and sign-in);
   over about 10 seconds, `minReplicas` = 1 for the gateway (and Identity if needed) is proposed with its cost. The non-secret
   GitHub variables may be set by the agent; the owner sets `BUDGET_EMAIL` and confirms the currency.

### 15.31 The search's time budget (product owner, 5 December 2026)

With trial 21 the search test took 64.8 minutes on one run against its budget of 50 (the previous run of the same code stayed
under it; the trial table and the curve reproduced exactly). The budget becomes 80 minutes, below the job's 90. The next
small PR (the parallel ablation) also checks the search's parallelism and reports the new search and backtest job times; the
24 trials and the curve's seven points already run in parallel on the runner's cores, each training single-threaded and
seeded. If memory or reproducibility fails, that PR is reverted.

### 15.32 The first deployment and the cloud criteria (product owner, 5 December 2026)

1. **The owner's steps 1–3 in one script:** `tools/azure-bootstrap.sh "<subscription name>"` (providers, resource group, app
   registration and federated credential, the two constrained roles, the GitHub environment, variables and the admin password
   secret); `set -euo pipefail`, names printed but never IDs or secrets, stops on the wrong subscription or GitHub account,
   idempotent, a checklist at the end, shellcheck in CI. `tools/azure-secrets.sh` stays the step after phase 1.
2. **Git Bash:** `export MSYS_NO_PATHCONV=1` before hand-typed az commands (resource IDs in `--scope` would become Windows
   paths); the scripts work with it set or unset (F16).
3. **The agent sets the non-secret GitHub variables** ACR_NAME, ACR_LOGIN_SERVER, RESOURCE_GROUP and GATEWAY_URL; the owner
   sets every secret and `BUDGET_EMAIL`.
4. **Cloud criteria added to the deployment work** (the university's Cloud rubric):
   a. a scripted, repeatable fault-tolerance test against the deployed environment with its results in the README: revision
      restarts of the gateway and a service, a replica restarted by a failing liveness probe, RabbitMQ unreachable for a few
      minutes with the outbox delivering afterwards, a redeploy with sign-in and data intact;
   b. auto-scaling: the gateway 0–3 on HTTP concurrency (#415), a short load test with the scale-out recorded, inside the free
      grant;
   c. availability: the measured cold start, an external uptime check with an alert to the owner (Grafana Cloud Synthetic
      Monitoring, free tier), `warm-up.yml` covering the gateway;
   d. monitoring: logs, metrics and traces to Grafana Cloud over OTLP, why Log Analytics is off (cost), the Azure Monitor
      metrics;
   e. redacted screenshots under `docs/cloud/images`, taken by the owner from the agent's shot list;
   f. teardown after the review and a redeploy from zero before the pre-defence as proof of reproducibility (about 1.5–2
      hours);
   and a README table: every rubric item → where it is implemented → how to check, without dates except where a step needs one.
5. **Effort:** item 4 adds about 2.0 PR-days to the stage 8 window.
6. **Cut order if short:** stage 9 further first, then the stage 10 extras (#16 per-module roles, key rotation) to `future`;
   the stage 8 items and the cron jobs stay. The owner is told when the 8 December checkpoint is at risk.

### 15.33 Cold start, always-on windows and the cloud priorities (product owner, 5 December 2026)

1. **Measured cold start** (ADR 0009 amendment 3): first page 26.4 s, sign-in 29.2 s, `/warmup` 47 s; warm 0.2 s, 2.1 s,
   0.2 s. **Decision:** the gateway and Identity keep one replica (`minReplicas` 1) on the review and defence days, 10–23
   December 2026, 3 January and 16 February 2027; otherwise everything scales to zero and `warm-up.yml` runs before a demo.
   A parameter, not a code change: Bicep `alwaysOn` from `infra/always-on-windows.txt`, and `always-on.yml` (daily, or by hand
   `on`/`off`/`auto`). About €0.36 a day for both replicas.
2. **Budget €40**, so the 80 % alert does not fire on normal usage plus a window; NFR07's €35 holds for a month without a window.
3. **Priorities** (the Cloud reviewer was told the README would be complete after this weekend): (1) azure/login v3 (#424) and
   a sign-in check with one harmless job; (2) the README "Cloud (Azure)" section by Sunday evening, results not yet produced
   marked "added after the tests run"; (3) the fault-tolerance workflow and its results, the load test, the uptime check and the
   screenshot shot list; (4) #423; (5) these decisions and the findings. Then 8g2c.

### 15.34 Module cold starts, the cloud criteria and automatic deployment (product owner, 6 December 2026)

1. **The cloud criteria table** is keyed to the course's items (minimum 1–8, maximum 1–7, eight penalties), one row each (#431).
2. **Module cold starts: A + B (45 minutes) + D** (ADR 0009 amendment 4): the gateway wakes every service in the background
   when a session becomes active; in the always-on windows the services' cool-down is 45 minutes instead of 300 s, applied by
   the `alwaysOn` mechanism; the web client shows "Starting the service, this can take up to 30 seconds." while a request
   waits. Measured before and after with `cold-start.yml` (#432) and recorded in the README and ADR 0009. "All services
   always on" stays a documented fallback with its cost, not built.
3. **Automatic deployment:** first a weekly registry cleanup that keeps every image in use plus the newest tags and reports
   the registry size before and after; then `DEPLOY_ON_PUSH=true`, confirmed on the next real merge (only the affected
   service deploys, its jobs follow, the smoke test passes); the README documents what deploys on push and what stays manual,
   what a failed revision does, the cleanup, and `DEPLOY_ON_PUSH=false` before the teardown.
4. **Order, one PR at a time:** the rubric table → module cold starts → registry cleanup and `DEPLOY_ON_PUSH` → the
   fault-tolerance workflow (run before 10 December, outside the windows; `DEMO_USER_PASSWORD` set by the owner) → the
   hourly uptime check (Grafana Synthetic Monitoring, applied by the owner) → 8g2c. No new PR while one is open.
5. **Schedule:** if 11 December slips, stage 9 further first, then #16 and key rotation to `future`; reported at the
   8 December checkpoint.

### 15.35 CI speed-up (product owner, 6 December 2026)

The full suite (about 26 minutes, the backtest the longest job) ran on every pull request, most of which changed docs,
scripts or infrastructure. In this order, one PR at a time:

1. **First PR (#441):** every heavy job is skipped when its inputs did not change (one path map, `tools/ci_changes.py`,
   checked by the required "Forecasting changes" job; a skipped job satisfies its required check; push, schedule and manual
   runs start everything); the ablation and the tree-stop diagnostics run only when features or preprocessing change and on
   every push to main (item 2a); `tools/check.sh quick` before every push (item 5); docs folded into the code PR and the next
   item prepared while CI runs (items 6 and 7).
2. **Then 8g2c**, then interleaved with the stage 8 PRs, before 8 December if they fit, otherwise right after the checkpoint:
   2b the backtest origins trained in parallel, single-threaded and seeded, reproducing exactly; 2c shared rolling windows if
   the profile shows they matter; 2d caches, and no container the backtest does not need; 3 #375 (the 20 slowest tests per
   job, fixed delays and slow polling, sharded integration tests with aggregating jobs that keep the required names, build
   once, coverage in its own job, no job above about 5 minutes; never mocks for PostgreSQL, never skipped tests, the coverage
   gate kept); 4a demo dates as a matrix; 4b caches for NuGet, Playwright and Docker images.
3. **Item 8, in a later PR:** the background wake-up starts when the sign-in page opens; the hourly uptime check hits `/`,
   which redirects to `/login`, so it moves to a gateway-only path or is excluded; Purchase orders re-measured with
   `cold-start.yml`.
4. **Report:** the backtest and test-job profiles before, and the wall clock of a docs-only, a non-forecasting code and a
   forecasting PR before and after. No self-hosted runners (public repository).
5. **The rest waits until stage 8 is released** (product owner, 6 December 2026, evening): items 2b–2d, 3 (#375) and 4 are done
   after v0.8.0; #441 already gave the main gain (a docs-only PR no longer runs the heavy jobs). Item 8 (the wake-up when the
   sign-in page opens, the uptime check's path, Purchase orders re-measured) may be folded into any suitable stage 8 PR; it
   changes the reasoning of ADR 0009 amendment 4 ("not done"), so that PR adds an amendment of ADR 0009. Without the CI items,
   about 7.75 PR-days remain before v0.8.0 after 8g2c (8g2d 0.5, 8h 1, 8i 1.25, 8j 1.5, 8k 1, 8l1 0.75, 8l2 1, 8m 0.25, stage
   docs and the release 0.5) against 4 working days to 11 December; the real margin is reported at the 8 December checkpoint.

### 15.36 Workflow review and the 8g2d decisions (product owner, 6 December 2026, night)

**Now, in one small PR before 8g2d:**

- **f. Only `main` deploys.** The `production` environment (the Azure OIDC login, the production secrets) gets a deployment
  branch policy that accepts only `main`, so no other branch's workflow can obtain the Azure token. Setting it needs the
  repository admin, so the owner runs it. `infra.yml` ran its what-if for pull requests in that environment (12.1 F22): the
  Azure job is now manual only, and a pull request builds and lints. `tools/check_docs.py` (docs job, `check.sh quick`) fails
  on a production job that runs for pull requests.
- **i. Deploys queue, never cancel.** Every deploy workflow already had its own group with `cancel-in-progress: false`.
  Verified: a second run waits; GitHub keeps one waiting run per group, so a third push replaces the waiting run that never
  started, and the newest commit deploys everything before it. Two migration runs of one module after the same push (a
  service's deploy and `deploy-migrations.yml`) wait on the module's history table lock (EF Core's migration lock, `LOCK
  TABLE` in Npgsql). `db-schedule.yml` had no group (12.1 F23). The check requires `cancel-in-progress: false` of every
  workflow that uses `production`.
- **j. Scheduled workflows before the key dates.** GitHub disables a public repository's scheduled workflows after 60 days
  without activity; `infra/README.md` (Cost control and teardown) lists the check with `gh workflow list --all` before 3
  January and 16 February, and after a teardown or a redeploy.
- **g, the README part.** The README now distinguishes a revision that fails to start (no traffic) from one that starts and
  fails the smoke test (it keeps the traffic until rolled back by hand), with the rollback command (12.1 F24).
- **Working rule (b, part 1):** the next PR is not blocked on main's post-merge run; it is watched, and if it turns red,
  that is fixed first.

**After v0.8.0** (#444, with #375): a. deploys wait for this commit's CI result on `main` instead of re-running the gates
(#437 ran them seven times in parallel, about 10 minutes per rollout); b. push to `main` uses the change-based map (diff
against the previous main commit, the ablation when features change), with the full suite nightly instead of weekly; c.
"Shell scripts" only when scripts change; d. the vulnerable-packages check only in CI and `vulnerabilities.yml`; e. build
once, deploy the images CI tested by digest; g. blue-green with revision labels, or at least an automatic rollback on a
failed smoke test; h. migrations confirmed and documented as backward compatible with the previous release (expand and
contract), since a code rollback does not revert the schema.

**7 December (product owner):** the branch policy is set (`production` deploys only from `main`). The retention through the
forecast run and the correction about a run's unseen series are agreed. ML_CRITERIA is what the ML reviewer reads from 11
December: Max 1 (live on Azure since 5 December, the public URL, the always-on windows) is fixed in 8h; from now on every PR
that changes a criterion's status updates ML_CRITERIA in the same PR, and one pass before 11 December makes every row match
`main`.

**8g2d decisions** (answers to the two questions after 8g2c):

1. **The database twin** is `forecast.prediction_try`, one row per call: who, when, the number of weeks and the method
   served, never the series itself. It is written by a SECURITY DEFINER function that checks `Forecasting.Prediction.Try`
   (T03 assertions). Rows older than 90 days are purged by the existing audit-purge job; the rule is documented.
2. **What serves a typed-in series:** exactly what a run gives a series it has never seen. That is the class's best
   baseline, or the model only in a class that passed the gate, with the given hub and category and no peer demand (a stated
   limitation). The response and the "Try a series" form also show the ML model's forecast and the TSB + model mean, labelled
   "not promoted by the gate — for comparison". So the model visibly accepts new input (assessment minimum 5) without
   bypassing the gate. Documented in API_DOCUMENTATION and ML_REPORT.

### 15.37 8k split and the demo story (overnight run, 7 December 2026)

8k is split as 7k and 7l were, each merged before the next, within its 1 PR-day: **8k1** (#338) the story data of section 8
and its guard, **8k2** (#338) the synthetic outputs removed, the pipeline after "Load demo data" and the refresh, the demo
decisions and the story integration test. Choices made in 8k1, for the owner to confirm:

1. **Profiles by category.** Winter workshop overhaul (weeks 1–9): belts, bearings, seals. Spring sowing and tillage
   (10–19): tines, coulters, metering parts. Harvest (26–35): chopper blades, knives, rasp bars (the concave's wear part).
   Autumn tillage (36–44), left open in section 8: shares and discs (autumn ploughing and disc harrowing).
2. **Showcase parts:** every eighth part id in a seasonal category, not liquids, not a named part (UC01, UC02, the kits):
   about 6 % of the parts (20 at 300 SKUs, about 120 at 2,000), at every hub that stocks them; weekly occurrence 39–78 %
   (lumpy to erratic), and 3–5 × the size in every week of their profile instead of the general agricultural calendar.
   Measured at 300 SKUs: 3.6–4.1 × the base per week in season.
3. **No new part numbers.** The superseded filter and the aftermarket pair are chosen among the generated parts by rule (the
   CLAAS filter pair of one category sharing the most hubs; a CLAAS pair of one non-seasonal, non-liquid category, one with
   Baltic AP conditions, marked "(aftermarket, Baltic AP)"), so no catalogue id moves. The old filter's history ends 10 weeks
   before go-live (94 weeks) and the new number's starts there (10 weeks); `supersedes` is valid from that day.
4. **Service history with kits:** the imported orders completed in the 52 weeks before go-live get their plan's kit lines,
   issued as `ISSUE_SERVICE` on the day of the service with the planned share recorded (1,509 lines at 300 SKUs). The legacy
   stock behind them is one go-live count correction per hub and part, entered before the issues, so every balance ends as
   it was. The attach rate this history gives (target 75–85 %, varying by brand and machine type) is measured by the story
   test of 8k2 from the real snapshot; tuning it means imported orders without a dealer service, which the 5–10 %
   calendar-overdue guard of the due list limits, so 8k2 reports the figure before changing either.
5. **A new draw of the history.** T001 draws its demand with `random()` in the order the query plan reads the series, so any
   change to the generator's inputs re-draws every series (the fleet keeps its own seed and is unchanged; named records keep
   their ids and codes). The series, stock levels and synthetic recommendations therefore differ from v0.7.0's. E1 (frozen 4
   December) is not regenerated, so no evaluation figure changes.

**8k2 (overnight run, 7 December 2026)**, built as section 8 asks, with these choices for the owner to confirm:

6. **Where the pipeline runs.** The single host's new `--demo-pipeline` runs `inventory.demand-publish`, `forecasting.train`
   and `forecasting.forecast-run` through `JobRunner`, draining the outbox after each, so the planning snapshot is answered in
   process; "Load demo data", "Refresh demo data", `db/scripts/load_testdata.sh` and the test fixtures (the demo database of
   the host tests, the E2E environment) run it after T001. In Azure the same jobs exist as Container Apps jobs and are
   started one after the other after the refresh job (DEMO_REFRESH.md).
7. **The demo decisions are SQL** (`db/testdata/T002__demo_decisions.sql`, run by `MigrationRunner demo-decisions`, embedded
   like T001): each decision goes through `forecast.record_recommendation_decision` as the demo user, and its effect is
   applied as the consumers of `TransferRequested` and `PurchaseRequested` would (`inventory.fulfil_transfer_request`,
   `procurement.fulfil_purchase_request`, then link or reopen), as T001 already stands in for every other consumer. In
   Azure, `demo-decisions` has no Container Apps job: **needs the owner** (run it from a terminal, or add a manually
   triggered job to `infra/modules/apps.bicep`). Without it the live demo shows the run's proposals, all open.
8. **UC01 from the engine.** The engine counts only planned kits of open orders as maintenance (repairs belong to the base
   series, 14.2 item 1), and T001 leaves the chopper rebuild at Panevėžys unreserved on purpose (the Fleet screens' "Reserving
   parts…" state), so the old "8 maintenance + 4 forecast" shortage was invisible to the real pipeline. CP-4821 now sells at
   Panevėžys with a harvest peak, and its UC01 safety stocks (Klaipėda 8, Panevėžys 4) are marked "set by planner" with a few
   showcase series at Vilnius (14.2 item 2's "both cases in the demo"); the run proposes the KLP → PNV transfer (12 units at
   200 SKUs), and T002 has Tomas accept it, Eglė dispatch and Lukas receive it.
9. **The SQL suite keeps stand-in rows** in its own fixture, `db/tests/fixtures/F01_forecasting.sql` (T001's former
   sections 10–12), loaded by `tools/verify_database.sh` after T001: its assertions on promotion, pinning and decisions are
   unchanged (398) and never see demo data.
10. **Measured at 200 SKUs** (the host tests' demo database): 909 series, 1 of 4 classes promoted (ERRATIC), 6–7 series served
    by the model, about 530 proposals (259 transfers, 269 purchases), 76 % accepted and 7 % overridden by T002; attach rates
    0.74–0.91 by brand and machine type (target 75–85 %); the model-served showcase belts and metering parts rise into their
    winter and spring peaks (`DemoStoryTests`).

### 15.38 8l1 stopped before the test set is opened; 8m ahead of it (overnight run, 7 December 2026)

**8l1 is stopped before the test origins are opened**, as the owner's instruction for the run requires when an element of the
pre-registration cannot be confirmed in the code. The check, element by element:

| Pre-registered element | Where | In the code |
|---|---|---|
| E1 frozen, verified against its manifest | ADR 0034 am. 5 | `tools/ml_backtest.sh` checks `MANIFEST.sha256` before loading: matches |
| Trial 21: 500 trees, 64 leaves, 40 per leaf, learning rate 0.0655, Tweedie power 1.86, seed 2026; maximum tree output 1 | am. 8, ML_REPORT 3.1 | `FastTreeSettings.Chosen`, `FastTreeModel.MaximumTreeOutput`: match |
| Every feature group of 8f2a | ML_REPORT 3.1 | `FastTreeSettings.Features = FeatureGroups.All`: matches |
| Validation origins 1–6, test origins 7–8, horizon 12 | 15.15 | `BacktestDesign.Weekly` (origins 64…92, validation 6): matches |
| Weeks 102–103 not scored (primary), and a sensitivity without the exclusion | am. 7 pt 3 | the mask: `EvaluationRun.UnscoredWeeks()` on E1's as-of date; without it: `RollingOrigin.Rescore` with every period scored: available |
| Clean weeks 96–101 for H1 | am. 7 pt 4 | `BacktestDesign.IsCleanTestPeriod` (unit-tested to 96–101) and `Rescore`: available |
| Test tables and H1/H2 grouped by the class as of origin 7; "no history" group apart | am. 7 R2 | `SeriesResult.ClassFor(OriginSet.Test)`: matches |
| Per-series choice on validation 1–6; class-best fallback as of origin 1 | am. 7 R2 | the training's choice: matches |
| Series without a scale left out | ML_REPORT 3.1 | RMSSE null for a constant history: matches |
| H2a's references −0.259 (intermittent), −0.018 (lumpy) | am. 8, ML_REPORT 3.1 | values to compare with; no code yet |
| **H1: "best single method per class" (validation) against the per-series choice; Δ₁ over all series; H1a per class; H1b on the ML-served series** | ML_REPORT 3.1 | **not built; the two choices below, answered by the owner on 7 December (amendment 9)** |
| **Paired bootstrap over series, 10,000 resamples, seed 2026, 95 % percentile interval; H2 on class-level absolute bias** | ML_REPORT 3.1 | **not built** (unambiguous, to be written in 8l1) |
| The test figures read once, for the final configuration | 15.17 | the CI summary shows validation only; no code reads test rows yet: matches |

**Two open choices, for the owner** (each can move H1, the primary result, so neither is taken without the owner):

1. **Which class decides a series' "best single method".** The best single method of a class is chosen on the validation
   origins, where amendment 7 R2 groups series by their class as of origin 1, but the test tables and H1 group them by their
   class as of origin 7. A series whose class changed between the two can take either class's method. *Proposed:* as of
   origin 1, the class under which the choice was made (the per-series choice's class fallback uses the same grouping),
   reported by the class as of origin 7.
2. **Whether H1's primary Δ₁ "over all series" includes the "no history" group** (no demand before origin 7). R2 keeps it in no
   class's figure; for a fallback it takes the best method across all classes. *Proposed:* H1 and H1b over the series that
   have a class as of origin 7, the "no history" group reported beside them with its count.

Nothing has read a test figure: E1's recorded results hold validation rows only, and no code reads the test rows. Once the
owner answers, 8l1 builds the evaluator (its tests on synthetic series), wires it into the E1 job, and runs it once.

**8m went ahead of 8l1** (independent of it, 13.x): the pipeline's gauges (`ForecastingMonitor`: time since the last
succeeded run and training, the newest run's outcome, the promoted classes), refreshed every 5 minutes while the service is
awake and by the training and run jobs before they exit; two alert rules in a new group (`ss-forecast-run-failed`,
`ss-forecast-run-missing`, which alerts on no data, because a silent service is the missing run's symptom); the dashboard
**SmartSpare forecasting**; the Terraform test counts 11 rules in 4 groups and 6 dashboards. Applying it to Grafana Cloud is
the owner's `tools/grafana-cloud.sh` (**needs the owner**).

**The owner's answers** (7 December 2026, before any test figure exists; ADR 0034 amendment 9, ML_REPORT 3.1):

1. **The best single method:** the class → method mapping chosen on validation as recorded (R2, classes as of origin 1),
   applied to each test series by its class as of origin 7, the same way serving classifies at run time (R3). Within each
   reported class every series is compared with that class's method. Series with no history at origin 7 use R2's "no history"
   rule. The proposal above (the method by the origin-1 class) is pre-registered as **one sensitivity analysis**, reported
   beside the primary.
2. **Δ₁ excludes the "no history" group;** the group is reported beside it with its count.

With both answered, every element of the table is decided; 8l1 builds the comparison and runs once.

**The owner's readings** (7 December 2026, after the evaluator was built, before any test figure exists; ADR 0034 amendment 9
point 4, ML_REPORT 3.1):

3. **H2** has three outcomes per judged class: supported if both 95 % intervals (against TSB and against SES) lie entirely below
   0; contradicted if any interval lies entirely above 0; otherwise inconclusive. The per-class verdicts and the overall one are
   reported (overall, as built: supported if supported in both judged classes, contradicted if contradicted in either, otherwise
   inconclusive; shown to the owner with the finished checklist and confirmed by the owner before the run, 15.41).
4. **The clean-weeks rule applies to H1, H1a and H1b.**

The evaluator is built (ML_REPORT 3.1 "As built"); the finished checklist goes to the owner, and the test origins are opened
only after the owner's go, once.

### 15.39 The overnight run confirmed (product owner, 7 December 2026)

1. **Every decision of the overnight report is confirmed:**
   - 8i: a cancelled transfer reopens its recommendation; a purchase with no supplier cannot be accepted (409); an override
     with the same quantity is refused;
   - 8j: the planning policy is edited on the overview; no train button (`Model.Manage` and the weekly job); the learning-curve
     and forecast-against-actual charts go to 8l1; scenario D prepares its proposal by SQL;
   - 8k1: autumn tillage covers shares and discs; showcase parts are every eighth part id in a seasonal category; the story
     pairs are chosen among the generated parts; the historic kit issues are balanced by one go-live correction per hub and
     part; the demo history is a new draw (E1 untouched);
   - 8k2: the pipeline runs in the single host (`--demo-pipeline`); T002 records each decision through the database function
     and applies what the consumers would; UC01 comes from CP-4821's harvest demand at Panevėžys against planner-set safety
     stocks (#456); T002 accepts only the KLP → PNV transfer of CP-4821; the SQL suite keeps its stand-in rows in F01;
   - 8m ahead of 8l2; the missing-run alert also fires on no data.
2. **#454 is approved:** an Azure job for the demo decisions, then the full Azure demo refresh before 10 December (the
   always-on review window).
3. **Coverage target: 77 % at the freeze.**
4. **Grafana Cloud:** the owner applies 8m's alert rules and dashboard together with the hourly uptime check.

### 15.40 The order of the remaining work (product owner, 7 December 2026)

1. **Order:** #454 (the Azure job for the demo decisions), then the full Azure demo refresh through the workflows from `main`
   (`run-job.yml`: `demo-refresh`, `inventory-demand-publish`, `forecasting-train`, `forecasting-forecast-run`,
   `demo-decisions`) with the screens checked for the new story, before 10 December; then 8l1, 8l2 and 8n with v0.8.0 if the
   exit criteria are met.
2. **8l1:** the pre-registration was checked against the code again at the start of the session (every existing element
   matches the table of 15.38; the H1 comparison, its sensitivity by the origin-1 class and the paired bootstrap are built in
   8l1). Before the run, the finished checklist goes to the owner, and the test origins are opened only on the owner's go,
   exactly once.
3. **#454 as built:** a manually triggered Container Apps job `demo-decisions` from the MigrationRunner image
   (`demo-decisions --confirm`, `SMARTSPARE_DEMO_ENVIRONMENT=true` on this job alone, the migrator's login, no broker or
   password secrets), beside `demo-refresh` in `infra/modules/apps.bicep`, and an option of `run-job.yml`; the five steps stay
   separate runs, so a failed step is seen and repeated on its own. The job is created by `images.yml` and `infra.yml`
   (`phase=apps`) at one commit, as in the first deployment.

### 15.41 The final test, run once (product owner, 7 December 2026)

1. **The go.** The owner gave the go after the finished checklist. Before the run, the owner also confirmed the overall H2 rule:
   supported only if both judged classes support it, contradicted if either contradicts it, otherwise inconclusive (ADR 0034
   amendment 9 point 4). The owner's rule for the run: one run from `main` as it was, nothing else merged until the results
   are recorded. A rerun on the same commit is allowed only if it fails for an infrastructure reason before any test figure
   exists; once a figure exists, there is no rerun.
2. **The run.** CI run 47865185043, started at 16:20 UTC on 7 December 2026 from `main` at `372e119` (`final_test=true`,
   `search=false`).
   - The E1 step reproduced every recorded validation figure exactly, then wrote `final-test.md` and `final-test.csv`.
     The artefact `ml-backtest` keeps them until 7 March 2027, and they are copied unchanged to
     `db/evaluation/E1/results/FinalTest`.
   - The run ended *cancelled*: the job reached its 45-minute limit in the smoke check that follows (F33). Test figures
     existed, so there was no rerun.
3. **The results**, recorded exactly as measured in ML_REPORT 7.1, ML_SUMMARY, ML_CRITERIA (Min 8, Max 9) and the CHANGELOG:
   - H1 (primary): inconclusive.
   - H1a: supported in intermittent, inconclusive in lumpy.
   - H1b: supported.
   - H2: contradicted in intermittent, supported in lumpy, so contradicted overall.
   - H2a: supported in both classes.
   - The sensitivity by the origin-1 class gives the same figures as the primary, since every class maps to the same method.
   - The framing of ML_REPORT 1.1 is unchanged: its figures are validation figures, and this run reproduced them exactly.
4. **Approved next** (owner, 7 December 2026): `forecasting-forecast-run`, and any job that runs a forecast, exits non-zero
   when its run ends Failed, with a test.
5. **Dependabot.** #465 (Aspire 17.0.1), #467 (xunit patch) and #469 (Playwright 1.65.2) wait until these results are recorded.
   Then they merge one at a time (rebased, full CI), after the results PR and before 8l2.
6. **For #444** (noted on the issue): `Directory.Packages.props` is in every service's deploy path filter, so a test-only or
   AppHost-only package bump redeploys all seven services. The deploy filters should follow each service's own resolved
   dependencies (its `packages.lock.json`) instead of the central version file.

### 15.42 After the final test's results (product owner, 7 December 2026)

1. **Results reviewed:** the run, the no-rerun decision and every verdict follow the pre-registration.
2. **The framing** (ML_REPORT 1.1, 15.21): the sentence on validation accuracy and bias is replaced by the owner's sentence with
   the test result; the old sentence stays in both histories with its date. Every number was checked against
   `db/evaluation/E1/results/FinalTest/final-test.csv` before it was written.
3. **A discussion of statistical support against practical size** in ML_REPORT 7.1, marked as interpretation: the relative
   size of each effect.
4. **F33 approved:** the backtest job's limit is 75 minutes on scheduled and manual runs (45 measured with the smoke check) and
   stays 45 on pull requests and pushes; fixed before the weekly run (#471).
5. **The model hash is part of E1's reproduction check.** `tools/ml_backtest.sh` compares `model.sha256` like every other
   recorded file. The recorded hash had been stale since 4 December (trial 1), and the job only printed a note.
6. **Order:** the forecast run's exit code with a test, then Dependabot #465, #467 and #469 one at a time, then the rest of 8l1
   (preprocessing impact, ethics note, charts, future work), 8l2 and 8n. Report when v0.8.0 is tagged or if anything stops.

### 15.43 CI speed-up now, and the order to v0.8.0 (product owner, 7 December 2026, evening)

**Measured over the last day** (the owner's figures, confirmed from the runs):
- Forecasting and Dependabot pull requests took 45–62 minutes per CI round.
- The hyperparameter search (17–62 min) was the long pole on almost every one of them.
- The backtest took 17–32 min on pull requests: the ablation (about 19 min) ran whenever a feature, preprocessing,
  `ml_backtest.sh`, `ci.yml` or `Directory.Packages.props` file changed, which every Dependabot PR does. Without it the job
  took 8 min (#473: 1.3 min building the database, 5.75 min for the test).

**This overrides 15.35 item 5 and the "after v0.8.0" part of 15.36** for these items: the CI speed-up comes before the rest
of 8l1. Correctness is never weakened to save time.

**PR 1:**
- **a. The hyperparameter search never runs on pull requests or pushes**, only nightly (the full suite, 02:30 UTC, instead of
  weekly) and on demand. Its required check keeps its name and is skipped. The reasoning:
  - the configuration is frozen (trial 21), so the search only reports;
  - the backtest's exact reproduction, now including the model hash (15.42), guards every PR that can change training.

  A release tag needs `tools/release-gate.sh`: a green nightly or manual run with the search on the tagged commit. Nightly and
  manual runs are no longer cancelled by a push to `main` (the concurrency group includes the event).
- **b. The backtest on pull requests.**
  - The ablation never runs on a PR (push, nightly and manual only). A PR that changes the recorded figures re-records them
    from a manual run on its branch.
  - **Parallel origins were tried and measured, then reverted (15.35 item 2b).** With the origins training at once on the
    runner's cores, each single-threaded and seeded, every figure and the model hash reproduced exactly. But the training took
    7.0 minutes, against a median of 6.0 (5.0–8.9) over 15 sequential CI runs, so there is no gain on the 4-vCPU runner.
  - Without the ablation the backtest job takes 8–10 minutes (#473: 8 min; this PR's first round: 10.4 min, 7.3 for the
    test).
- **c. Package bumps.**
  - `Directory.Packages.props` alone triggers only the build. A test project's lock file triggers the build and the tests
    (plus the E2E job for the E2E project), never the backtest, the search, the demo dataset or an image.
  - The deploy path filters no longer contain `Directory.Packages.props` (#444): a version change that reaches a service
    changes its projects' lock files (CI restores with `--locked-mode`), which lie inside its filters.
  - Dependabot opens one grouped NuGet pull request per week.

**PR 2** (right after):
- d. Integration tests sharded across 2–3 runners with the solution built once per run (15.35 items 3b–3c); no job above about
  6 minutes.
- e. Deploys wait for this commit's green CI on `main` instead of re-running the full gates (15.36 item a, #444).
- Report: before and after per CI round for a forecasting, a non-forecasting and a Dependabot pull request.

**PR 1 as merged (#474):** a forecasting-and-CI PR round took 14–16 minutes against 45–62 before. Every job ran but the search;
the backtest took 8.3–10.4 minutes.

**PR 2 as built:**
- **Rebalanced host tests.** The longest job was the integration tests (11 minutes): restore 17 s, build 1.5 min, and 8.6 min of
  host tests. Those ran as five collections competing for four cores, against 1–4 minutes for every other project. The host
  tests now run in six collections, each on its own copy of the template, balanced by measured duration (140–200 s of test
  time each).
- **Three shards from one build.**
  - A build job compiles the solution once and hands its `bin` and `obj` folders to three shard jobs, which run with
    `--no-build`.
  - Shards 1 and 2 run host collections 1–3 and 4–6. Shard 3 runs every other integration test, excluding exactly the
    namespace-qualified classes of shards 1 and 2, so a new class always runs (`tools/integration_shards.py`).
  - "Integration tests" keeps the required check's name and passes only if the build and every shard passed. The coverage
    report merges the three shards' results.
- **Deploys wait for CI** (#444 item a). A deploy no longer re-runs the gates: it waits up to 80 minutes for its commit's
  green CI run on `main` (`tools/wait-for-ci.sh`), then builds and deploys, and deploys nothing if that run failed or was
  cancelled.

**Then, in order:**
1. Dependabot #465, #467 and #469, one at a time, after PR 1 (so they no longer trigger the search and the redeploys).
   **Decided overnight, to be confirmed by the owner (8 December 2026):**
   - After PR 1 switched Dependabot to one grouped weekly PR, Dependabot closed #465, #467 and #469 and opened #476 with 12
     updates. Besides the three approved ones, #476 brings back the Microsoft.Extensions patch bumps and IdentityModel 8.25
     (closed on 7 December), and Quartz 3 -> 4 (a major version). Its CI was red on every job.
   - Chosen: one PR with exactly the three approved patch bumps (Aspire 17.0.1, xunit.runner.visualstudio 4.0.2 and
     xunit.v3.mtp-off 4.0.4, Playwright 1.65.2), with the lock files refreshed. It touches only test projects and the
     AppHost, so it runs the build, the tests and E2E, and deploys nothing.
   - #476 stays open, unmerged, for the owner.
   - Alternatives: merge #476 after fixing its lock files (it would take the unapproved bumps and a Quartz major); or wait
     for the owner.
2. **Before 10 December (the review window):**
   - The background wake-up of all services starts when the sign-in page opens, not only after sign-in (15.35 item 8).
   - Purchase orders re-measured with `cold-start.yml`.
   - An ADR 0009 amendment, since amendment 4 still says it is not done.
3. **Spare-part sales, stated**, folded into the next suitable PR (README Forecasting section, ML_REPORT 2, TRACEABILITY):
   - Sales are recorded in the dealer's ERP or POS. SmartSpare receives them as demand history (the `demandHistory` CSV
     import), and service issues come from service orders (`ISSUE_SERVICE`).
   - `ISSUE_SALE` exists as a movement type, but no API or screen records a single counter sale; the demo generator writes
     `ISSUE_SALE` directly. Checked against the BA scope.
   - Two issues: "Counter sale" (v0.9.0, with an estimate) and "Batch import of sales from an ERP API" (v0.11.0).
4. **The v0.10.0 milestone cleanup:**
   - close #85 and #56 with evidence links;
   - verify #48 on the real Azure ingress (rate limiting sees the client IP, not the ingress) and fix it if needed;
   - write #21 as a short provider-mapping section;
   - move #16, #82 and #23 to `future`, each with a one-line reason.

   **As done (8 December):**
   - #48 is verified behind the real ingress, in two halves:
     - From one machine, 62 requests to `/scalar`, each with its own forged `X-Forwarded-For`, were refused after the limit
       (61 answered, one 429), so a forged value cannot choose the partition.
     - `forwarded-headers.yml` (added here, run from `main` after the merge) exhausts a GitHub runner's partition. A request
       from the maintainer's machine in the same minute must still be answered, showing that the partition is the client
       and not the ingress. Its run and the result go on #48 before #48 and #85 are closed.
   - #21 is written as the provider-mapping section of `infra/README.md`. No module stores files, so no `IFileStorage`.
   - #56 is closed with its evidence; #85 closes with #48's result.
   - #16, #82 and #23 are moved to `future`.
5. **The rest of 8l1**, with the owner's answers:
   - **Cleaning steps are stated, not measured.** ML_REPORT 6 gives each step with its counts and why its effect on E1 is nil
     by construction: flagged exceptional demand was removed before E1's export; planned kits are 338 of 919,703 units
     (0.04 %); one demand-key row, no pooled group.
   - **Encoding and feature selection** are measured as ablation variants on validation, nightly and manual only.
   - **Descriptive figures.** The final run's recorded output holds only per-class aggregates (checked: `final-test.csv`, the
     `ml-backtest` artefact of run 47865185043), no per-series test forecasts. So the confusion matrix, forecast against actual
     and residuals use validation origins 5–6, labelled with their origins. The test origins stay opened exactly once
     (changes 15.6, 15.12 and 15.39).
   - Descriptive only: no verdict, nothing tuned.

   **Part A as built (#483):**
   - Encoding and feature selection are measured as variants on validation (`preprocessing.csv`, manual run 47948570195).
     Categorical splits lower the model's RMSSE by 0.4–0.8 % in every class; dropping the five lowest-importance features
     changes it by −0.4 % to +0.3 %. The frozen configuration does not change.
   - The descriptive figures come from validation origins 5–6 (`occurrence.csv`, `residuals.csv`, `weekly-totals.csv`) and
     are drawn as SVG with the learning curve (`tools/ml_figures.py`, checked in the docs step).
   - Not built: forecast against actual on the model screen (15.6). The figure is in the report, and the series screen shows
     history and forecast.

   **Part B as built:**
   - ML_REPORT 8 covers explainability at three levels, the data's bias and the rules of use; the model screen repeats the
     rules as a note (bUnit).
   - ML_REPORT 10 lists the future improvements.
   - ADR 0009 amendment 5 and the README record the cold start after the sign-in-page wake-up (run 47948656974): Purchase
     orders' first visit 26.2 s -> 2.8 s.
   - ML_CRITERIA: Min 8 and Max 6 are met; Max 9 waits only for the real-data comparison (8l2).
6. **8l2** (Car Parts): exceptional-demand cleaning measured on its real outliers if cheap, otherwise stated why not.

   **8l2 as decided and built (owner, 8 December 2026):**
   - **The E1 route:** the archive is committed (CC BY 4.0, checked on the Zenodo record) and run by the CI backtest job;
     storage, the carparts job and the evaluation endpoint are #485.
   - **The protocol** (ADR 0034 amendment 10) was committed and pushed in `a989238` before any code that could produce a
     figure.
   - **The first run** is CI run [47963025574](https://github.com/sgorgun/SmartSpare/actions/runs/47963025574), results recorded unchanged; later runs only reproduce.
   - **Results (ML_REPORT 7.2):**
     - FastTree is the best method on test in every class;
     - the gate promotes no class (+3.1 % intermittent, +4.6 % lumpy, smooth just under 10 %, −7.5 % erratic);
     - per-series choice: Δ₁ −0.0043 [−0.0065, −0.0020] overall (not robust to the missing-value treatment, 15.44);
     - the mean's bias pattern is E1's;
     - cleaning removes 171 months and moves RMSSE by less than 3 %.
   - **The owner's cross-check** (`carparts_analysis.py`) waits for the script.
7. **8n** and v0.8.0. Report when v0.8.0 is tagged, or if anything stops.

### 15.44 The morning review and the release (product owner, 8 December 2026)

1. **Exit criterion 5:** the cut is confirmed for v0.8.0. #488 moves to v0.9.0, rescoped as a 4-hour measurement: the time and
   peak memory of one forecast run on 20,000 synthetic SKUs, with no model or configuration change, recorded in ML_REPORT and
   TRACEABILITY. v0.8.0 is tagged on the latest `main` that passes `tools/release-gate.sh`.
2. **Overnight decisions confirmed:** #487 as one PR; the feature-selection variant (validation only, exploratory); reverting
   the parallel origins.
   - The Car Parts features (every group but the agricultural calendar) and the monthly US08 rule are confirmed on condition
     that both were in ADR 0034 amendment 10 before the first run. **Checked:** both are in the amendment as committed in
     `a989238` (2026-12-08 01:18:30 UTC, ancestor of the run's head `77c2f12`); run 47963025574 started at 01:29:50 UTC; the
     ADR has not changed since. No post-run deviation.
3. **Car Parts reporting** (text only, no figure re-run): ML_REPORT 7.2, ML_SUMMARY and the dataset card now say that the
   zero-filled sensitivity flips the sign on the clean months (+0.0091), so the advantage is not robust to the missing-value
   treatment. They also give the smooth class's improvement next to the gate and define the model share.
   - Smooth: `policy.csv` keeps four decimals (0.1000) and the run printed no more, so the report gives the bounds this
     implies: at least 9.995 % (the rounding) and below 10.000 % (the gate, which compares the unrounded RMSSEs, did not pass).
4. **Scheduled workflows** made robust to dropped schedule events: crons off the hour, idempotent repeats, a watchdog, the
   manual fallback documented (its own PR, before 10 December).
5. **The warm-up client** logs its expected failures at Warning, and the alert rules are checked against it.
   **As done:** the two warm-up clients' resilience pipelines (`warmup-standard`, `service-wake-up-standard`) log at
   Warning at most, through Polly's severity provider; every other pipeline keeps Error (`WarmupLoggingTests`, which fails
   without the rule). Checked: none of the 11 alert rules reads log levels; "Warm-up failed" counts the services still not
   ready at the end of a `/warmup` call, so a cold start that answers within the call fires nothing.
6. **Dependabot:** #490 merges after the tag if green. For #476: an ignore rule for Quartz major versions until after
   16 February 2027, #476 closed with the reason, a future issue "Quartz 4 migration".
   **As done:** `.github/dependabot.yml` ignores Quartz major versions, with a comment to remove the entry after
   16 February 2027; #476 closed with the reason; the future issue is #495. #490 was red on every job and is not merged: it
   also carries Quartz 4, `VersionOverride` entries in project files (against Central Package Management), IdentityModel
   8.25, and SonarAnalyzer 10.38, whose new rule S2365 fails the build. Dependabot regroups it without Quartz after this.
7. **Then stage 9** as proposed, tag v0.9.0 by 12 December; every stage 9 PR ships its own tests (coverage 77.1 %; the gate
   CI enforces is 74 % and rises to 77 at the freeze, corrected in STAGE_9_PLAN 7.1).

### 15.45 Handoff (8 December 2026, end of session)

**State.**
- `main` is at `3036e2e` (ci: give the backtest job 110 minutes on manual and scheduled runs). This handoff PR adds one docs
  commit on top.
- **v0.8.0 is released** on `3036e2e`: `tools/release-gate.sh` passed on manual CI run 48020850061 (green, with the
  hyperparameter search). #341 and #329 are closed, and the v0.8.0 milestone is closed (0 open, 58 closed).
- Unit coverage of business logic is 77.1 % (gate 74 %); 398 SQL assertions on `main`.
- **No open PR of mine and no running job of mine.** The only open PR is Dependabot's #497.
- **9b is not merged.** #501 and #502 were closed; the branch `feature/9b-kpi-dashboard-2` is kept. Its CI (run
  48037888483) is red because `GET /api/v1/reporting/kpis` answers 500. That one fault fails `KpiDashboardApiTests` (2),
  `EndpointSmokeTests` and `LayoutCheckTest`.
  - Locally, the database steps passed: build, check-model, database (400 assertions, including the two new T03 ones that
    call `mart.kpi_dashboard()`), schema-diff and upgrade, plus the seed-snapshot check. So the fault is most likely
    between the function and the handler: the `SqlQueryRaw<KpiRow>` mapping or the deserialization of the jsonb breakdown
    into `KpiPart`.
  - Start 9b by reproducing it with `KpiDashboardApiTests` locally (Docker).

**v0.9.0, in this order** (the owner, 8 December: #488 first; stage 9 issue #498):
1. **#488, NFR02 at 20,000 SKUs (9c):** the time and peak memory of one forecast run on 20,000 synthetic SKUs. No model or
   configuration change; a 4-hour box. The result goes in ML_REPORT and the TRACEABILITY row NFR02.
2. **9b, the KPI dashboard:** fix the 500 on the kept branch and open a new PR from it. STAGE_9_PLAN 1 describes it.
3. **#307 and #15's first half (9d):** the audit ledger screen, with the masked view moved to `mart`. #15's second half is
   closed as superseded by ADR 0034 (P4).
4. **#479, the counter sale (9e):** about 1.5 PR-days.
5. **9n:** documentation, CHANGELOG 0.9.0, `tools/release-gate.sh`, and the tag **v0.9.0 by 12 December**.
- Only if time is left: #58 (its Azure Redis half costs money and needs the owner) and the CSV export.
- #63: the coverage gate rises to 77 at the freeze (15 December), in 9n if the figure allows.
- The 10 December expert reviews keep priority over all of the above.

**Decided by the owner, still to carry out:**
- Every stage 9 PR ships its own tests (coverage 77.1 % against the gate of 77 at the freeze).
- #488 as the 4-hour measurement described above.
- Dependabot: merge a grouped PR only when it is green.

**Awaiting the owner:**
- **STAGE_9_PLAN section 7, P1–P5:**
  - P1: KPI-01 shown as "not measured";
  - P2: KPI-02 met when any class passes the gate;
  - P3: KPI-03 is the newest run's total time;
  - P4: #15's second half closed as superseded;
  - P5: the audit view's old name dropped, as a breaking change.
- **#497 (Dependabot NuGet group):** red, like #490. It adds `VersionOverride` to project files (against Central Package
  Management), brings back IdentityModel 8.25, and SonarAnalyzer 10.38 adds S2365 errors. Choose between my own PR that
  takes the bumps with those fixes, or waiting for Dependabot.
- **`DB_SCHEDULE_ENABLED`** (repository variable, cost and availability): the scheduled database stop is skipped until it
  is `true`.
- **`carparts_analysis.py`:** needed for the cross-check of the Car Parts figures (ADR 0034 amendment 10, point 6).
- **Screen checks on the live app:** the ethics note on the Models page (#484) and the services waking when the sign-in
  page opens (#478).

**Open findings:**
- F33–F37 are fixed and none is open on `main`.
- To watch:
  - tonight's nightly CI at **20:41 UTC** is the first one on the new schedule (F36);
  - `schedule-watchdog.yml` fails and notifies if it, Always on (first due 9 December 00:17) or a production cron job is
    late;
  - Always on must switch the gateway and Identity on for **10 December**; check the watchdog that morning, and if it is
    late, run `gh workflow run always-on.yml --ref main`.
