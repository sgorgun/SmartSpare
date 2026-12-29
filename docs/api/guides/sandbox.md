# The sandbox: the production demo

SmartSpare has two places to try the API against real data:

| | Production demo (this page) | Local sandbox |
|---|---|---|
| Where | <https://gateway.agreeablesea-2fd351fe.northeurope.azurecontainerapps.io> | `https://localhost:7080` after `dotnet run --project src/SmartSpare.AppHost` and **Load demo data** ([getting started](getting-started.md)) |
| Data | the synthetic demo dataset (T001), its forecast run and the demo decisions | the same dataset, loaded on your machine |
| Shared with | every reviewer and the owner | nobody |
| Reset by | the owner (`demo-rebuild.yml`, below) | you, at any time (**Load demo data** again) |
| Use it for | reading, and the writes of the demo script and the tutorials | anything, including load and failure experiments |

## Who you can be

Every account is a synthetic demo user ([README, "Sign in as a demo user"](../../../README.md#sign-in-as-a-demo-user)).
They share one password, which **the owner gives you directly**: it lives in Key Vault and never in the repository, these
pages or a URL. Sign in as in [getting started](getting-started.md#2-get-a-session), with the gateway as `API`.

| User | Role | What the user may do (permissions follow the role, [authentication](../concepts/authentication.md#permissions)) |
|---|---|---|
| `tomas.radzevicius` | Brand manager (CLAAS and LEMKEN) | read everything; decide recommendations and approve transfers and purchase orders of his brands; create purchase orders |
| `rasa.kazlauskiene` | Brand manager (JD and VAD) | the same for her brands; approves a colleague's purchase order (four-eyes) |
| `ignas.zukauskas` | Inventory planner, buyer | forecasting screens, purchase orders, transfers; cannot approve his own orders |
| `egle.stankeviciute` | Warehouse keeper (KLP) | stock at Klaipėda: counter sales, dispatch and receipt, goods receipts |
| `mantas.petrauskas` | Service engineer (PNV service base) | machines, engine-hour readings, service orders |
| `vida.mockute` | Managing director | the KPI dashboard and the audit ledger |

The [demo script](../../demo/DEMO_SCRIPT.md) walks every one of them through the API's main flows; `demo-walk.yml` runs
the same reads every morning as a check.

## What resets it

The owner rebuilds the demo with `gh workflow run demo-rebuild.yml --ref main` ([DEMO_REFRESH.md](../../operations/DEMO_REFRESH.md),
ADR 0032): it reloads the demo dataset with stable ids and codes, publishes the demand, trains, runs the forecast,
takes the demo decisions and ends with the demo walk. Everything written since the last rebuild is gone after it.

The weekly forecast run is active (Mondays 05:00 UTC, [SCHEDULES.md](../../operations/SCHEDULES.md)): it replaces the open
recommendations, so do not rely on their ids or figures from one week to the next. Accepted cards stay.

## Rules of the sandbox

- **No real data.** Never enter a real person's name, phone, e-mail or a real customer; use invented values such as
  "Example Farm UAB".
- **Your writes are visible to everyone** until the next rebuild, and the audit ledger records them under your demo
  user. Prefer reading; when you write, use the steps of the demo script or the [tutorial](integration-tutorial.md), and
  leave the showcase (CP-4821 between Klaipėda and Panevėžys) as you found it.
- **No load tests and no scripted loops.** The deployment scales to zero and runs on a small budget; the rate limits
  apply ([rate limits](../concepts/rate-limits.md)). Use the local sandbox for anything heavy.
- **Expect a cold start.** The services scale to zero: the first call after a quiet period can take tens of seconds,
  and a call that finds a service still starting answers 503 or a gateway timeout; repeat it after a few seconds.
- **Do not share the password or a cookie jar.** Sign out when you are done (`POST /bff/logout`).
- **Report what looks wrong** with the `traceId` of the answer: the owner finds the request by it.
