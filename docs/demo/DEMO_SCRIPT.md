# SmartSpare — Demo script for the expert reviewers (production, 10–15 minutes)

A walkthrough of the business story and the cloud side on the live deployment:
<https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io>. Every user below is a synthetic demo user
([README, Demo users](../../README.md#sign-in-as-a-demo-user)); they share one password, which the owner gives the
reviewers directly (it is in Key Vault, never in the repository). Use a private browser window per user, or sign out from
the account menu at the top right between steps.

`demo-walk.yml` reads every step of this script on production as the same users and changes nothing
([`tools/demo-walk.sh`](../../tools/demo-walk.sh)); its newest run is the check that the walkthrough below still holds.

**The story in one sentence:** a dealer with seven hubs forecasts the weekly demand of every hub × part, a planner and the
brand managers decide the proposals (a transfer of CP-4821 from Klaipėda to Panevėžys is the showcase), and every stock
change, order and sale goes through the same ledger that the forecasts learn from.

## Before the session

- On a review day the gateway and Identity are already running (the always-on windows, [README](../../README.md#scaling-cold-start-and-availability)).
  On any other day, run `warm-up.yml` (or open `/warmup`) a few minutes before: every app scales to zero.
- Run `demo-walk.yml` and check it is green, and that `GET /bff/version` shows the commit or tag you expect. If step 4
  finds no CP-4821 KLP→PNV card, the production demo has drifted (a later forecast run, decisions taken since): rebuild it
  with `gh workflow run demo-rebuild.yml --ref main`, which runs every step in order and ends with the walk
  ([DEMO_REFRESH](../operations/DEMO_REFRESH.md), STAGE_10_PLAN R13, R16).
- **About 15 minutes before the talk, open every section once,** signed in as the users of part 1 who show them, and wait
  until each page has its data: Fleet (`/fleet/machines`), Inventory (`/inventory/stock`), Procurement
  (`/procurement/orders`), Forecasting (`/forecasting/recommendations`) and Reporting (`/reporting`). Only the gateway and
  Identity are always on; on these days the other five services stay up for 45 minutes after their last request.

**Every weekly forecast run replaces the open recommendations and changes KPI-03,** so read those figures from the screen. The run
of 28 December (run 2: 7,182 series, 1,217 transfers and 2,317 purchases proposed) left the accepted CP-4821 card as it was
([SCHEDULES.md](../operations/SCHEDULES.md#the-run-of-28-december-2026)).

## Part 1: the application (about 9 minutes)

| # | Minutes | User (role) | What to show | Where |
|---|---|---|---|---|
| 1 | 1 | `tomas.radzevicius` (brand manager, CLAAS and LEMKEN) | **Sign-in and the services waking.** The sign-in page itself wakes all six services in the background (ADR 0009 amendment 5). If a service is still starting, a banner says "Starting the service, this can take up to 30 seconds." The menu follows the user's roles; every endpoint checks its own policy again on the server. | `/login`, then `/` ("Welcome, …") |
| 2 | 1.5 | `mantas.petrauskas` (service engineer, PNV service base) | **Fleet and the maintenance plan.** Search the machine `FT724KLP2024DEMO` (Fendt 724 Vario): "Due soon", "Next service at 750 h · 8 h to go", computed from the maintenance plan and the engine-hour readings. Logging 751 h would draft the service order and reserve its kit at the hub through an event (UC02); show it only if the audience wants the write path. | `/fleet/machines`, the machine's card; `/fleet/maintenance` |
| 3 | 2 | `ignas.zukauskas` (inventory planner) | **Forecast and the model screen.** The newest forecast run with its series, proposals and per-phase timing (NFR02: 17.4 s at 20,000 SKUs). On the model screen: the methods compared per demand class and **the gate on the served policy**: the model is trained and scored on every run, but a class serves it only if the served policy beats the best of the five benchmarks by 10 % RMSSE, fixed in advance; on this data no class passes, the same verdict as on the frozen evaluation data, so every series is served by its best statistical method. Then feature importance and the **ethics note**: the forecast supports the planners and never decides alone, the models learned from synthetic data, and must not be used to judge staff or customers or to set prices. **The seasonal showcase is in "Try a series":** paste the weekly history of a seasonal part (for example a chopper blade or a belt at its hub, with its hub and category): the served forecast comes from the class's best statistical method, and the model's forecast beside it, labelled "not promoted by the gate — for comparison", is higher inside the part's season than outside it. Claim only what was observed: for most showcase series (17 of 18 on the key dates at 2,000 SKUs) the comparison forecast is higher in season, by up to about 1.4 times; this is a description chosen after looking at the data, not a test. Do not claim that served series rise into their season: the gate did not promote the model. | `/forecasting`, `/forecasting/models`, `/forecasting/series` |
| 4 | 2 | `tomas.radzevicius` (brand manager) | **A decision card and the KLP→PNV transfer of CP-4821.** The demo data has the brand manager accept the CP-4821 card, the Klaipėda keeper dispatch the transfer and Panevėžys receive it. Filter the cards by **Accepted** and **Transfer**, hub **PNV** and part **CP-4821**, and open the card (9 units, saves EUR 340). After the run of 28 December 2026 no CP-4821 card is open, but the run of 4 January 2027 may propose CP-4821 again: keep the **Accepted** filter, and after that run check the demo walk's row "open CP-4821 cards". The card shows the four drivers (base demand, maintenance reserve, lead-time buffer, safety stock), the net position, the saving against a purchase, and `Explain` (the method and the forecast weeks). Then CP-4821 at PNV through its series (history, forecast band, maintenance) and the received KLP→PNV transfer. To show a **decision live**, filter by **Open** and accept or reject a card of the user's brands. | `/forecasting/recommendations`, `/forecasting/series`, `/inventory/transfers` |
| 5 | 1.5 | `ignas.zukauskas` (buyer), then `rasa.kazlauskiene` (brand manager, JD and VAD) | **A purchase order with the four-eyes rule.** The planner creates a draft at KLP for a JD part and submits it: "Waiting for approval". The planner cannot approve their own order ("Four-eyes rule"). The brand manager of the part's brand approves it: "Released". The database enforces the same rule. | `/procurement/orders/new`, the order page |
| 6 | 1 | `egle.stankeviciute` (warehouse keeper, KLP) | **A counter sale.** On CP-4821 at KLP: quantity 1, a receipt number, "Record sale". It goes through the stock ledger as `ISSUE_SALE` and counts in the next forecast's demand. | `/inventory/stock`, the CP-4821 · KLP position |
| 7 | 0.5 | `vida.mockute` (managing director) | **The KPI dashboard.** The BA's KPIs against their targets; KPI-02 is shown per demand class. Read the label under each verdict aloud: KPI-01 says **"Simulated"** (82.38 % with EUR 5.41 M of stock, target not met; the figure comes from the inventory simulation, not from this data), KPI-02, KPI-04 and KPI-05 say **"Demo data"** (the decisions come from the demo script and the stock is generated, so the verdicts say nothing about a real dealer), and KPI-03 says **"Computing time only"** (the forecast run, without the planner's own work). Read KPI-03's value from the screen, not from notes: it is the newest run's time and changes with every run (2.26 minutes after the run of 28 December, 1.21 before it). On KPI-05, read both simulated results: 7.44 % is met only when the parts still sell at another hub, 26.43 % is not met. | `/reporting` |
| 8 | 0.5 | `vida.mockute` | **The audit ledger.** Every change across modules with who, when and what; filter by table, record, actor or action. Colleagues are named; external people stay masked. | `/reporting/audit` |

The write steps (4 live decision, 5, 6, and the hour reading in 2) change the production data. They are repeatable, but
each leaves a record. The demo data is rebuilt only by the owner (`demo-refresh`, [DEMO_REFRESH.md](../operations/DEMO_REFRESH.md)).

## Part 2: the cloud side (about 5 minutes)

| # | Minutes | What to show | Where |
|---|---|---|---|
| 9 | 1 | **The pipeline.** One CI gate, then per changed service: image, the module's migrations, a new revision, a smoke test through the gateway, the service's jobs moved to the new image. A release deploys every service at its tag. | GitHub Actions: `ci.yml`, a `deploy-<service>.yml` run, `release-deploy.yml` (v0.9.0); [DEPLOYMENT.md](../operations/DEPLOYMENT.md) |
| 10 | 0.5 | **What production runs.** | `GET /bff/version` |
| 11 | 1.5 | **Grafana.** The 11 alert rules (HTTP, messaging, platform, forecasting), all healthy; the dashboards (overview, messaging with the broker metrics, forecasting, free-tier usage); a trace from an error's "Reference" ([TRACING.md](../operations/TRACING.md)). | Grafana Cloud, folder SmartSpare |
| 12 | 1 | **Scaling and cold start.** Every app scales to zero; the gateway scales out to three on load; the measured cold starts and the always-on windows. | [README, Scaling, cold start and availability](../../README.md#scaling-cold-start-and-availability) |
| 13 | 1 | **Backup and restore.** 7-day point-in-time backups; the restore drill proves a logical restore table by table; the production point-in-time drill is one command that restores into a temporary server, compares it and deletes it. | [BACKUP_RESTORE.md](../operations/BACKUP_RESTORE.md) |

## If something goes wrong

- **A page waits:** the banner explains it; `/warmup` shows each service's readiness. A request never fails silently: an
  error ends with "Reference: …", which finds the trace in Grafana.
- **Sign-in answers 429:** the sign-in is limited to 10 attempts a minute per client; wait a minute.
- **A card cannot be accepted:** only a brand manager of the part's brand decides it; a purchase without a primary supplier
  cannot be accepted until the part has one.
