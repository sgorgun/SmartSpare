# Changelog

All notable changes to SmartSpare are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Versions follow the stages of the work plan
([ARCHITECTURE_DECISIONS.md, section 13](docs/architecture/ARCHITECTURE_DECISIONS.md#13-work-plan)).

## [Unreleased]

### Added

- **A proprietary licence** ([LICENSE.md](LICENSE.md)): all rights reserved. The source may be viewed, and built and run unmodified, only to
  evaluate the project for non-commercial purposes; any other use needs written permission.
- **Purchase recommendations accepted in batches** (#657, [guide](docs/guides/PURCHASE_RECOMMENDATIONS.md)):
  - The recommendations page filters by supplier and brand, says how many recommendations match, and accepts the chosen
    purchases or all that match after a confirmation with lines, suppliers, total cost in EUR and what is left out and why.
  - `POST /api/v1/forecasting/recommendations/accept-batch` accepts 1 to 100 purchases by the rules of the single decision, each in
    its own transaction; every item is answered, and the same request sent again orders nothing twice.
    `GET .../accept-batch/preview` says beforehand what a filter would accept.
  - A batch leaves out transfers and purchases without a supplier or without a known price in EUR.
  - `GET /api/v1/forecasting/recommendations` has the filter `supplierId`, the header `X-Total-Count` and the field `batchRefusal`.
  - KPI-04 is unchanged and counts every decision; its card also shows the individual decisions and the batches apart
    (`decisionModes`). Decisions made before this version count as individual.
- **The results of the inventory simulation** (#645, [SIMULATION_RESULTS.md](docs/ml/SIMULATION_RESULTS.md)): 280 runs on ten generated
  datasets, by the rules fixed before the first run.
  - KPI-01 is **not met**: a fill rate of 82.38 % with EUR 5.41 M of stock against a target of 92.0 %; today's rules 74.99 % with EUR 5.70 M.
  - KPI-05 is met at 7.44 % only when the parts still sell at another hub; when whole parts stop at every hub it is 26.43 %, **not met**.
  - The second condition of KPI-02 is **not met**: the served forecast is 1.98 points below the benchmark forecast.
  - The gate passed in 1 of 360 checks and the ML model made 0.002 % of the forecasts, so the result shows the planning rules,
    transfers and statistical forecasts, not the ML model.
  - The generated reports and the 280 results are committed in `docs/ml/simulation`; tests compare them with the document and the cards.
- **"Simulated" results on the KPI dashboard** (#645): the cards of KPI-01, KPI-02 and KPI-05 show them in a block of their own, apart
  from the live figures, with the 95 % interval, the stock value beside every fill rate and their own verdict. KPI-02 now says
  "Demo data" by the rule of KPI-04 and KPI-05. The card of `GET /api/v1/reporting/kpis` has a new optional field, `simulation`,
  and `qualifier` a new value, `Simulated`.
- **The inventory simulation** (part of #645): `tools/SmartSpare.Simulation` runs the approved protocol
  ([SIMULATION_PROTOCOL.md](docs/ml/SIMULATION_PROTOCOL.md)): the AS-IS rules against SmartSpare's production planning code on
  the same daily demand, with and without transfers. The manual workflow "Inventory simulation" runs the pilot or the full run.
  The ten datasets are fixed with their hashes ([SIMULATION_DATASETS.md](docs/ml/SIMULATION_DATASETS.md)), and the decision
  rules are coded and tested, before any result exists.
- **NFR01 is measured in Azure and met** (part of #308, [LOAD_TEST.md](docs/operations/LOAD_TEST.md)): 50 users for 10 minutes on
  20,032 parts, 25 December 2026.
  - 95th percentiles against 2,000 ms: catalogue search 302 ms, stock look-up 562 ms, engine-hours reading 250 ms, change of one part
    341 ms; 9,505 requests, no error.
  - Cold start at that size, separately: first page 30.7 s, sign-in 16.9 s.
  - Not measured: the time of a catalogue CSV upload, the other half of US03's limit.
  - The job that loaded the data ended as failed at its last step (see "Fixed"); the data was complete, but its data-quality check has
    no result.
- **The load test of NFR01** (part of #308): k6 with 50 concurrent users and
  the 95th percentile per request type (`tools/response-time.sh`, the manual workflow "Response time under load"), a
  read-only export of the demo's decisions before the data is replaced (`tools/demo_export.py`), and 20,000 SKUs for a single
  execution of the refresh job without changing the job ([LOAD_TEST.md](docs/operations/LOAD_TEST.md)).

### Breaking changes

- The stub endpoints `GET /api/{module}/ping` are gone (see "Removed"); a client that called them gets 404. Use
  `/health/live` or `/health/ready` for liveness.
- `GET /api/v1/reporting/kpis` no longer returns the status `NotMeasured` (#645). KPI-01 was the only card that had it; it now has the
  simulated figure with the status `NotMet` and the qualifier `Simulated`.

### Removed

- The stub endpoints `GET /api/{module}/ping` of all six modules (`Features/Ping`, from the stage 1 skeleton; expert
  review of the Backend criterion, #55). Nothing used them: the probes, `/warmup` and the cold-start wake-up call
  `/health/ready`, and the smoke tests now reach a real endpoint of each module. `/health/live` and `/health/ready` stay.
  The OpenAPI documents never listed them, so `docs/api/schemas` is unchanged.

### Security

- YamlDotNet 18.1.2 instead of 18.1.0 in the local AppHost (GHSA-r5w3-c3gf-w53h, transitive through Aspire); no deployed
  image contains the package (STAGE_10_PLAN R32).

### Changed

- **The pre-defence is on 9 January 2027 and the defence between 1 and 6 February 2027** (owner, 27 December 2026): the
  always-on windows are 8–9 January and 1–6 February, and the demo date checks use 9 January and 1 and 6 February.
- **Training, serving and run planning are separated from the database access** (part of #645): the calculations of
  `ModelTrainer`, `RunServing`, `ForecastComputation` and `RecommendationWriter` can be called on series in memory, so the
  inventory simulation runs the production code instead of a copy. No change in behaviour: E1's recorded figures and the
  model hash stay identical.
- **The KPI dashboard says what its verdicts rest on** (#649): next to "Target met" or "Target not met", KPI-04 and KPI-05
  say "Demo data" while the demo dataset is loaded, and KPI-03 says "Computing time only"; its basis text states that the
  planner's own work is not included. The database recognises the demo dataset by the fixed file hashes of its import
  batches (`mart.holds_demo_data`, `reporting/0014`), so an installation with real data shows no such label. The card of
  `GET /api/v1/reporting/kpis` has a new optional field, `qualifier`. Figures, targets and verdict rules are unchanged.
- **Three documents in line with the code** (646): DATABASE_DESIGN gives the figures, tables and relationships of the present
  schema (123 business tables, 102 foreign keys, 170 triggers, 209 routines, 414 assertions) instead of stage 2's, the
  traceability matrix is rechecked (35 BA requirements built, 14 partial with their open issues), and ADR 0015 records the
  technical grounds of the decision, its price and its limits. `tools/database_statistics.py` compares the quoted figures
  with the reference DDL and, in CI, with the built database; `TraceabilityTests` compares the summary with the rows.
  No application code changed.
- **The documents describe the system as it is, a microservice architecture** (#641): a gateway and six services, each
  service with its own schema, database login, image and deploy workflow, communicating by events through RabbitMQ and by
  internal HTTP. `SmartSpare.Host` is described as the local development and test process it is, the quick start shows
  `--topology services` first, ADR 0002 is marked as superseded by ADR 0015, and the solution diagram shows production.
  `tools/check_docs.py` keeps the wording. No code changed.
- **The spanned Surface Duo is hinge-aware** (Adaptive UI, #604's remaining maximum item): when the browser reports two
  viewport segments side by side (CSS Viewport Segments), the navigation fills the left screen and the page the right
  one, so nothing sits on the 34 px hinge; dialogs centre on the right screen. `AdaptiveUiTest` emulates the hinge and
  its new seam rule fails on any control or text in the gap; `ui-screenshots.yml` takes the spanned shots with the hinge.
- **The demo story's claims** (#558, owner's decisions of 11 and 12 December 2026, STAGE_10_PLAN 28–33): the production demo
  claims the pipeline and the gate's verdict; the claim that model-served series rise into their season is withdrawn and
  the seasonal showcase is shown in "Try a series", labelled "not promoted by the gate". `DemoStoryTests` checks the gate's
  verdict as reported and the showcase there (the comparison forecast higher in season for at least two thirds of the
  showcase series tried, a descriptive rule chosen after observation, decision 32), and the demo-dates job runs the same
  tests with the UC01 transfer on today, 3 January and 16 February 2027 at 200 and 2,000 SKUs (from Klaipėda at 2,000,
  from any donor below, decision 33). T001 counts Panevėžys' CP-4821 stock at 3 instead of 6 (stock
  only; no demand series or training input changes, E1 unchanged).
- **The UC01 transfer comes from Klaipėda on every date** (STAGE_10_PLAN R31): T001 sets the safety stock of CP-4821 at the
  five hubs outside the story to their whole stock of 3, "set by planner". Kaunas could have one unit to spare and gave it
  when Panevėžys lacked only one. Stock levels only; no demand series, training input, gate or E1 change.
- **Rendering** (#585): a recommendation card renders only when what it shows changed (`ShouldRender`, `@key`), so
  opening one explanation among 100 cards renders 1 card in 0.33 s instead of 100 in 2.8 s (bUnit); a model's series
  choices are virtualized (106 of 200 rows rendered); the drivers and the KPI cards' text are computed once.

- **Code splitting of the web client** (ADR 0037, #583; expert review of the Frontend criterion): each area
  (Inventory, Fleet, Procurement, Forecasting, Reporting, the audit ledger, Organisation) is its own Razor class library,
  loaded by `LazyAssemblyLoader` on its first route with a progress bar meanwhile; the shell and the new
  `SmartSpare.Web.Shared` load at start. The download at start falls from 4,013 to 3,843 KiB (Brotli); deep links and
  refreshes are prerendered as before.

- README starts with **Live system** and **CI/CD at a glance**: the public URL, what opens without signing in, reviewer
  access, the deployed version, and the pipeline from build to smoke test with links to the latest green runs (#579,
  expert review of the Backend criterion).
- The daily deploy runs on its own schedule, 17:43 UTC, behind a gate: it deploys only when main's post-merge CI on the
  commit is green and the schedule watchdog is green or explained, and otherwise skips with the reasons in its summary.
  Manual dispatch stays; the watchdog checks that the daily deploy ran (#576, owner's decision of 11 December 2026).

### Fixed

- **The alert "Weekly forecast run missing" no longer fires after a succeeded run** (#668, STAGE_10_PLAN R33): it took the
  largest age over every service version, so the last value of a replaced version kept it firing for up to 8 days. The rule and
  the dashboard panels "Since the last succeeded run" and "Since the last training" now count from the newest success or training
  that any version reported. The threshold (8 days) and the alert on missing data are unchanged. It takes effect with the
  owner's next Terraform apply of `infra/grafana`.
- **Findings of a walk through the live application** (part of #662):
  - Every page opens by its address and on F5. `/procurement` sent a signed-in user to the sign-in page, because a card called the API
    while the page was prerendered. A browser test now opens every page by its address.
  - An unknown address shows "This page doesn't exist." with status 404, and a page without permission says so; before, both showed a
    raw error. `/api` and `/bff` keep their ProblemDetails.
  - Edit, New, History and the confirmations of a list open in view with the focus on their heading, and lead back to the row.
  - The forecasting overview tells "no model trained" from "trained, none passed the gate", with a link to the models.
  - The series page and `GET /api/v1/forecasting/series` show a week without demand as 0, from the first week with demand to the last
    finished week. The forecasting input and the stored data are unchanged. The hub and the part are chosen by name.
  - Selects no longer show "0" before a choice, and the new-transfer form names everything missing at once.
  - Validation messages are plain sentences with the form's labels, in the forms and in the API ("Reason is required."). The error keys
    and codes are unchanged.
  - The hub and part filters of the recommendations apply while typing. While a new filter loads, nothing can be accepted, so a click
    never decides a card that was not on the screen.
  - Transfers are searched by number, part and hub (`search` on `GET /api/v1/inventory/transfers`).
  - Every page has the same header: the area's title, the tabs, the page's title, with one first-level heading. The catalogue,
    organisation and procurement pages had the tabs first.
  - Dates read "4 Feb 2027" and times "4 Feb 2027, 14:05" on every screen; "2/4/2027" could be read as 2 April. The values in a
    record's history follow it too. The API and the CSV files are unchanged.
  - Smaller fixes: labels of long values on phones (audit ledger), spaces on the import page, aligned fields on the roles page.
- **The demo refresh no longer fails on a large dataset** (part of #308): its data-quality check has its own time limit of 10 minutes
  instead of the driver's 30 seconds, which ended the load of 20,000 SKUs as failed after the data was committed.
- **`tools/demo_export.py` reads lists above 500 records in full** (part of #308): a full answer of the recommendations is read again
  per brand, and the number of decided recommendations is compared with KPI-04's. Before, such an export was reported as incomplete.
- **Spanned screenshots show the hinge layout** (#622, STAGE_10_PLAN R29): the production runs after #620's deploy took
  the Surface Duo spanned shots as one 1114 px screen, because `page.screenshot()` resets the device metrics and so
  drops the emulated hinge just before capturing. `tools/ui_screenshots.py` captures them through the DevTools session
  that holds the override, and fails a spanned shot unless the page sees two viewport segments before and after it.
- **A job's status poll survives a transient Azure error** (#619, STAGE_10_PLAN R28): `run-job.yml` and
  `tools/run-migration-job.sh` try a failed status read again and fail only after five failed reads in a row, so a single
  503 from the management API no longer fails a job (and a demo rebuild or a deploy's migrations) that succeeded.
- **A search is no longer dropped when the field is left early** (#608): typing in a list page's search box and
  pressing Tab or tapping elsewhere within the 400 ms debounce kept the text but left the list unfiltered. One shared
  search box (`SearchField`) on the stock, machines, employees, positions, users and catalogue pages now searches on
  leaving the field too, and never twice for the same text.
- **Touch targets and the on-screen keyboard** (#604): on touch screens every button, navigation link and field is at least 2.75rem (44 px) high; the viewport resizes with the keyboard, and a dialog on a short screen scrolls inside, so the engine-hours field stays visible in phone landscape. The recommendations status filter names each status in words instead of its resource key.
- **Signed-in pages faster on phones** (#582): the recommendations page renders its cards 24 at a time ("Show 24
  more") instead of up to 200 at once, which Lighthouse measured as a 22 s largest paint on an emulated phone; the
  API's JSON is compressed (Brotli or gzip, `/api` only; the pages and `/bff` stay uncompressed because they carry the
  antiforgery token).
- **Active series cut** (#599, STAGE_10_PLAN R26): production peaked at 12,353 of Grafana Cloud Free's 10,000. The
  services export only the metrics a dashboard or alert rule reads, with ten request-duration buckets and the five
  attributes the queries use; Blazor component, HTTP client, DNS, authentication, routing and runtime metrics stay in the
  process, and health probes are left out of the request metrics. Traces and logs are unchanged.
- MudBlazor's stylesheet (638 KiB) and script were served **uncompressed**, render-blocking: the static-assets manifest
  gives a package's fingerprinted routes no compressed variant. The pages reference them by their plain, compressed path
  (43 KiB), and `tools/static-assets-check.sh` checks every stylesheet and script after each gateway deploy (#584,
  STAGE_10_PLAN R21).

- Every 429 carries `Retry-After`, the services' too, and a module's rate limit ("try a series", the imports) counts per
  user in the single host as in the services: the limiter runs after authentication everywhere (#567).
- The paged lists of due maintenance, stock and positions end their order on a unique key (plan, part, position id),
  so a record never moves between pages when its sort values tie (#569).

- Archiving an employee without the body that carries the leaving date answers 400 (a validation problem naming
  `LeftOn`); it answered 500 (#570, STAGE_10_PLAN R19).

- The upgrade test builds the frozen v0.6.0 MigrationRunner without the NuGet audit: an advisory published after the
  release (Microsoft.Bcl.Cryptography 10.0.2, GHSA-jhxf-6qff-p2jg) failed its locked restore and turned main red on
  ef15d00. The working tree's runner, every image and the vulnerability gate keep the audit as an error
  (STAGE_10_PLAN R17).
- **Security:** every .NET 10 package moves from 10.0.15 to 10.0.16 and Microsoft.Bcl.Cryptography from 10.0.2 to
  10.0.16 (pinned directly, since Microsoft.IdentityModel.Tokens still asks for 10.0.2): the 10.0.16 security release
  published high advisories GHSA-jhxf-6qff-p2jg and GHSA-rqwp-67g9-2w53, and the vulnerability gate stopped main
  (STAGE_10_PLAN R15).
- The demo dataset no longer changes with the weekday: T001 draws the same 21 days of live counter sales for every series
  and keeps those before today, so the complete weeks the model trains on are identical on every day of a week, and
  `tools/demo_dates.sh` requires it on two dates of one ISO week (STAGE_10_PLAN R10, #528).
- The UC01 showcase (CP-4821 from Klaipėda to Panevėžys) no longer depends on the dataset size: in T001 the other five
  hubs keep CP-4821 at a planner's maximum of 3, so the engine sends them none, and the demo-dates job requires the
  transfer at 2,000 parts, the size the demo refresh loads (STAGE_10_PLAN R14). Stock side only: no series changes.

### Added

- **Protocol of the inventory simulation** (#645, `docs/ml/SIMULATION_PROTOCOL.md`): scenarios, dataset, measures, primary
  results, seeds and decision rules for KPI-01, KPI-05 and the second condition of KPI-02, fixed before the first full run.
- **Adaptive UI** (#604): the UI design specification `docs/ui/UI_DESIGN_SPECIFICATION.pdf`, generated by `tools/ui_spec.py` from the live component gallery (`/admin/components`, administrators only) and from screenshots of production on phone, tablet, desktop, a 2560 px screen and 200 % zoom, in light and dark (`ui-screenshots.yml`, `docs/ui/screenshots`); Playwright `AdaptiveUiTest` checks sideways scroll, overlaps, 44 px touch targets, 4.5:1 contrast, navigation, zoom, orientation and the on-screen keyboard on every main screen (FRONTEND.md 11). Rebuilt on 12 December 2026 from production at `9debec0f` with the foldables, ultrawide and 4K screens, the bottom navigation and the text size, and the final rubric mapping (35 pages; the foldables' row scaled to the page).
- **Caching** (ADR 0036, #58; expert review of the Backend criterion): HybridCache in every service, an in-memory L1 and
  Redis as L2 when `ConnectionStrings:redis` is set (the AppHost adds a Redis container in both local topologies;
  production runs L1 only). Cached: the catalogue lookups (cleared by tag on every create, update, archive, restore and
  import), the reference lists (1 h), the KPI figures (30 s) and a model version's series choices (cleared when a part or
  warehouse copy changes). Hit, miss and invalidation metrics (`smartspare.cache.requests`,
  `smartspare.cache.invalidations`) and a "Read cache" row on the SmartSpare overview dashboard.
- Record reads with an `ETag` say `Cache-Control: private, no-cache` and answer `If-None-Match` with the current version
  with **304 Not Modified** (ADR 0036; `docs/api/concepts/caching.md`).
- `docs/thesis/REVIEW_TABLES.md` (the backend and frontend criteria item by item) and `docs/architecture/CODE_DESIGN.md`
  (layers and SOLID with one real example each, #62).

- **Dark and light theme** (#587): a sun/moon toggle in the app bar, the system's `prefers-color-scheme` as the
  default, the choice kept in the browser; the dark palette meets WCAG AA contrast on every text and coloured surface
  (`ThemeContrastTests`, 23 pairs).

- **A .NET Web Worker** checks every catalogue CSV import before it is sent (ADR 0037, #586): records, quotes, the
  header's field count, empty or repeated codes and the row limit, in C# exported with `[JSExport]` and run in a module
  worker on the app's own runtime; the page shows the progress and the findings by line and does not upload a file the
  server could not read. 50,002 rows in 416 ms with the UI thread free.

- The API documentation moved to `docs/api/` after the expert review: an entry page, one reference page per OpenAPI
  document, concept pages, and the seven OpenAPI documents committed in `docs/api/schemas/` (`tools/export-openapi.sh`).
  CI fails when a committed document differs from the code (`ApiSpecificationFileTests`) and lints them with Redocly CLI
  (`tools/check.sh api-lint`, zero problems); the documents now declare the `session` and `antiforgery` security schemes
  and describe every tag (ADR 0019 amendment 2). `docs/architecture/API_DOCUMENTATION.md` points to the new place.
- A recorded request and response for every API operation, typical and error cases, in `docs/api/examples` and in the
  committed OpenAPI files: recorded from the tests by `ExchangeRecorder`, picked by `tools/api_examples.py`, never typed.
  `docs/api/guides` holds a getting-started guide and an integration tutorial that `IntegrationTutorialTests` runs.
  `tools/api_reference_check.py` keeps each reference row's statuses and codes in step with the documents and the code.
- The API concepts in `docs/api/concepts`, written from the code: an architecture overview, authentication and
  authorization in depth, pagination and sorting, every rate limit, idempotency and safe retries, the full error taxonomy
  with recovery steps, the versioning strategy, asynchronous operations and the events, with sequence diagrams; a
  best-practices guide; and the documentation strategy with its known gaps (#566–#570).
- `demand-copies` (MigrationRunner) and `demand-copies.yml`: how far Forecasting's demand copy is behind what Inventory
  published, per hub-week, with an optional wait for a complete copy (STAGE_10_PLAN R14). `run-migration-job.sh` runs a named
  runner command instead of `migrate`.
- `forecast-run-schedule.yml` pauses the weekly forecast run for the review window (once on 28 December) and resumes it.
- The recommendations page and `GET /api/v1/forecasting/recommendations` filter by hub code (`hub`) and a part number or
  description fragment (`search`), so a card can be found among the decided ones of earlier runs (#545).
- The reviewers' demo script (`docs/demo/DEMO_SCRIPT.md`) with `demo-walk.yml`, a read-only walk of every step on
  production as the step's demo user, and the thesis evidence index (`docs/thesis/EVIDENCE_INDEX.md`).
- The cloud screenshots: 33 redacted shots of the deployment, Grafana and the workflow runs in `docs/cloud/images`, linked
  from the README's cloud tables.

### Changed

- **OpenAPI documents declare what the API already answers** (descriptions only, no behaviour change): catalogue creates
  422 (`SS500`, `Database.ForeignKeyViolation`), creating a position 422 `SS500`, changing or archiving a built-in
  position 422 `Identity.PositionLocked`, deactivating or anonymising the last superadministrator 409, and the `reasons`
  member of an `SS501` ProblemDetails. The reference pages list `Fleet.CompletionHoursTooLow` under 400, where the code
  answers it (it said 422).
- The production parameters turn the broker metrics job on (`deployBrokerMetricsJob = true`), so the "Dead letters" and
  "Queued messages" alerts get data once the owner deploys it (finding R9, owner step O7).
- The broker metrics job runs in production (deployed 9 December): it is in SCHEDULES.md, checked by the schedule
  watchdog (1 h) and can be started by `run-job.yml`. The README lists 12 cron jobs.

### Fixed

- An outbox drain no longer returns while the host's background dispatcher is still delivering a batch: the demo pipeline's
  jobs could read incomplete event-fed copies, which made a demo-story test fail now and then (#528, finding R10).
- `tools/grafana-cloud.sh` keeps the Terraform provider in named Docker volumes; started from the Windows bind mount it
  timed out ("timeout while waiting for plugin to start"). Finding R8 is closed: 11 of 11 alert rules are live.
- An infrastructure deploy (`infra.yml`, phase "apps") keeps the deployed version: Bicep sets `SMARTSPARE_VERSION` and
  `SMARTSPARE_COMMIT` on every app, as the deploy workflows do; before, it would have removed them and `GET /bff/version`
  would have answered "development" (finding R11).
- The broker metrics job reads the management API at the broker's host when its management URL ends with the vhost, as
  the production secret does; it answered 404 and published no broker gauges (finding R12).
- A deploy workflow sets the telemetry label `service.version` of the app and its jobs to the deployed commit; it kept
  the commit of the last infrastructure deploy (#537).

## [0.9.0] - 2026-12-09

Stage 9: reporting, minimal ([STAGE_9_PLAN.md](docs/stage-9/STAGE_9_PLAN.md), exit criteria with evidence in section 6.1).
The KPI dashboard shows the BA's five KPIs against their targets, honestly where the data cannot say (KPI-01 not measured,
KPI-02 per demand class). The audit ledger can be browsed across records, and a counter sale is recorded through the stock
ledger, feeding the forecasts' demand. NFR02 was measured at 20,000 SKUs (17.4 s against 60 s under the current policy).
The stage's tables pass found three security gaps where the API checked a rule the database did not, and fixed them (R4,
R5, R7); four integrity gaps of the same kind remain for stage 11 (#520). The deploy policy for the review windows came in (one batched deploy a day, a deploy of every release, the deployed
version on `GET /bff/version`). The unit coverage figure and the release deploy run are in the release notes.

### Deprecated

- `audit.v_audit_log_masked` is now a deprecated alias of `mart.v_audit_log_masked` (9d, the owner's decision P5): the same
  columns and grants, kept until after 16 February 2027 and then dropped (#504). Not a breaking change.

### Breaking changes

- SQL (STAGE_9_PLAN 8 R7): `iam.app_user` checks every write by an application role. An account's employee and user name never
  change; a new account, activation and anonymisation need user administration; the password, security stamp and lockout
  change only on the session user's own row or with user administration (SS301). The API already required the same.
- SQL (STAGE_9_PLAN 8 R5): a direct insert into `inventory.transfer_order` or `procurement.purchase_order` by an application
  role needs `Inventory.Transfer.Create` or `Procurement.PurchaseOrder.Create` (SS301) and starts as a proposal, or as a draft
  created by the session's user; later states go through their functions, as the API already required.
- SQL (STAGE_9_PLAN 8 R4): `inventory.stock_movement` checks every direct insert by an application role. A stock
  adjustment (`ADJUSTMENT_IN`, `ADJUSTMENT_OUT`) needs `Inventory.Stock.Adjust` and write access to the hub (SS301,
  SS302), as the API already required; any other movement type is refused (SS301) and is posted only by its function.
  The table owner (the functions, migrations, T001) is unchanged.

### Added

- The counter sale (stage 9, PR 9e, #479; STAGE_9_PLAN 4): `POST /api/v1/inventory/sales` and a "Counter sale" form on the stock
  position page record an `ISSUE_SALE` with its receipt number through the stock ledger. It needs the new permission
  `Inventory.Sale.Record` (warehouse keepers and administrators, `identity/0035`) and the own hub, checked in the API and by
  `inventory.record_counter_sale` (`inventory/0046`, T03). The sale counts as demand: it reaches Forecasting's weekly demand
  copy, which the next forecast run reads. An end-to-end scenario follows it at three viewports (9e2): the keeper sells on a
  phone, the planner sees the movement on a tablet, the brand manager finds the position on a desktop.
- The audit ledger (stage 9, PR 9d, #307, UC08, US18; STAGE_9_PLAN 3): `GET /api/v1/reporting/audit` and the screen
  `/reporting/audit` browse the immutable audit trail across records, newest first: who (initials), when, what, each changed
  column from old to new, and the reason. Filters: table, record, login, operation and time range; keyset paging. The
  masked view moved to `mart.v_audit_log_masked` (#15's first half; the reporting role reads every column but the login),
  read through `mart.audit_ledger(...)`, the database twin of the existing permission `Audit.Log.View` (administrators and
  the sponsor).

- The KPI dashboard (stage 9, PR 9b, STAGE_9_PLAN 1): `GET /api/v1/reporting/kpis` and the screen `/reporting` show the BA's
  five KPIs, each with its figure, target, status (met, not met, no data yet, not measured, judged per class), what the
  figure rests on, its as-of time and a breakdown: KPI-02 from the newest training's gate on the served policy, shown per
  demand class as "N of M classes pass the 10 % gate" with no overall verdict; KPI-03 from the newest succeeded forecast
  run, named by its date and id; KPI-04 and KPI-05 from the marts' KPI views. KPI-01 needs the inventory simulation and is
  shown as not measured, with the reason (the owner's decisions P1–P3, STAGE_9_PLAN 7). The figures come from `mart.kpi_dashboard()`, the database twin of the new permission
  `Reporting.Kpi.View` (every planning role, `identity/0034`); the verdicts are the pure `KpiAssessment`. The Reporting menu
  entry, until now a placeholder for every user, shows only with the permission.

## [0.8.0] - 2026-12-08

Stage 8: demand forecasting and recommendations ([STAGE_8_PLAN.md](docs/stage-8/STAGE_8_PLAN.md), exit criteria with evidence
in section 13.3a). Forecasting reads only event-fed copies and a planning snapshot per run; one global FastTree model and eight
baselines are backtested on rolling origins, and a demand class serves the per-series choice only where the policy passes the
10 % gate. Forecast runs produce 12-week forecasts with intervals, safety stock and reorder points, and recommendations with
their four drivers, decided as events (UC01). The pre-registered final test ran once on the frozen dataset E1, and the frozen
pipeline was checked on the real Car Parts data ([ML_SUMMARY](docs/ml/ML_SUMMARY.md), [ML_REPORT](docs/ml/ML_REPORT.md)).
Unit coverage of business logic 77.1 %; 398 SQL assertions. Cut from the release: the 20,000-SKU measurement (NFR02), moved
to v0.9.0 as a 4-hour measurement (#488).

### Breaking changes

API changes an existing client must follow; each merge until the API expert review (2–10 December) adds its own.

- SQL (PR 8i, #14): `forecast.decide_recommendation` is removed; a decision goes through `POST /api/v1/forecasting/recommendations/{id}/accept|override|reject` and its database twin `forecast.record_recommendation_decision`, which also checks the brand scope. Approving and cancelling a transfer now write `TransferApproved` and `TransferCancelled` to Inventory's outbox. `inventory.transfer_order` gains `recommendation_id`.
- SQL (PR 8h): `forecast.fn_stock_position` is removed, and `forecast.v_recommendation_explained` is replaced by a local view with new columns (hub and part from Forecasting's copies, all four shares, the run's plan; `decided_by` as an id instead of `decided_by_user`, no `supplier_name` or `algorithm`). `forecast.recommendation.estimated_cost_eur` is nullable (a purchase whose price is unknown), and a purchase may have no supplier when `no_supplier` is set.
- SQL (PR 8g2b1): `forecast.forecast_run.model_version_id` is nullable. A run serves a version per demand class, so the column names one version of the training it served and stays empty until the run has computed.

### Added

- The release (STAGE_8_PLAN 15.44): the Car Parts reporting states plainly that the zero-filled sensitivity flips the sign of
  Δ₁ on the clean months, gives the smooth class's unrounded improvement next to the 10 % gate, and defines the model share
  and how it coexists with no promoted class (ML_REPORT 7.2, ML_SUMMARY, the dataset card; text only, no figure re-run). The
  owner confirmed that the Car Parts features and the monthly US08 rule were in ADR 0034 amendment 10 before the first run.
- Stage 8 documentation pass (PR 8n, #341): the DDL, data dictionary and ER diagrams regenerated (166 relations, 202 routines), ADR 0032 amendment 1 (the forecasting pipeline and the demo decisions after a refresh), TRACEABILITY (US07, US10, US13, US15 built; NFR02 partial with the 20,000-SKU measurement in #488, v0.9.0), BACKEND_REQUIREMENTS (the deployment rows done), README and ARCHITECTURE_DECISIONS for the state on main, and the exit criteria with evidence (STAGE_8_PLAN 13.3a).
- The real-data check on Car Parts (stage 8, PR 8l2, #356, STAGE_8_PLAN 15.10, ADR 0034 amendment 10): the public dataset (doi:10.5281/zenodo.4656022, CC BY 4.0) committed with its SHA-256, the frozen pipeline run monthly on it with a protocol fixed before the first run (`ExternalBacktest`, `tools/carparts_backtest.sh`, every figure reproduced in the backtest job), the zero-filled data and the US08 cleaning as sensitivities; results in ML_REPORT 7.2.
- The bias and ethical-use note (stage 8, the rest of 8l1, #339, STAGE_8_PLAN 15.3): ML_REPORT 8 (explainability at three levels, the data bias, the rules of use) and 10 (future improvements), and the note on the model screen. The sign-in-page wake-up measured (ADR 0009 amendment 5): Purchase orders' first visit 26.2 s -> 2.8 s.
- Preprocessing measured and the ML figures (stage 8, the rest of 8l1, #339, ML_REPORT 6, STAGE_8_PLAN 15.12, 15.6): encoding (categorical splits) and feature selection as validation variants in the push, nightly and manual backtest (`preprocessing.csv`); the cleaning steps stated with their counts; the confusion matrix of demand occurrence, the residuals and forecast against actual from validation origins 5-6, reproduced exactly; SVG charts with the learning curve in `docs/ml/figures` (`tools/ml_figures.py`, checked in the docs step).
- The services start waking when the sign-in page opens (ADR 0009 amendment 5, STAGE_8_PLAN 15.43): the BFF reports every `GET /bff/me`, the anonymous one too, to the gateway's once-a-minute wake-up, so the services start while the user types the password; a probe that only fetches the page wakes nothing. `cold-start.yml` mimics the app's `/bff/me` and the typing time (input `typing`).
- CI speed-up PR 2 (STAGE_8_PLAN 15.43): the integration tests run in three shards from one build (the host tests in six balanced collections; `tools/integration_shards.py`, shard 3 runs everything the first two do not name), and the deploy workflows wait for their commit's green CI on main (`tools/wait-for-ci.sh`) instead of re-running the gates (#444).
- CI speed-up (STAGE_8_PLAN 15.43): the hyperparameter search runs only nightly (the full suite, now nightly instead of weekly) and on demand, and a release needs `tools/release-gate.sh`; the ablation never runs on pull requests; a bump of test or AppHost packages runs only the build and tests and redeploys nothing (the deploy filters follow the lock files); one grouped Dependabot NuGet PR per week; nightly and manual runs are no longer cancelled by a push.
- `forecasting.forecast-run` and `forecasting.run-pending` fail (exit code 1) when a forecast run they executed ends Failed, naming the run and its error (STAGE_8_PLAN 15.41 item 4). Before, the Container Apps job and `--demo-pipeline` reported success after a failed run, which hid F29.
- E1's reproduction check compares the model hash too (STAGE_8_PLAN 15.42): the recorded hash had been stale since 4 December and the job only printed a note. The backtest job's limit is 75 minutes on scheduled and manual runs, which add the ablation and the demo smoke check (F33, #471).
- The pre-registered final test's results (stage 8, PR 8l1, #339, ML_REPORT 7.1): run once on E1's test origins 7–8 in CI run 47865185043. H1 inconclusive; H1a supported in intermittent and inconclusive in lumpy; H1b supported; H2 contradicted overall (contradicted in intermittent, supported in lumpy); H2a supported. The raw output is in `db/evaluation/E1/results/FinalTest`.
- Fleet and Forecasting wake on their event queues in Azure like Inventory (F29, STAGE_8_PLAN 12.1): a forecast run or a training that finds them at zero no longer waits for answers and copies nothing applies; a parked dead letter no longer keeps an app up.
- The forecast run's lease renewal connects with the configured connection string (F31): the heartbeat read the string back from its open connection, without the password, so a run longer than 30 s failed on a login that needs one. Every MigrationRunner command logs its start, end and failure for Grafana Cloud (F32); the full-size demo CI job also runs the forecasting pipeline and the demo decisions (F30).
- The pre-registered final test (stage 8, PR 8l1, #339, ML_REPORT 3.1, ADR 0034 amendments 7 and 9): H1 (per-series choice against the class's best single method, with H1a, H1b, the origin-1 sensitivity and the clean-weeks rule), H2 and H2a with a seeded paired bootstrap over series; the E1 backtest job opens the test origins only on a manual run from main with `final_test` and writes `final-test.md` and `final-test.csv`.
- An Azure job for the demo decisions (#454, STAGE_8_PLAN 15.39-15.40): `demo-decisions`, a manually triggered Container Apps job from the MigrationRunner image, run after the demo refresh and the forecasting pipeline so the live demo shows decided proposals; `run-job.yml` starts it.
- The forecasting screens (stage 8, PR 8j, STAGE_8_PLAN 9): `/forecasting` (the latest runs with their phase timings, Run now, the models per class, the planning policy with If-Match), `/forecasting/recommendations` (cards with the four drivers in numbers and words, Explain calculation, accept, override with a reason, reject, awaiting fulfilment), `/forecasting/models` (versions, the evaluation per method, Try a series with the model for comparison) and `/forecasting/series` (history, forecast and 80 % band as a chart with the table beside it). The lists behind them: `GET /api/v1/forecasting/runs`, `GET /api/v1/forecasting/recommendations`, `GET /api/v1/forecasting/series` and `GET /api/v1/forecasting/models/{id}/series`; the model details gain `GatePassed`. The Forecasting area in the menu now needs `Forecasting.Forecast.View` (every planning role, the sponsor included). E2E scenario D and layout-check entries at 390, 820 and 1280 px.
- Recommendation decisions as events (stage 8, PR 8i, #14, UC01, US13, KPI-04, STAGE_8_PLAN 6): accept, override (quantity and reason) or reject a recommendation with If-Match, brand-scoped in the API and the database. A transfer travels as `TransferRequested` to Inventory, which creates and approves it (`inventory.fulfil_transfer_request`) and answers `TransferApproved` or `TransferRejected`; a purchase travels as `PurchaseRequested` to Procurement, which drafts it into the supplier's order (`procurement.fulfil_purchase_request`, `procurement.purchase_request`) and answers `PurchaseRequestAnswered`. A refusal or a cancelled transfer returns the recommendation to open. The explanation gains the decision, its documents, "awaiting fulfilment" and the version. Broker subscriptions: 43 of 45. The services topology test runs the round trip over RabbitMQ.
- The recommendation engine (stage 8, PR 8h, US09, US10, US13, NFR08, STAGE_8_PLAN 5.3-5.4): every forecast run with a planning snapshot proposes transfers from hubs with surplus over routes of at most 24 hours (the cheapest donor that covers the shortage, else the largest and then the next) and purchases from the primary supplier for the rest (at least the MOQ, whole packs; a part without a supplier is flagged and kept), capped by a planner's maximum; each proposal stores its drivers (a)-(d), the shortage, the route or supplier terms, the cost and a transfer's saving against the purchase. A newer run expires the open proposals it supersedes. `GET /api/v1/forecasting/recommendations/{id}/explanation` explains a proposal from Forecasting's own data. `forecast.recommendation` gains `shortage_qty`, `transit_hours`, `moq`, `pack_size`, `unit_price_eur` and `no_supplier`; functions `forecast.expire_superseded_recommendations` and `forecast.clear_run_recommendations` (app_ml).
- "Try a series" (stage 8, PR 8g2d, STAGE_8_PLAN 15.11 and 15.36): `POST /api/v1/forecasting/predictions` forecasts a weekly demand history the user sends (1 to 260 weeks; optionally hub, category and lead time) 12 weeks ahead as its class serves (the class's best baseline, the class's choice only where the gate promoted it), with the 80 % interval and, with a lead time, the safety stock and reorder point; the model's forecast and the TSB + model mean are returned beside it for comparison. New permission `Forecasting.Prediction.Try` (administrators, planners; `identity/0033`). Each call is recorded in `forecast.prediction_try` through `forecast.record_prediction_try` (the DB twin) and kept 90 days (`forecast.purge_prediction_tries`, called by every forecast run). Body at most 64 KB, 10 calls a minute per user.
- The forecast run's input check, model fallback and inference (stage 8, PR 8g2c #443, STAGE_8_PLAN 15.4 and 15.8): a series with invalid or unknown input is skipped and listed in the new `forecast.run_issue` with a code; a missing or corrupt model file sends the model's series to their best baseline (`MODEL_UNAVAILABLE`); training and run write structured input and output log records (event ids 8001/8002, 8101/8102); the history features are built once per series and the model scores all rows in one batch, measured before and after in the CI backtest job.
- Forecast runs as asynchronous request-reply (stage 8, PR 8g2b2, ADR 0035): `POST /api/v1/forecasting/runs` (`Forecasting.Run.Start`, DB twin `forecast.start_forecast_run`) answers 202 with the run's address, `GET /api/v1/forecasting/runs/{id}` (`Forecasting.Forecast.View`) its state; one run per scope is pending or running (`uq_forecast_run_active`), a claim only one worker wins (`FOR UPDATE SKIP LOCKED`), a lease renewed by a heartbeat, a run interrupted three times fails. Jobs `forecasting.forecast-run` (Monday 05:00) and `forecasting.run-pending` (the module's trigger). `forecast.run_status` gains `pending`; `forecast_run` gains `scope`, `requested_at`, `lease_owner`, `lease_expires_at` and `attempts`.
- The forecast run's computation (stage 8, PR 8g2b1, STAGE_8_PLAN 5.1-5.2, 7): each series served as the gate decided, split to its parts by share, with the planning snapshot's maintenance, an 80 % interval, safety stock and reorder point; `forecast.demand_forecast` gains `base_qty`, `maintenance_qty`, `lower_qty` and `upper_qty` (nullable for the demo's synthetic rows), `forecast.series_plan` holds each hub x part's plan, and `forecast.forecast_run` gains `timings`, `series_count` and `planning_snapshot_id`. The training also stores σ per series and `forecast.interval_calibration`. The histogram `smartspare.forecast.run.duration` (per phase) and NFR02 at 2,000 SKUs in the CI backtest job.
- The gate judges what is served (stage 8, PR 8g2p, ADR 0034 amendment 6): each series chooses its method on validation origins 1-4 and that per-series policy is scored on origins 5-6 against the best of the BA's five there (10 % threshold); a class that passes serves each series' choice, one that fails serves each series' best baseline (`backtest_series.fallback_method`). `forecast.policy_gate` and `forecast.promote_policy` record and decide it; the standalone model's gate stays as information. The CI backtest reports the table (`policy.csv`, recorded with E1).
- The planning policy and the forecast permissions (stage 8, PR 8g2a, STAGE_8_PLAN 5.1 and 9): `GET` and `PUT /api/v1/forecasting/policy` (If-Match) read and change one audited record holding the service level (and its z), the review period and the forecast horizon; `forecast.planning_policy` refuses a write without `Forecasting.Policy.Edit` in the database too. New permissions `Forecasting.Forecast.View` (planning roles), `Forecasting.Run.Start` (planners, administrators) and `Forecasting.Policy.Edit` (administrators), granted by `identity/0032`.
- Experiment tracking (stage 8, PR 8f3 #390, STAGE_8_PLAN 15.2): every `forecasting.train` run is mirrored to MLflow 3.18 over its REST API (parameters, the reproducibility record and version ids as tags, scores per backtest set and per origin, ML share, grouped importance, `scores.json` and `importance.json`) where `Forecasting:Tracking:MlflowUrl` is set; the AppHost starts MLflow in both topologies. Without the setting nothing is recorded outside the database, and a tracking failure never fails the training.
- CI speed (stage 8, #388 and #389, STAGE_8_PLAN 15.20): the host tests run in four parallel collections, each on its own copy of a once-migrated, read-only template database; the database steps run in their own required job "Database checks". The integration job went from 15-18 to about 10-11 minutes.
- The frozen evaluation dataset E1 (stage 8, #378, ADR 0034 amendment 5, STAGE_8_PLAN 15.21): `db/evaluation/E1` holds the demand history every thesis figure comes from, with a SHA-256 manifest and a dataset card; `tools/ml_backtest.sh` refuses changed files and reproduces the stored results exactly.
- Grouped permutation importance (stage 8, PR 8g1b3, STAGE_8_PLAN 15.18): every training also shuffles whole feature groups (calendar, category, peer demand, seasonal and recent history) with one permutation each, listed in the CI backtest summary next to the per-feature table and the ablation (`importance-groups.csv`). The final configuration is fixed (`FastTreeSettings.Chosen`, every feature group of 8f2a); the installed base is recorded as future work, not built (15.19). Tests: a copy-leak guard fails the host integration run when a copy row or an undelivered catalogue event outlives its source (12.1 F6).
- CI: the hyperparameter search job runs only when the forecasting code or data change, weekly and on demand (STAGE_8_PLAN 15.19); a new job "Forecasting changes" decides, and a skipped search counts as passed.
- The maintenance backtest (stage 8, PR 8g1b2, STAGE_8_PLAN 2.3, 14.3): job `forecasting.maintenance-backtest` (on demand) asks for a backtest snapshot at each of the base's 8 rolling origins, so Fleet projects as of that origin, and scores the projection against the planned kits that followed with and without the attach rate (RMSSE, MASE, scaled bias; `forecast.maintenance_backtest` per origin, hub and variant, stored whatever the scores).
- The planning snapshot, maintenance side (stage 8, PR 8g1b1, STAGE_8_PLAN 2.3, 14.3): Fleet answers every active hub with `MaintenanceDemandCaptured`, the kits of every service its machines' plans are projected to fall due within the horizon (`MaintenanceProjection`, the first one equal to the due calculation), calibrated by the attach rate per brand × machine type (thin groups take the overall rate, capped at 1), and the unheld kits of open service orders; as of the snapshot's moment, so a backtest snapshot sees only what was known then. Forecasting keeps it per snapshot (`forecast.snapshot_maintenance_input`), and a run's snapshot now waits for Inventory and Fleet. Broker subscriptions: 37 of 45.
- The planning snapshot, stock side (stage 8, PR 8g1a2, STAGE_8_PLAN 2.2): Forecasting asks with `PlanningSnapshotRequested` (its first integration event) and Inventory answers every active hub with `StockPositionsCaptured` (position, in transit including expected receipts, the levels and the "set by planner" mark); `forecast.planning_snapshot` waits for every hub active at the request and times out after 10 minutes naming the missing ones; the positions are kept per snapshot in `forecast.snapshot_stock_input`, so a run uses its inputs as of the request (NFR08). Job `forecasting.planning-snapshot` (on demand) checks the path end to end. Broker subscriptions: 35 of 45.
- Stock levels "set by planner" (stage 8, PR 8g1a1, STAGE_8_PLAN 14.2): every save of the safety and maximum stock marks them with who and when (`inventory.warehouse_part.levels_set_by`/`levels_set_at`), so forecasting uses the planner's safety stock instead of its computed one; `POST /api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert` ("Revert to computed", `Inventory.Stock.EditLevels`, If-Match) clears the mark and keeps the stored levels. `StockPositionDetails` adds `LevelsSetByPlanner`, `LevelsSetBy` and `LevelsSetAt` (additive), and the stock position screen shows the mark and the revert. The database now requires `Inventory.Stock.EditLevels` for any change of the levels or the mark and stamps the mark from the session (`trg_warehouse_part_levels`; before, only the API checked it).
- Forecasting's weekly demand copy (stage 8, PR 8c1, ADR 0034): Inventory publishes the full demand of every hub × ISO week as `DemandWeekChanged` (job `inventory.demand-publish`, every 15 minutes; the first run fills the copy), split into sales, repairs and planned maintenance kits; Forecasting keeps `forecast.demand_week_copy`, newer revision wins. Flagged exceptional demand is left out.
- `ServiceOrderKitLine.PlannedQuantity` (additive and nullable; an older message reads as unknown and records nothing): the part of a completed service order line that the maintenance plan's kit prescribes, so planned kits stay out of the statistical series and repairs stay in (ADR 0034 amendment).
- Forecasting's demand-key and part copies (PR 8c2a, ADR 0034): `PartDemandKeysChanged` carries the catalogue's non-trivial demand keys (end of the supersession chain, then the interchangeability group) with a revision, published by `inventory.demand-publish` after any analogue write; `forecast.demand_key_copy` replaces the set only with a newer revision. `PartSnapshot.BrandId` (additive; an older message reads as null) feeds `forecast.part_snapshot`.
- Feature importance and the reproducibility record (PR 8f2b2, STAGE_8_PLAN 15.3 and 15.7): each training stores the permutation importance of every feature on the validation rows of each demand class (`forecast.feature_importance`) and records the git commit, the SHA-256 of the training data and the seed on `ml_model_version`; `GET /api/v1/forecasting/models/{id}` adds `Reproducibility` and `FeatureImportance` (additive); the CI backtest summary lists the importance.
- The hyperparameter search (PR 8f2b1, STAGE_8_PLAN 15.1): 24 seeded trials of the FastTree hyperparameters scored on the validation origins only, the chosen set and its learning curve per tree count, stored in `forecast.hyperparameter_search`, `forecast.hyperparameter_trial` and `forecast.learning_curve`; the job `forecasting.tune` runs it on demand and the new CI job "Hyperparameter search at 2,000 SKUs" reports it; the weekly training uses the chosen set.
- The evidence for the combination (PR 8f2a2, STAGE_8_PLAN 15.16): the CI backtest summary shows the share of series whose chosen method uses the model (alone or in the TSB + model mean) per class and in total, RMSSE and bias side by side per class and method, and marks classes under 30 series as small samples; `GET /api/v1/forecasting/models` adds `SeriesCount`, `MlShare` and `SmallSample`, and `GET …/models/{id}` adds `MethodChoices` (additive).
- Model features after the first backtest (PR 8f2a, STAGE_8_PLAN 15.15): `PartSnapshot.CategoryCode` on `PartCatalogChanged` (additive; an older message keeps the copied category) fills `forecast.part_snapshot.category_code`; the model reads the part category, the agricultural calendar of the target week (`ref.agro_calendar_week`: season phase, seasonal weight, weeks to the harvest) and the demand of the other series of the same hub and category; the mean of TSB and the model (`tsb_fasttree`) competes per series as one more method. The CI backtest job reports an ablation of the feature groups on the validation origins (`ablation.csv`). Existing copies get the category when `inventory.part-catalog-publish` runs once after the upgrade.
- The models API (PR 8f1c, ADR 0034 amendment 4): `GET /api/v1/forecasting/models`, `GET /api/v1/forecasting/models/{id}` (`Forecasting.Model.View`) and `POST …/models/{id}/pin` and `…/unpin` with a reason (`Forecasting.Model.Manage`, checked again by `forecast.set_model_pinned`, audited); the two permissions are new, with default grants. The forecasting jobs are documented in `docs/operations/FORECASTING_JOBS.md`.
- Training and evaluation (PR 8f1b, STAGE_8_PLAN 4.2): the weekly job `forecasting.train` backtests the eight baselines and the model on 8 rolling origins and registers the model per demand class with its validation and test figures (`benchmark_result.origin_set`, `bias`; `forecast.backtest_series`); `forecast_method` gains `naive`, `snaive` and `tsb`; `promote_model` now decides on the validation origins against the BA's five benchmarks. The full 2,000-SKU backtest is the CI job "Forecast backtest at 2,000 SKUs".
- The forecasting model (PR 8f1a, ADR 0034 amendment 4): ML.NET 6 in the Forecasting module, one global FastTree model with the Tweedie loss over leak-free direct multi-horizon features, trained single-threaded and seeded so the same data give the same model hash; trained models are stored in `forecast.ml_model_artifact` (never loaded if the hash fails) and `ml_model_version` gains a pinned flag.
- Exceptional demand (US08, #104, PR 8d): `GET /api/v1/inventory/exceptional-demand/candidates`, `GET /api/v1/inventory/exceptional-demand`, `POST …/flag` and `POST …/unflag` with the user's reason (`Inventory.Demand.Flag`, checked again by `inventory.flag_exceptional_demand` and the new `inventory.unflag_exceptional_demand`), and the Inventory screen "Exceptional demand". A flag leaves the line out of Forecasting's series within 15 minutes.
- Forecasting's warehouse and route copies and the primary supplier's order terms (PR 8c2b, ADR 0034): `WarehouseSnapshot.Routes` (additive; null when an event does not state them) carries each warehouse's active routes, sent by `inventory.demand-publish` after a route write and by `inventory.warehouse-catalog-publish`; `PrimarySupplierSnapshot` gains MOQ, pack size and the price in effect with its currency (additive), and `procurement.lead-time-publish` runs daily. `forecast.apply_primary_suppliers` takes the four new arrays. T001 fills Forecasting's catalogue copies.
- The planned-kit share of orders completed before PR 8c1 (PR 8c1b, ADR 0034 amendment 2): Fleet keeps it on the line (`fleet.service_order_line.qty_planned`, set at completion by a trigger and backfilled by the migration with the same rule); the manual job `fleet.planned-kit-publish` sends it to Inventory as `PlannedKitSharesStated`, and the affected demand weeks are republished. T001 records the demo shares.

### Changed

- Forecasting is monitored (stage 8, PR 8m): gauges of the time since the last succeeded run and training, the newest run's
  outcome and the promoted classes (`ForecastingMonitor`, refreshed by the service and by the training and run jobs), the
  dashboard **SmartSpare forecasting**, and two alert rules, "Forecast run failed" and "Weekly forecast run missing"
  (11 rules in 4 groups; `infra/observability/README.md`, FORECASTING_JOBS "Monitoring").
- "Load demo data" and the demo refresh compute the forecasting demo instead of loading it (stage 8, PR 8k2, STAGE_8_PLAN
  15.37): T001 holds no model, forecast or recommendation any more; after it, the single host runs the pipeline
  (`SmartSpare.Host --demo-pipeline`: `inventory.demand-publish`, `forecasting.train`, `forecasting.forecast-run`) and
  `MigrationRunner demo-decisions` runs `db/testdata/T002__demo_decisions.sql`, in which the demo users decide the real
  proposals through `forecast.record_recommendation_decision`. The single host gains `--job <name>`, which FORECASTING_JOBS
  documented but only the service images had (F27). The SQL test suite's stand-in rows moved to its own fixture,
  `db/tests/fixtures/F01_forecasting.sql`. `DemoStoryTests` checks the story on the pipeline's output.
- The demo dataset tells the forecasting story (stage 8, PR 8k1, STAGE_8_PLAN section 8): four seasonal profiles by part
  category with about 6 % showcase parts peaking at 3-5 times their base in their season; a CLAAS filter superseded 10 weeks
  before go-live by a new number (94 and 10 weeks of history); an OEM part and its Baltic AP aftermarket equivalent,
  interchangeable; 12 Lexion combines at Panevėžys reaching their 500 h service 2 to 6 weeks from today; and the ERP service
  history of the last 52 weeks with its kits issued as planned service demand. A guard fails the load unless the 12-week
  horizon from next Monday overlaps a seasonal peak or the cluster. The generated history is a new draw: the series, stock
  levels and synthetic recommendations differ from v0.7.0's (ids and codes of the named records do not).

### Fixed

- The single host's jobs connect as `smartspare_jobs` (STAGE_8_PLAN 12.1 F10, #395): before, they used the API login (`app_write` only), so the weekly `forecasting.train` and `forecasting.tune` failed in the AppHost when storing their results. Inside a job's scope the module contexts use `ConnectionStrings:smartspare-jobs`, which the AppHost sets; API requests keep `app_write` only, and the service images keep their own logins.
- The backtest job's limit on manual and scheduled runs is 110 minutes (STAGE_8_PLAN 12.1 F37): the v0.8.0 release run took
  over 75 minutes on a slower runner (E1's backtest 42.5 minutes instead of 32) and was cancelled in the smoke check.
- The gateway's warm-up no longer logs the expected refusals of sleeping services at Error (STAGE_8_PLAN 15.44 item 5): the
  resilience pipelines of the `/warmup` client and the session wake-up log them at Warning at most; every other client
  keeps the library's severities (`WarmupLoggingTests`). No alert rule reads log levels; "Warm-up failed" counts only the
  services still not ready at the end of a `/warmup` call.
- Scheduled work survives a dropped schedule event (#492, STAGE_8_PLAN 12.1 F36): every GitHub cron is off the top of the
  hour and, where the work allows, outside 00:00-08:00 UTC (the nightly CI at 20:41). Always on repeats six times a day, and
  the first success of a UTC day applies the setting, so a manual switch still holds until the next day. Warm-up runs twice
  a day, the maintenance runs twice a week, and the database stop is idempotent and repeated. `schedule-watchdog.yml`
  (`tools/schedule-watchdog.sh`), started by CI, Always on and Warm-up finishing on `main`, fails when a scheduled run or a
  production cron job has not succeeded within twice its gap and names the manual fallback; `run-job.yml` can start the
  outbox-retention jobs. [SCHEDULES.md](docs/operations/SCHEDULES.md) lists every schedule and fallback.

## [0.7.0] - 2026-12-01

Stage 7: master data, employee-derived authorization and procurement ([STAGE_7_PLAN.md](docs/stage-7/STAGE_7_PLAN.md)).
Rights come from employees, positions and assignments; every catalogue shares one master-data mechanism; purchase
orders are released by a configurable threshold with four-eyes approval, and goods receipts reach Inventory as an
event. Requirements are traced to code and tests.

### Added

- **People and rights** (ADR 0026, ADR 0028): employees and positions as the single source of rights; roles are data
  with a locked Administrator role, permissions in code, separation of duties and no self-granting; brand scope and hub
  access from responsible-employee assignments, projected into Identity from `ResponsibilitiesChanged`; a rights change
  or a leaving employee reaches open sessions within the 30-second session check, and sign-in is refused at once;
  employee anonymisation; endpoints and SQL functions check permissions, kept in parity by a test; the golden access
  matrix.
- **One master-data mechanism** (ADR 0025): search (trigram), filters, paging, If-Match, archive with guards that have a
  database twin, record history from the audit trail, CSV template, dry-run import with the 5 % gate, and export, for
  every catalogue: brands, manufacturers, parts, part analogues, warehouses, routes, adjustment reasons, suppliers,
  part suppliers and prices, customers, machine models, machines, service works, positions and employees.
- **Part analogues** (ADR 0027): typed links, interchangeability groups and supersession chains, with type, direction,
  uniqueness and acyclicity enforced in the database; the demand key for stage 8.
- **Event-fed copies** (ADR 0029): Fleet, Procurement and Identity keep read-only copies of warehouses, brands, parts and
  employees, written only by SECURITY DEFINER apply functions; Inventory keeps Fleet's hub references to guard the
  warehouse archive; refused events are parked and visible.
- **Supplier prices and lead times** (ADR 0030): an append-only price history in ISO 4217 currencies, one primary supplier
  per part, lead times copied to Forecasting; supplier contact persons masked as personal data.
- **Purchase orders**: drafts priced from the supplier's list and checked against its terms, release at submit at or
  below the currency's approval threshold, four-eyes approval above it within the brand scope, return to draft, export
  with the supplier's CSV file, cancel, refresh of prices; events with the order's full open state and revision feed
  Inventory's expected receipts.
- **Goods receipts** (ADR 0031): a final document posted by the keeper at the own hub, no over-receipt;
  `GoodsReceiptPosted` makes Inventory post one `RECEIPT_PO` per line.
- **Named customers with masking** (ADR 0033): companies by name, private farmers masked to code and initials without
  the personal-data permission, anonymisation on request.
- **Screens** for every catalogue, rights with their origin, purchase orders, goods receipts on a phone; three E2E
  scenarios with real users at three widths and a layout check.
- **Demo data** that loads on any date (checked in CI at 300 and 2,000 SKUs) and a demo refresh with today as "today"
  (ADR 0032).
- **Requirements and traceability**: `docs/requirements/REQUIREMENTS.md` (the BA verbatim with the decisions that changed
  it, and the stage 7 requirements) and `TRACEABILITY.md`, kept true by `TraceabilityTests`.
- **Operations**: the daily audit purge job `reporting.audit-purge` (180-day retention); metrics and dashboard panels
  for purchase orders, rights and catalogue imports.

### Breaking changes

API and SQL changes an existing client must follow.

- **Brand scope is checked in the database too** (#53). `inventory.approve_transfer`, `inventory.cancel_transfer`,
  `procurement.approve_purchase_order` and `procurement.cancel_purchase_order` refuse a caller without the action's
  "any brand" permission unless every line's brand is in the session's `app.brand_ids` (SS301, "Every part of the
  transfer must belong to one of your brands."). A SQL caller that impersonates a user must now set `app.brand_ids`, as
  the EF Core interceptor does from the `ss:brand` claims. The API is unchanged.

- **Purchase orders are released, not self-approved** (PR 7o1b, STAGE_7_PLAN 5.1 and 14.12). For SQL writers:
  - `procurement.submit_purchase_order` now decides and stores `approval_required` from the threshold of the order's
    currency (`procurement.approval_threshold`; no threshold means approval). An order at or below it is released at
    once (`approved`, `release_kind = AUTO_BELOW_THRESHOLD`, `released_by` = the submitter) with `approved_by` NULL. A
    following `approve_purchase_order` call on such an order is refused (SS300).
  - `approve_purchase_order` accepts only orders that require approval and refuses their author always, not only above
    EUR 5,000 (SS301). `ck_purchase_order_four_eyes` is now `approved_by IS NULL OR approved_by <> created_by`.
  - `ck_purchase_order_approved` requires `released_by`, `released_at` and `release_kind` on a released order, not
    `approved_by`. Readers of `approved_by` (e.g. `approved_by_user` in the Reporting overview) see NULL for an
    automatic release.

- **Purchase-order steps after submit** (PR 7o2, STAGE_7_PLAN 5.1 and 14.12).
  - `procurement.v_purchase_order_overview` is module-local (MODULE_MAPPING X14): `warehouse_code`, `created_by_user`,
    `approved_by_user` and the constant `requires_four_eyes` (above EUR 5,000) are gone; it returns `supplier_id`,
    `warehouse_id`, `created_by`, `approved_by`, `approval_required`, `release_kind`, `released_by` and `released_at`.
  - `procurement.export_purchase_order` refuses an order that is not released with the API's sentence (SS300); a released
    order may return to draft through `procurement.return_purchase_order_to_draft(id, reason)`, which clears the
    approval, the release and `approval_required`, so a resubmission decides the threshold again.
  - The API adds `approve`, `return-to-draft`, `export`, `cancel` and `refresh-prices`; each needs If-Match with the
    `version` now returned on every purchase order (missing: 400 `Procurement.VersionRequired`, stale: 409).
    `PurchaseOrderDetails` gains `allowedActions` and `priceChanges`. Additive for existing clients.

- **Received goods are never undone** (PR 7p1, STAGE_7_PLAN 14.14).
  - `procurement.return_purchase_order_to_draft` and `POST .../return-to-draft` refuse an order with any receipt (SS300).
  - `procurement.cancel_purchase_order` and `POST .../cancel` now accept a partially received order. The cancellation
    closes the remaining quantities and keeps what was received; a received or cancelled order is refused (SS300). The
    old refusal of any order with receipts is gone.
  - `procurement.purchase_order.revision` is new. A trigger raises it on every status change, and writes never set it.

- **In-transit purchases come from Inventory's expected receipts** (PR 7p2, MODULE_MAPPING X13).
  - `inventory.fn_in_transit_qty`, `inventory.v_in_transit` and `v_stock_overview` read `inventory.expected_receipt`, no
    longer `procurement.purchase_order`. A SQL writer that releases an order directly must call
    `inventory.apply_purchase_order_released` as the consumer does, or the order is not in transit.
  - A hub with open expected receipts cannot be archived (SS501, "N open purchase order(s) expected here").

- **Goods receipts are documents** (PR 7q1, ADR 0031).
  - `procurement.receive_purchase_order_line` is dropped. Goods are received with
    `procurement.post_goods_receipt(supplier, hub, delivery note, order lines, quantities)`, the only write path of
    `procurement.goods_receipt`. It needs the Receive permission and the hub, refuses an over-receipt (SS403, no
    tolerance) and refuses an order that is not released (SS300).
  - A posted receipt is final (SS503). Correct a wrong one with a stock adjustment, reason `GOODS_RECEIPT_ERROR`.
  - Every receipt raises the order's revision, also when the order stays partially received.
  - `trg_po_revision` accepts an explicit raise, always by exactly one.

- **Received stock is posted by Inventory** (PR 7q2, ADR 0031, MODULE_MAPPING X12).
  - `procurement.post_goods_receipt` no longer writes `inventory.stock_movement`.
  - Inventory posts one `RECEIPT_PO` per receipt line from `GoodsReceiptPosted` (`inventory.post_goods_receipt`, keyed by
    `inventory.goods_receipt_posting`), with the receipt number as `external_doc_ref`.
  - A SQL writer that posts a receipt directly must call `inventory.post_goods_receipt` as the consumer does, or the
    stock does not move.
  - Lines change only in a draft (SS300, formerly also while pending approval). The SS300, SS400, SS401 and SS402
    messages are the API's sentences; SS400 names the nearest valid quantity in the message instead of the hint.
  - Existing orders were backfilled: one an author approved at or below EUR 5,000 became an automatic release, and any
    other approved order a release by approval.

  The API gains the purchase-order endpoints (additive).

- **Service orders refuse inactive parts with SS500, and the database refuses decommissioned machines** (PR 7n1b,
  STAGE_7_PLAN 4.1, 14.10). `POST /api/v1/fleet/service-orders` and `PUT /api/v1/fleet/service-orders/{id}/lines`
  answer `422 SS500` naming the part ("The part RE504836 is archived and cannot be chosen.") for a part that Fleet's
  catalogue copy marks inactive; it was `422 Fleet.UnknownPart`, which now means only a part the copy does not know.
  An archived service work is named too ("The service work INSP-PRESEASON is archived and cannot be chosen."), and an
  archived customer is refused with SS500. SQL writers of `fleet.service_order` that are not the table owner get SS102
  for a decommissioned machine (only the API refused it before) and SS500 for an archived customer; writers of
  `fleet.service_order_line` get SS500 for an inactive part. Parts already on an order stay.
- **Transfers and stock adjustments refuse archived references with SS500** (PR 7n1a, STAGE_7_PLAN 4.1).
  `POST /api/v1/inventory/transfers` answers `422 SS500` for an archived source or destination hub and for an archived
  part on a line; an archived part was `422 Inventory.UnknownPart` before, which now means only a part that does not
  exist. `POST /api/v1/inventory/stock-adjustments` answers `422 SS500` for an archived hub or part too (an archived
  reason already did). The detail names the record ("The part AL38025 is archived and cannot be chosen."). SQL writers
  of `inventory.transfer_order`, `inventory.transfer_order_line` and adjustment rows of `inventory.stock_movement` get
  the same SS500 and sentence from the new triggers. Only new writes are checked: an open transfer keeps its references.

- **`fleet.maintenance_plan_part` is a view** (PR 7m2, STAGE_7_PLAN 4.3). It keeps its name and columns and sums the
  standard kits of the plan's service works (`fleet.maintenance_plan_work`, `fleet.service_work_part`). `app_write` can no
  longer insert, change or delete plan kit rows; plans stay reference data maintained by migrations and the demo data,
  whose inserts into the view an INSTEAD OF trigger adds to the plan's own work. The API is unchanged except for additive
  fields (`works`, `totalNormHours`, `normHoursReview`).

- **The part search endpoint is removed** (PR 7i1a, #214). `GET /api/v1/inventory/parts` is now the parts catalogue list
  of the shared master-data mechanism (ADR 0025), at the same URL. Its rows are `PartDto` instead of `PartSummary`: the
  former fields keep their names, and the reference ids and codes, the manufacturer, `isArchived` and `version` are added.
  It also accepts `archived` and `sort`.
- **Paging errors of the parts list** are `400 Catalog.InvalidPaging` instead of a validation problem with the `Page` or
  `PageSize` field, like every catalogue list.
- **Parts import:** a row whose brand is archived is reported as an unknown brand (`UNKNOWN_REF` on `brand_code`, message
  "Unknown, archived or missing brand") and is counted by the 5 % gate, instead of being loaded.
- **Part archive state:** `catalog.part.is_active` is replaced by `is_archived`, `archived_at` and `archived_by`. In the API,
  `PartDetails.isActive` stays (it is `NOT is_archived`); SQL readers of `is_active` must switch.
- **Part analogues** (PR 7i2a, ADR 0027): `catalog.part_analogue` has a surrogate `id` instead of the key
  (`part_id`, `analogue_part_id`) and a required `link_type` (`interchangeable` | `supersedes`). Existing links became
  supersessions. SQL writers must give the type; one link per pair, one successor per part and no supersession cycle are
  enforced (SS502). There was no analogue API before, so no HTTP client breaks.
- **Archived hubs in Fleet** (PR 7j1, ADR 0029): Fleet keeps a read-only copy of the warehouses, and SQL writers of
  `fleet.service_order` and `fleet.machine` get SS500 for a new service order at a hub that the copy marks archived, or a
  machine created with or moved to such a home hub. `POST /api/v1/fleet/service-orders` answers the same with
  `422 SS500`. No hub can be archived before PR 7j2, so no existing client is affected yet.
- **The warehouse list is a catalogue** (PR 7j2a). `GET /api/v1/inventory/warehouses` is now the paged list of the shared
  master-data mechanism: `PagedResponse<WarehouseDto>`, sorted by code, without archived warehouses unless `archived` asks
  for them, instead of an array of `WarehouseResponse` (removed). The former fields keep their names (`isActive` is
  `NOT isArchived`); `address`, the coordinates, `isArchived` and `version` are added.
- **Warehouse archive state and code in SQL:** `inventory.warehouse.is_active` is replaced by `is_archived`, `archived_at`
  and `archived_by`. No application role may update `code` any more (42501), and archiving a warehouse in use is refused
  (SS501 with the reasons).
- **Transport routes in SQL** (PR 7j2b): `inventory.warehouse_route` has archive columns; no application role may update its
  pair any more (42501); a route with an open transfer in its direction can be neither changed nor archived (SS501); a new
  transfer on an archived route is refused (SS500, also `422 SS500` from `POST /api/v1/inventory/transfers`).
- **Supplier prices in SQL** (PR 7k1, ADR 0030): `procurement.supplier_price.valid_during` and its EXCLUDE constraint are
  replaced by `valid_from` (unique per supplier-part) and a required `currency_code` (ISO 4217, `ref.currency`). Prices
  are never updated and a price in effect is never deleted (SS503); use `procurement.price_at(supplier_part_id, date)`.
  A purchase-order line takes a default price only in the order's currency (SS402 otherwise).
- **Suppliers in SQL** (PR 7k2, ADR 0030): `procurement.supplier.is_active` is replaced by `is_archived`, `archived_at`
  and `archived_by`; the unique constraints `uq_supplier_code` and `uq_supplier_name` become unique indexes. Writing a
  supplier or a supplier contact as an application user needs `Procurement.Supplier.Create`, `.Edit` or `.Archive`
  (SS301), and archiving a supplier with open purchase orders or that is the primary supplier of an active part is
  refused (SS501). New endpoints under `/api/v1/procurement/suppliers` (catalogue and contacts).
- **Catalogue writes checked by the database** (#232): inserting, changing, deleting or archiving a row of
  `inventory.adjustment_reason`, `catalog.brand`, `catalog.manufacturer`, `catalog.part`, `inventory.warehouse`,
  `inventory.warehouse_route`, `iam.position`, `iam.position_role`, `iam.employee`, `iam.role`, `iam.role_permission`,
  `procurement.supplier` or `procurement.supplier_contact` needs the endpoint's permission in the session
  (`app.user_permissions`), otherwise SS301; a session without an application user is refused too. Only the table owner
  is exempt. `POST /api/v1/inventory/imports` for the parts catalogue now also needs `Inventory.Part.Create` and `.Edit`.
- **Part suppliers and prices in SQL** (PR 7k3a, ADR 0030): `procurement.supplier_part` gains `is_archived`,
  `archived_at` and `archived_by`; `uq_supplier_part_preferred` now covers `is_preferred AND NOT is_archived`, and an
  archived part supplier is never preferred. A new or preferred part supplier of an archived supplier or part, and a
  purchase-order line or new price on an archived part supplier, are refused (SS500); archiving a part supplier on open
  purchase-order lines is refused (SS501); an application user's new price never starts before today (SS503). New
  endpoints for part suppliers and prices under `/api/v1/procurement`.
- **Personal data hidden from `app_read` in SQL** (security fix after PR 7l1a, STAGE_7_PLAN 12.1): the reporting role
  can no longer read `display_name` of `inventory.employee_snapshot`, `procurement.employee_snapshot` and
  `fleet.employee_snapshot`, nor the name, job title, e-mail, phone and note of `procurement.supplier_contact` (42501).
  `app_ml` lost its own grant on the two older copies. Supplier contacts are readable masked through the new
  `procurement.v_supplier_contact_masked`. The application logins read everything as before.
- **One masking rule** (PR 7l1c, STAGE_7_PLAN 14.7):
  - `util.mask_name` now gives initials ("J. P." instead of "J. P***"), and `util.mask_email` and `util.mask_phone` return
    NULL (fully hidden). Every masked view follows: `iam.v_employee_masked`, `iam.v_app_user_masked`,
    `audit.v_audit_log_masked`, `procurement.v_supplier_contact_masked` and `fleet.v_customer`.
  - Customers: a company's name is no longer masked; a private farmer's is "CUST-000142 · J. P." in the API, the CSV export
    and `fleet.v_customer`.
  - Supplier contacts are masked (initials; job title, e-mail, phone and note hidden; `masked` true) without the new
    `Procurement.Supplier.ViewPersonalData`. Adding or changing a contact needs it too (403 `Catalog.PersonalDataRequired`;
    SS301 in the database).
- **Parts history** (after #252): `GET /api/v1/inventory/parts/{id}/history` answered 500 since PR 7i1 and now
  answers (`catalog.part` added to `audit.history_table`).
- **Customer CSV** (PR 7l1c): the column `region_warehouse_id` is replaced by `region_warehouse_code`; an unknown code is
  an UNKNOWN_REF row error.
- **Customers in SQL** (PR 7l1b, STAGE_7_PLAN 3.5 and 14.5): `fleet.customer.is_active` is replaced by `is_archived`,
  `archived_at` and `archived_by`; `name` (required) and `kind` (`company` | `individual`, default `company`) are added.
  SQL writers must give a name. The reporting role no longer reads `fleet.customer` whole: it reads every column but
  `name` and `erp_ref_hash`, or `fleet.v_customer` with the name masked. Writes need the customer permissions and
  `Fleet.Customer.ViewPersonalData` (SS301; archiving needs only `Fleet.Customer.Archive`); no application role may
  update `customer_code` (42501); an archived regional hub is refused (SS500), archiving a customer with active machines
  too (SS501), an anonymised customer is never changed (SS503), and `fleet.anonymise_customer` refuses a company (new
  `SS504`, a personal-data rule). New endpoints under `/api/v1/fleet/customers`.
- **Machine models in SQL** (PR 7l2a, STAGE_7_PLAN 3.5): `fleet.machine_model` gains `code` (unique; derived from the
  brand and the model name when a SQL writer gives none), the archive columns and `created_at`/`updated_at`; the unique
  constraint `uq_machine_model_brand_name` became a unique index of the same name. Writes need the
  `Fleet.MachineModel.*` permissions (SS301); an archived brand is refused (SS500) and archiving a model that machines
  use too (SS501). New endpoints under `/api/v1/fleet/machine-models`.
- **Machines in SQL** (PR 7l2b, STAGE_7_PLAN 3.5, ADR 0025 amendment): `fleet.machine` gains `name` (model and year, set by
  a trigger), `fleet_label` (unique per customer) and the archive columns, with `is_archived = (status = 'decommissioned')`
  enforced; archiving sets `decommissioned` and restoring `active`. An inactive machine now accepts readings (SS102 only
  for a decommissioned one), and `fleet.fn_maintenance_due` and `fleet.v_machine_maintenance_status` (new last column
  `machine_status`) cover inactive machines. Writes need the `Fleet.Machine.*` permissions (SS301); no application role
  may update `vin` or `name` (42501); an archived model or customer is refused (SS500) and decommissioning a machine with
  open service orders too (SS501). `fleet.customer_archive_reasons` counts every machine in service ("machine(s) in
  service"). In the API: the due list includes inactive machines (`machineInactive`), and `MachineSummary`,
  `MachineDetails` and `DueMaintenanceRow` gain fields; new write endpoints under `/api/v1/fleet/machines`.

### Changed

- Schedule (final, 27 November 2026; ARCHITECTURE_DECISIONS §13): stage 7 28 November – 6 December (released early, 1 December), stage 8 7–11 December, stage 9 12 December, stage 10 13–14 December, code freeze 15 December; application, thesis and presentation ready by 23 December, pre-defence on 3 January 2027.
- The unit-coverage gate rises from 71 % to 74 % (75.0 % reached at the end of stage 7; STAGE_7_PLAN 12.3).
- Heavy checks (integration tests, the database steps) run in CI; local runs keep to build, unit tests and format (STAGE_7_PLAN 14.21).
- The architecture tests also run in Debug, where the compiler emits different IL (`tools/check.sh architecture-debug`,
  closes [#125]).
- The schema diff against the V016 baseline is a CI gate (`tools/check.sh schema-diff`, closes [#126]).
- An architecture test keeps Quartz in the single host only, so scheduled jobs never run twice in the services topology.

### Fixed

- A drafted service order lists its kit lines in part order and its works in service-work order
  (`fleet.create_service_order_draft`, `fleet/0024`); before, the order followed the query plan and could change
  between databases with the same data.
- The end-to-end suite failed with "Too many attempts" when it ran fast: its browsers sign in about 14 times from one
  loopback address, over the sign-in limit of 10 a minute per IP. The limit is now the setting `Bff:LoginRateLimit`
  (production default unchanged: 10 a minute), and the end-to-end host raises it.
- Archiving a brand or manufacturer that is still in use is refused by the database too (`inventory/0038`); before, only the API refused ([#315]).
- The audit trail is purged after 180 days by the daily job `reporting.audit-purge`; the procedure existed but nothing ran it, and it runs as its owner with a 180-day minimum (`platform/0015`, [#316]).
- Every operation of the procurement and identity OpenAPI documents has its examples and parameter descriptions; the demo data fills supplier contacts and `mart.v_data_quality` checks primary suppliers and analogue rules ([#317]).
- Exporting a purchase order produces the supplier's CSV file; before, it only changed the status ([#304]).
- The transfer action buttons name their action and transfer for screen readers.

### Deferred

Gaps the requirements traceability found, placed by the product owner (STAGE_7_PLAN 14.20): stage 8 [#305], [#306]; stage 9 [#307]; stage 11 [#308]–[#314] (load test, ZAP scan, availability and restore drill, maintenance plan editing, keeper notification, number format and time zone, contrast check). Purchase orders as JSON and PDF [#302] and permission display names [#256] are `future`.

## [0.6.0] - 2026-11-27

Stage 6: Fleet ([STAGE_6_PLAN.md](docs/stage-6/STAGE_6_PLAN.md)). The core of the diploma topic: customer machines,
engine hours, the maintenance due calculation and service orders, whose kits Inventory reserves, issues and releases
through integration events; the screens for the service engineer's tablet; retention of delivered messages and a
scheduler in the single host.

### Added

- The Fleet domain mapped directly by EF Core (ADR 0013): `Machine`, `EngineHoursReading`, `MaintenancePlan`,
  `ServiceOrder` with its state machine and kit lines, `EngineHours`; calendar intervals of the OEM plans ([#121]).
- The maintenance due calculation as a unit-tested domain service: effective interval by operating condition, next
  threshold, average daily usage, projected and calendar due dates and status, documented in
  [MAINTENANCE_PLANNING.md](docs/architecture/MAINTENANCE_PLANNING.md) and in parity with `fleet.fn_maintenance_due` on
  the demo fleet ([#122]).
- `fleet.part_snapshot`, Fleet's copy of the catalogue, fed idempotently by `PartCatalogChanged`, which Inventory now
  writes in the same transaction as the catalogue change; the job `inventory.part-catalog-publish` ([#123]).
- The Fleet read API: machines with search by partial VIN, the machine card, readings, due maintenance and maintenance
  plans, under the new policy `ReadFleet`; full OpenAPI descriptions ([#127]).
- Engine-hour readings: row lock per machine, idempotent retry, SS100–SS103 and the new SS104 (reading in the future,
  against `TimeProvider`), drafting the services due within 50 h; policy/SQL parity including EXECUTE grants ([#128]).
- The service-kit flow as integration events (#12): `ServiceOrderDrafted` → `inventory.reserve_service_kit` (partial,
  idempotent per line, deterministic lock order, deadlock-tested) → `ServiceKitReserved`; expiry after 7 days
  (`ServiceKitReservationExpired`); completion → `inventory.issue_service_kit` with the shortfall rule →
  `ServiceKitIssued`; cancellation → `inventory.release_service_kit`; a reservation reaching a closed order is released
  at once (`ServiceKitReleaseRequested`); the Fleet service in the topology test ([#129], [#130], [#131], [#132], [#135],
  [#136]).
- The service-order API: list, detail with kit status (including "reserving") and `allowedActions`, create (planned or
  repair), start, complete (an identical repeat is a safe retry) and cancel, each conflict a 409 with a code ([#134],
  [#135], [#136]).
- Editing the kit of an open service order: `PUT /service-orders/{id}/lines` with the whole kit, a changed quantity
  replaced by a new line, `ServiceOrderLinesChanged` → Inventory releases removed lines and reserves new ones; the
  "Edit parts" panel on the order detail (closes [#140]).
- [ADR 0024](docs/adr/0024-acting-user-of-integration-events-and-jobs.md): events carry the acting user for attribution
  only; jobs act as the named system user ([#133]).
- Screens: machine list and card, engine-hours entry (decimal keypad, rules checked before sending, SS100–SS104 as
  plain sentences, identical retry), due maintenance, service orders, order detail that follows the kit while Inventory
  answers, new order; bUnit tests and the Playwright scenario on desktop, tablet and phone ([#137], [#138], [#139]).
- Demo data for every Fleet state, an imported service history so that about 8 % of the fleet is calendar-overdue,
  and checks in T001 that fail the load otherwise ([#137], [#141]).
- Retention of delivered outbox and handled inbox rows per module schema (`purge_processed_messages`, job
  `outbox-retention`, settings validated against the redelivery window) and the Quartz scheduler of the single host,
  which now also expires service-kit holds ([#142], closes [#30]).

### Changed

- Fleet's SQL is module-local: no Fleet or Inventory object writes another module's schema any more, and both Fleet
  views read Fleet only (MODULE_MAPPING X5–X10; [#127], [#129], [#136], closes [#12]).
- The Fleet menu entry follows `ReadFleet`, so every role that may read the fleet sees it ([#137]).
- Focus set by navigation shows no ring, keyboard focus does, now also on MudBlazor buttons ([#141]).
- CONTRIBUTING.md records the decision to refresh lock files on Dependabot branches by hand, without an App or token
  ([#142], closes [#17]).

### Fixed

- The Inventory domain architecture test failed in Debug builds only ([#124]).

### Deferred

- `RabbitMQ.Client.OpenTelemetry` is still a prerelease: moved to v0.10.0 ([#82]).
- CI gates for architecture tests in Debug and for the schema diff: [#125], [#126].

## [0.5.0] - 2026-11-27

Stage 5: Inventory ([STAGE_5_PLAN.md](docs/stage-5/STAGE_5_PLAN.md)). The first business module: the Inventory domain,
the stock, transfer and import API with full OpenAPI descriptions, and the screens for stock, transfers and import,
plus user administration, static analysis and a coverage metric defined by layer.

### Added

- The Inventory domain mapped directly by EF Core (ADR 0013): `TransferOrder` with its state machine and line rules,
  `StockReservation`, `StockMovement`, `WarehousePart`, `StockBalance`, `StockPosition` and `Quantity`; transfer
  numbers stay database-assigned; the only migration maps `xmin` ([#106]).
- Expected database errors (SS100–SS402, constraint and concurrency conflicts) become failed results with their code
  in the command pipeline ([#106]).
- The stock API: overview with status and transfers in transit, position with reservations and recent movements,
  stock levels against the version read (`If-Match`), the ledger and stock count corrections; `IWarehouseQueries` for
  other modules, in process and over `/internal/v1/inventory/warehouses` with the caller's token ([#107], closes [#97]).
- The transfers API: propose, list, detail with the actions the user may take, approve, cancel, dispatch and receive;
  the SQL functions keep locks, reservations, the ledger and the role and hub checks; brand scope on approve and
  cancel ([#108]).
- The integration event contracts `TransferApproved`, `TransferCancelled`, `TransferRejected` and
  `PartCatalogChanged`, contract-tested; an event is published only once a consumer exists, so they are written from
  stages 6 and 8 ([#108], acceptance items on [#12] and [#14]).
- CSV import of the part catalogue and the demand history, raw → staging → core with the 5 % quality gate, duplicate
  detection, size, row and rate limits, and the `ImportData` policy; module rate limits in the service hosts ([#109]).
- Screens: stock overview and position, transfers list, detail and proposal, data import, Inventory tabs; statuses
  as icon and text, cards on small screens, errors with their reference; bUnit tests and Playwright scenarios,
  including the stage scenario (a planner proposes and approves a transfer and finds the reservation at the donor)
  ([#110], [#111], [#112]).
- User administration: directory, create, roles, brands and home hub, unlock, deactivate, GDPR anonymisation, and the
  own password change, with the Users and Change password screens; administrative writes switch to `app_admin` for one
  transaction ([#116], closes [#46]).
- Static analysis: the SonarQube C# rules in the build and a duplication gate (jscpd, 3 %) in every pipeline
  ([#114], closes [#61]).

### Changed

- Stages 5–7 moved a week earlier and stage 8 got the gain ([#102]).
- EF Core warning 20601 is an error; every store-generated bool and enum default has a sentinel ([#113], closes [#19]).
- The unit-test metric of business logic is defined by layer: Domain and Features count, Infrastructure does not; CI
  reports unit business logic (gated 70 %), unit all code and unit + integration all code; data access of Inventory
  moved to Infrastructure ([#115], [#63]).

### Moved to later stages

- Outbox and inbox retention ([#30]) and the Dependabot lock-file refresh ([#17]) to stage 6, with their findings;
  `RabbitMQ.Client.OpenTelemetry` ([#82]) to stage 6 (still a release candidate).
- Exceptional demand flagging (US08) to stage 8 ([#104]).

## [0.4.0] - 2026-11-26

Stage 4: the services topology ([STAGE_4_PLAN.md](docs/stage-4/STAGE_4_PLAN.md)). The same module code now runs as a
YARP gateway and six services that exchange integration events over RabbitMQ, with the Grafana stack locally and in
Grafana Cloud. Everything is built and tested locally and in CI; the first Azure deployment is in stage 10 ([#85]).

### Added

- Composition seams for both topologies: module installers, an integration-event transport seam, stable consumer
  names (`<module>.<purpose>`) and the topology architecture rules ([#86], closes [#32]).
- Outbox back-off with jitter, parking of poison events after the last attempt, the `smartspare.outbox.*` metrics, a
  health check and a data-quality row for parked events ([#88], closes [#31]).
- RabbitMQ transport on the official client: a topic exchange per publishing module, a quorum queue per consumer with
  native delayed retry, a dead-letter queue per module, publisher confirms, idempotent inbox, budget tests for queues
  and connections, and a diagnostics probe from Identity to Inventory (ADR 0017, ADR 0021) ([#89]).
- Six service hosts (`SmartSpare.Services.<Module>`) on their own database logins, accepting only internal tokens;
  Identity's credential and session checks over `/internal/v1`; `--job <name>` and `MigrationRunner --module`
  (ADR 0020) ([#90]).
- `SmartSpare.Gateway`, the production BFF: YARP routes to the services, the cookie and antiforgery of the BFF
  building block, ES256 internal tokens, rate limiting, `/warmup`, and a route-table test that `/internal` is never
  routed (ADR 0015, ADR 0016) ([#91]).
- Public OpenAPI 3.1 documents per module and the Scalar reference at `/scalar`, cached and rate-limited, with a strict
  CSP (ADR 0019) ([#92], closes [#54]).
- The services topology test in CI: gateway, Identity and Inventory with PostgreSQL and RabbitMQ in Testcontainers,
  sign-in through the gateway, the probe over the broker and its linked delivery trace ([#93], closes [#57]).
- `--topology services` in the Aspire AppHost: the gateway, six services, RabbitMQ (or CloudAMQP by configuration),
  and an OpenTelemetry Collector with Prometheus, Loki, Tempo and Grafana, provisioned with the SmartSpare dashboards
  and alert rules (ADR 0018) ([#94]).
- Container images for the gateway, the six services and the migration job; per-service deploy workflows with the
  shared quality gates and generated path filters; Bicep for the Azure environment, checked with what-if and not
  applied (ADR 0020, ADR 0022) ([#95]).
- The coverage gate on business logic (70 %; [#63] stays open for the 80 % step) and an explicit vulnerable-package
  check in every pipeline ([#87], closes [#64]).
- `/openapi/bff.json` for the session endpoints, examples and ProblemDetails with `code` and `traceId` in every
  document (ADR 0019 amendment 1); the read-only Inventory API (`GET /api/v1/inventory/parts`, `/parts/{id}`,
  `/warehouses`) under the `ReadInventory` policy and the parts catalogue page with a server-paged grid, pulled forward
  from stage 5 ([#98]).
- Grafana Cloud as code: Terraform in `infra/grafana` for the folder, five dashboards, seven alert rules, the e-mail
  contact point and the notification policy; the broker metrics job (`--job reporting.broker-metrics`); the local
  services topology exporting to the stack by configuration (ADR 0023) ([#99], closes [#59]).
- Diploma criteria tables in the README, FRONTEND.md, API_DOCUMENTATION.md and a mobile layout test ([#96]).
- Unit + integration coverage reported next to the unit-test gate ([#100]).

### Changed

- .NET Aspire 17 (the AppHost is a plain SDK project with `AddDotnetProject`) and Testcontainers 4.17 ([#86]).
- TRACING.md describes the request trace and the linked delivery trace in Grafana Tempo, with a Grafana Cloud
  example ([#93], [#99]).
- The monthly CloudAMQP message quota is watched by CloudAMQP's e-mails instead of an alert rule (ADR 0023) ([#99]).

### Security

- Services accept only the gateway's 2-minute ES256 internal tokens and run on one database login each (ADR 0016,
  ADR 0015 §5) ([#90], [#91]).
- No secrets in the repository: user-secrets locally, Key Vault references in Bicep; a gitleaks scan of the full
  history ([#96]).

## [0.3.0] - 2026-11-25

Stage 3: Identity, BFF and the Blazor client skeleton ([STAGE_3_PLAN.md](docs/stage-3/STAGE_3_PLAN.md)). A demo user
signs in through the web app, sees a menu that matches their roles and signs out; no token ever reaches the browser.

### Added

- Identity domain model mapped directly onto the `iam` tables (`AppUser`, `UserName`, `EmailAddress`,
  `LockoutPolicy`; ADR 0013) ([#70], closes [#38]).
- Demo-user passwords chosen locally and hashed at load time by `MigrationRunner set-demo-passwords`, and a
  **Load demo data** command in the Aspire dashboard ([#70], closes [#7] and [#33]).
- Cookie sign-in through the BFF endpoints `/bff/login`, `/bff/logout`, `/bff/me` and `/bff/antiforgery` in the new
  `SmartSpare.Bff` building block, with ASP.NET Core Identity over `iam` behind `ICredentialVerifier` (ADR 0014,
  ADR 0016) ([#73]).
- Authorization policies by role, brand-scoped approval checks over all document lines, and a test that the policies
  match the role checks in the SQL functions ([#73]).
- Internal ES256 tokens for the gateway-to-service hop, validated in the single host by the same policy scheme as the
  cookie (ADR 0016) ([#73]).
- The W3C trace id in every ProblemDetails as `traceId` ([#73], closes [#60]).
- Session context: the signed-in user's id, roles and home warehouse reach PostgreSQL as `app.*` settings, and the
  database role and warehouse checks use them instead of reading `iam` ([#74], closes [#11]).
- Data Protection key ring shared through `iam.data_protection_keys`, so host instances accept each other's cookies;
  key protection at rest configurable per environment ([#74], closes [#22]).
- Blazor WebAssembly client with MudBlazor 9.14: sign-in page with the shared validator, menu by policy, typed HTTP
  clients with antiforgery, en-US resources, and error messages that end with `Reference: <trace id>` ([#76]).
- bUnit tests for the sign-in page, the menu and the HTTP handlers ([#76]).
- Playwright smoke test in Chromium against the real host and PostgreSQL 17: redirect to sign-in, the generic
  failure with its trace id, sign-in, role-based menu, no credentials visible to scripts, sign-out. It runs as its own
  CI job and as `tools/check.sh e2e` ([#77]).
- Database command spans (Npgsql) in every request's trace (ADR 0018) and a walkthrough from an error reference to its
  trace in the Aspire dashboard, [docs/operations/TRACING.md](docs/operations/TRACING.md) ([#77], closes [#72]).
- SQL assertion that only Identity and Reporting SQL reads `iam`; the suite now has 103 assertions ([#77]).
- `tools/check.sh`, the check set that CI runs step by step, so local and CI checks are identical ([#73]).
- Backend requirements compliance matrix ([#65]) and ADRs 0014–0019: browser sign-in, the services topology behind a
  YARP gateway, authentication behind the gateway, RabbitMQ, the Grafana stack and public API documentation ([#52],
  [#68], closes [#66]).

### Changed

- New passwords are hashed with PBKDF2-HMAC-SHA512 at 220,000 iterations (the OWASP value); older hashes are rehashed
  at sign-in ([#70]).
- User names are stored in canonical lower case, also enforced by a CHECK ([#70], [#74], closes [#69]).
- ASP.NET Core Identity drives the lockout through the user store mapping (five failures, 15 minutes) ([#73]).
- The host serves the web app with prerendering and a strict Content Security Policy (no `'unsafe-inline'` or
  `'unsafe-eval'` for scripts; the import map is allowed by its hash), `X-Content-Type-Options`, `Referrer-Policy`
  and HSTS outside Development ([#76]).
- `iam.v_app_user_masked` is module-local and returns `home_warehouse_id` ([#74]).
- Architecture rules fail when their type selection is empty, and the web client may reference only
  `SmartSpare.ApiContracts` ([#73], [#76]).
- Work plan: the topology stage was inserted as stage 4; later stages moved up by one ([#68]).

### Fixed

- Audit rows of UPDATEs record the changed row's id instead of `?` ([#74], closes [#71]).

### Security

- No tokens in the browser: an HttpOnly, Secure, SameSite=Strict `__Host-` cookie, antiforgery on every unsafe
  request, security-stamp checks every five minutes, and identical responses for every failed sign-in ([#73]).
- Rate limit of ten sign-in attempts per minute per client IP ([#73]).
- The authentication state handed to WebAssembly carries only allow-listed claims, never the security stamp ([#76]).

## [0.2.1] - 2026-11-24

Documentation refresh after stage 2.

### Added

- ADR 0013: domain model and persistence ([#39]).
- Data access layer map in DATABASE_DESIGN and the README ([#39]).
- CI check that fails on stale architecture terms ([#40]).

### Changed

- Solution architecture diagram redrawn for the approved architecture, marking what is implemented and what is planned
  ([#40], closes [#35]).
- DDL, data dictionary and diagrams regenerated; the superseded `ARCHITECTURE.md` removed ([#40]).

### Fixed

- Two stale database comments ([#40], closes [#34]).
- The draw.io export keeps the borders of planned nodes and text nodes ([#40]).
- The new Identity migration stays `internal` like the module's other types ([#40]).

## [0.2.0] - 2026-11-17

Stage 2: the data layer moves to EF Core code-first, with one DbContext and PostgreSQL schema per module
([MODULE_MAPPING.md](docs/database/MODULE_MAPPING.md)).

### Added

- DbContexts, Fluent API configurations and initial migrations for Platform, Identity, Inventory, Fleet, Procurement,
  Forecasting and Reporting; triggers, functions, views and grants stay SQL, applied by the migrations (ADR 0004,
  ADR 0011) ([#5], [#8], [#20]).
- `SmartSpare.MigrationRunner` with the shared module catalogue, and a CI check for pending model changes ([#5]).
- Unit of work, transactional outbox and inbox with a `FOR UPDATE SKIP LOCKED` dispatcher ([#20]).
- Schema diff of the EF-built database against the frozen V016 baseline ([#5], [#8], [#20], [#37], closes [#9] and
  [#36]).
- The 97 SQL assertions, the concurrency test and the T001 demo dataset run against the EF-built database in CI
  ([#37], closes [#10]).
- ADR 0012: evolvability principles ([#29]); GitHub Flow contribution guide and pull request template ([#3]); module
  mapping and stage 2 plan ([#4]).

### Changed

- The DDL, data dictionary and diagrams are generated from the EF-built database ([#37]).
- Supplier tables moved from `catalog` to `procurement`; cross-module foreign keys removed (ADR 0011) ([#20]).
- Local databases are rebuilt with the MigrationRunner ([#37]).
- GitHub Actions updated by Dependabot ([#1]).

### Security

- Passwords removed from the repository: local credentials come from a git-ignored `.env`, and tests generate
  throw-away passwords per run ([#6]).

### Removed

- The SQL V-scripts and their runner, replaced by the EF migrations ([#37]).

## [0.1.0] - 2026-11-16

Stage 1: solution skeleton.

### Added

- PostgreSQL OLTP schema with business logic, security, test data and documentation, plus editable diagrams.
- Approved architecture decisions and ADRs 0001–0010.
- .NET 10 solution with central package management, `SharedKernel` (Result, Error, Entity, ValueObject), the handler
  pipeline with decorators, ServiceDefaults (OpenTelemetry, health checks), six module skeletons with ping endpoints,
  and the host with explicit module registration.
- .NET Aspire AppHost with PostgreSQL 17 for local development.
- Architecture tests for module boundaries.
- CI for build, format check and tests, with locked-mode restore and Dependabot.

[Unreleased]: https://github.com/sgorgun/SmartSpare/compare/v0.9.0...HEAD
[0.9.0]: https://github.com/sgorgun/SmartSpare/compare/v0.8.0...v0.9.0
[0.6.0]: https://github.com/sgorgun/SmartSpare/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/sgorgun/SmartSpare/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/sgorgun/SmartSpare/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/sgorgun/SmartSpare/compare/v0.2.1...v0.3.0
[0.2.1]: https://github.com/sgorgun/SmartSpare/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/sgorgun/SmartSpare/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/sgorgun/SmartSpare/releases/tag/v0.1.0

[#1]: https://github.com/sgorgun/SmartSpare/pull/1
[#3]: https://github.com/sgorgun/SmartSpare/pull/3
[#4]: https://github.com/sgorgun/SmartSpare/pull/4
[#5]: https://github.com/sgorgun/SmartSpare/pull/5
[#6]: https://github.com/sgorgun/SmartSpare/pull/6
[#7]: https://github.com/sgorgun/SmartSpare/issues/7
[#8]: https://github.com/sgorgun/SmartSpare/pull/8
[#9]: https://github.com/sgorgun/SmartSpare/issues/9
[#10]: https://github.com/sgorgun/SmartSpare/issues/10
[#11]: https://github.com/sgorgun/SmartSpare/issues/11
[#20]: https://github.com/sgorgun/SmartSpare/pull/20
[#22]: https://github.com/sgorgun/SmartSpare/issues/22
[#29]: https://github.com/sgorgun/SmartSpare/pull/29
[#31]: https://github.com/sgorgun/SmartSpare/issues/31
[#32]: https://github.com/sgorgun/SmartSpare/issues/32
[#33]: https://github.com/sgorgun/SmartSpare/issues/33
[#34]: https://github.com/sgorgun/SmartSpare/issues/34
[#35]: https://github.com/sgorgun/SmartSpare/issues/35
[#36]: https://github.com/sgorgun/SmartSpare/issues/36
[#37]: https://github.com/sgorgun/SmartSpare/pull/37
[#38]: https://github.com/sgorgun/SmartSpare/issues/38
[#39]: https://github.com/sgorgun/SmartSpare/pull/39
[#40]: https://github.com/sgorgun/SmartSpare/pull/40
[#52]: https://github.com/sgorgun/SmartSpare/pull/52
[#54]: https://github.com/sgorgun/SmartSpare/issues/54
[#57]: https://github.com/sgorgun/SmartSpare/issues/57
[#59]: https://github.com/sgorgun/SmartSpare/issues/59
[#60]: https://github.com/sgorgun/SmartSpare/issues/60
[#63]: https://github.com/sgorgun/SmartSpare/issues/63
[#64]: https://github.com/sgorgun/SmartSpare/issues/64
[#65]: https://github.com/sgorgun/SmartSpare/pull/65
[#66]: https://github.com/sgorgun/SmartSpare/issues/66
[#68]: https://github.com/sgorgun/SmartSpare/pull/68
[#69]: https://github.com/sgorgun/SmartSpare/issues/69
[#70]: https://github.com/sgorgun/SmartSpare/pull/70
[#71]: https://github.com/sgorgun/SmartSpare/issues/71
[#72]: https://github.com/sgorgun/SmartSpare/issues/72
[#73]: https://github.com/sgorgun/SmartSpare/pull/73
[#74]: https://github.com/sgorgun/SmartSpare/pull/74
[#76]: https://github.com/sgorgun/SmartSpare/pull/76
[#77]: https://github.com/sgorgun/SmartSpare/pull/77
[#85]: https://github.com/sgorgun/SmartSpare/issues/85
[#86]: https://github.com/sgorgun/SmartSpare/pull/86
[#87]: https://github.com/sgorgun/SmartSpare/pull/87
[#88]: https://github.com/sgorgun/SmartSpare/pull/88
[#89]: https://github.com/sgorgun/SmartSpare/pull/89
[#90]: https://github.com/sgorgun/SmartSpare/pull/90
[#91]: https://github.com/sgorgun/SmartSpare/pull/91
[#92]: https://github.com/sgorgun/SmartSpare/pull/92
[#93]: https://github.com/sgorgun/SmartSpare/pull/93
[#94]: https://github.com/sgorgun/SmartSpare/pull/94
[#95]: https://github.com/sgorgun/SmartSpare/pull/95
[#96]: https://github.com/sgorgun/SmartSpare/pull/96
[#98]: https://github.com/sgorgun/SmartSpare/pull/98
[#99]: https://github.com/sgorgun/SmartSpare/pull/99
[#100]: https://github.com/sgorgun/SmartSpare/pull/100
[#12]: https://github.com/sgorgun/SmartSpare/issues/12
[#14]: https://github.com/sgorgun/SmartSpare/issues/14
[#17]: https://github.com/sgorgun/SmartSpare/issues/17
[#19]: https://github.com/sgorgun/SmartSpare/issues/19
[#30]: https://github.com/sgorgun/SmartSpare/issues/30
[#46]: https://github.com/sgorgun/SmartSpare/issues/46
[#61]: https://github.com/sgorgun/SmartSpare/issues/61
[#82]: https://github.com/sgorgun/SmartSpare/issues/82
[#97]: https://github.com/sgorgun/SmartSpare/issues/97
[#102]: https://github.com/sgorgun/SmartSpare/pull/102
[#104]: https://github.com/sgorgun/SmartSpare/issues/104
[#106]: https://github.com/sgorgun/SmartSpare/pull/106
[#107]: https://github.com/sgorgun/SmartSpare/pull/107
[#108]: https://github.com/sgorgun/SmartSpare/pull/108
[#109]: https://github.com/sgorgun/SmartSpare/pull/109
[#110]: https://github.com/sgorgun/SmartSpare/pull/110
[#111]: https://github.com/sgorgun/SmartSpare/pull/111
[#112]: https://github.com/sgorgun/SmartSpare/pull/112
[#113]: https://github.com/sgorgun/SmartSpare/pull/113
[#114]: https://github.com/sgorgun/SmartSpare/pull/114
[#115]: https://github.com/sgorgun/SmartSpare/pull/115
[#116]: https://github.com/sgorgun/SmartSpare/pull/116
[#121]: https://github.com/sgorgun/SmartSpare/pull/121
[#122]: https://github.com/sgorgun/SmartSpare/pull/122
[#123]: https://github.com/sgorgun/SmartSpare/pull/123
[#124]: https://github.com/sgorgun/SmartSpare/pull/124
[#127]: https://github.com/sgorgun/SmartSpare/pull/127
[#128]: https://github.com/sgorgun/SmartSpare/pull/128
[#129]: https://github.com/sgorgun/SmartSpare/pull/129
[#130]: https://github.com/sgorgun/SmartSpare/pull/130
[#131]: https://github.com/sgorgun/SmartSpare/pull/131
[#132]: https://github.com/sgorgun/SmartSpare/pull/132
[#133]: https://github.com/sgorgun/SmartSpare/pull/133
[#134]: https://github.com/sgorgun/SmartSpare/pull/134
[#135]: https://github.com/sgorgun/SmartSpare/pull/135
[#136]: https://github.com/sgorgun/SmartSpare/pull/136
[#137]: https://github.com/sgorgun/SmartSpare/pull/137
[#138]: https://github.com/sgorgun/SmartSpare/pull/138
[#139]: https://github.com/sgorgun/SmartSpare/pull/139
[#141]: https://github.com/sgorgun/SmartSpare/pull/141
[#142]: https://github.com/sgorgun/SmartSpare/pull/142
[#125]: https://github.com/sgorgun/SmartSpare/issues/125
[#126]: https://github.com/sgorgun/SmartSpare/issues/126
[#140]: https://github.com/sgorgun/SmartSpare/issues/140
[#256]: https://github.com/sgorgun/SmartSpare/issues/256
[#302]: https://github.com/sgorgun/SmartSpare/issues/302
[#304]: https://github.com/sgorgun/SmartSpare/issues/304
[#305]: https://github.com/sgorgun/SmartSpare/issues/305
[#306]: https://github.com/sgorgun/SmartSpare/issues/306
[#307]: https://github.com/sgorgun/SmartSpare/issues/307
[#308]: https://github.com/sgorgun/SmartSpare/issues/308
[#309]: https://github.com/sgorgun/SmartSpare/issues/309
[#310]: https://github.com/sgorgun/SmartSpare/issues/310
[#311]: https://github.com/sgorgun/SmartSpare/issues/311
[#312]: https://github.com/sgorgun/SmartSpare/issues/312
[#313]: https://github.com/sgorgun/SmartSpare/issues/313
[#314]: https://github.com/sgorgun/SmartSpare/issues/314
[#315]: https://github.com/sgorgun/SmartSpare/issues/315
[#316]: https://github.com/sgorgun/SmartSpare/issues/316
[#317]: https://github.com/sgorgun/SmartSpare/issues/317
