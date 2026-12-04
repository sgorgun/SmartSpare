# ADR 0035: Forecast runs as asynchronous request-reply, claimed with a lease

- Status: Accepted (product owner, 4 December 2026; STAGE_8_PLAN 15.22 D5 and 15.23)
- Date: 2026-12-04
- Relates to: [ADR 0034](0034-forecasting-pipeline.md) decision 1 (the snapshot per run) and decision 10 (NFR02), [ADR 0024](0024-acting-user-of-integration-events-and-jobs.md) (jobs act as the system user), [ADR 0009](0009-azure-hosting-and-delivery.md) (Container Apps scale to zero), STAGE_8_PLAN 5.1, 12.1 F10

## Context

A forecast run starts in two ways: the weekly job `forecasting.forecast-run` (Monday 05:00) and a planner's "Run now"
(`POST /api/v1/forecasting/runs`). A run first asks Inventory and Fleet for a planning snapshot and waits for every hub's answer
(up to 10 minutes, ADR 0034 decision 1), then computes for seconds at 2,000 SKUs and up to a minute at 20,000 (NFR02).

- The request cannot wait: the gateway times out after 90 seconds and the snapshot alone may take longer.
- Production has no long-running worker: the Forecasting service scales to zero (ADR 0009), and scheduled work runs as Container
  Apps jobs (`--job`), not as Quartz.
- A container can die or scale down in the middle of a run, so a run must never stay "running" forever.
- ML outputs are written by `app_ml` only. Since F10 a job's scope connects as the jobs login in the single host, and the
  Forecasting service's login holds `app_ml`.

## Decision

The run follows the **Asynchronous Request-Reply** pattern, and whoever executes a run first **claims** it with a **lease**.

1. **Request.** `POST /runs` (`Forecasting.Run.Start`) calls `forecast.start_forecast_run` (SECURITY DEFINER, the database twin
   of the policy), which stores the run as `pending` and returns its id. The endpoint answers **202 Accepted** with a `Location`
   header to `GET /runs/{id}` and the run's status in the body.
2. **One active run per scope**, enforced by the database: a partial unique index on `forecast_run (scope)` where the status is
   `pending` or `running`. A **second POST while a run is active returns that run** (202, the same `Location`), so "Run now"
   pressed twice is harmless and never starts a parallel run. The scope is `all` today; a per-hub run would get its own scope.
3. **Reply.** `GET /runs/{id}` (`Forecasting.Forecast.View`) returns the state (Pending, Running, Succeeded, Failed), the
   timestamps, the number of attempts and, on failure, a plain-language error.
4. **Execution.** A small hosted trigger in the Forecasting module (like the outbox dispatcher: in the single host and the
   Forecasting service, while they are awake) is signalled by the POST, and once when it starts, and runs the job
   `forecasting.run-pending` through `JobRunner`: it claims and executes pending runs, and runs whose lease expired, until none
   is left. Through `JobRunner` the run gets the job's scope, the system user and the jobs login (F10); the database's guards
   apply as usual. The weekly job `forecasting.forecast-run` (Quartz in the single host, a Container Apps cron job in the
   services) first stores a `scheduler` run unless one is active, then does the same. Two jobs, so that a trigger or a restart
   never creates a run by itself.
5. **Claim.** One statement that only one worker can win: the next `pending` run, or a `running` run whose lease has expired,
   is selected `FOR UPDATE SKIP LOCKED` and set `running` with a new lease owner and expiry, its attempt count raised.
6. **Lease.** A claimed run holds a lease (`lease_owner`, `lease_expires_at`, 2 minutes) renewed by a heartbeat every 30 seconds
   while it waits for the snapshot and computes. Every write of the run checks that the lease is still its own, so a worker that
   lost its lease stops. A run whose lease expired (the container died or scaled to zero) is claimed again by the next trigger or
   the next cron run.
7. **Never stuck.** A run claimed for the third time without finishing is set `failed` ("The run was interrupted 3 times ..."),
   and a run whose snapshot times out fails naming the missing hubs. So every run ends as Succeeded or Failed.

## Consequences

- No new infrastructure, no new broker subscription, no Azure rights in the application.
- A run started while the service is cold waits for its container to start; the POST itself wakes it.
- Stage 10 (#85) adds the Monday cron entry for `forecasting.forecast-run`; it also recovers any run whose container died.
- The claim and the lease are SQL, tested against PostgreSQL: two concurrent claims, an expired lease, a run interrupted three
  times, and the second POST.

## Considered and rejected

- **Running inside the request:** the snapshot may take up to 10 minutes; the gateway times out at 90 seconds.
- **A cron every minute for pending runs:** a Container Apps job each minute costs more than the free grant.
- **Starting the Container Apps job from the API:** it needs Azure rights in the application.
- **409 on a second POST:** it gives the planner an error for a click that changes nothing; returning the active run is idempotent.
