# Asynchronous operations, workflows and events

Three things a client of SmartSpare meets that do not finish in one request: the forecast run (asynchronous
request-reply), the multi-step workflows (a transfer, a purchase order), and the changes one module makes in another
through integration events. The full event catalogue, with publishers, consumers and copies, is in
[MODULE_INTEGRATION.md](../../architecture/MODULE_INTEGRATION.md); the module and component diagrams are in
[ARCHITECTURE_DECISIONS.md](../../architecture/ARCHITECTURE_DECISIONS.md) and [diagrams/](../../architecture/diagrams/).
They are linked here, not repeated.

## The forecast run: asynchronous request-reply

A run waits for every hub's planning snapshot (up to 10 minutes) and then computes, longer than a request may take
behind the gateway (90 seconds). So `POST /api/v1/forecasting/runs` does not wait for the result
([ADR 0035](../../adr/0035-forecast-runs-as-asynchronous-request-reply.md)):

```mermaid
sequenceDiagram
  autonumber
  participant C as Client
  participant F as Forecasting API
  participant DB as forecast.forecast_run
  participant W as Run trigger (job forecasting.run-pending)
  participant M as Inventory and Fleet
  C->>F: POST /api/v1/forecasting/runs (Forecasting.Run.Start)
  F->>DB: start_forecast_run: a pending run, or the active one
  F-->>C: 202 Accepted, Location: /api/v1/forecasting/runs/{id}, body: the run
  F-)W: signal
  W->>DB: claim the run (FOR UPDATE SKIP LOCKED), lease 2 min
  W-)M: PlanningSnapshotRequested
  M-)W: StockPositionsCaptured, MaintenanceDemandCaptured (every hub)
  loop every 30 s while it works
    W->>DB: renew the lease
  end
  W->>DB: forecasts, plans, recommendations; status succeeded or failed
  loop until Succeeded or Failed
    C->>F: GET /api/v1/forecasting/runs/{id}
    F-->>C: 200 {state: Pending, Running, Succeeded or Failed, attempts, error}
  end
```

- **Request:** 202 with `Location` and the run (state `Pending`). A POST while a run is pending or running returns that
  run, at the same address: a second click never starts a parallel run.
- **Reply:** poll `GET /api/v1/forecasting/runs/{id}` (`Forecasting.Forecast.View`) every few seconds. `Failed` carries
  the reason in plain language. A run always ends: a lease that expires (the container stopped) is claimed again, and a
  run interrupted three times fails.
- **Then:** `GET /api/v1/forecasting/recommendations` lists what the run proposed.

## A transfer between hubs

```mermaid
sequenceDiagram
  autonumber
  actor P as Planner
  actor D as Keeper at the donor hub
  actor R as Keeper at the recipient hub
  participant I as Inventory API
  P->>I: POST /transfers (Inventory.Transfer.Create)
  I-->>P: 201 proposed (nothing reserved yet)
  P->>I: POST /transfers/{id}/approve (Inventory.Transfer.Approve, brand scope)
  I->>I: firm reservations at the donor, one transaction
  I-->>P: 200 approved, or 409 SS200 (stock) / SS201 (safety stock)
  D->>I: POST /transfers/{id}/dispatch (hub scope)
  I-->>D: 200 dispatched: TRANSFER_OUT posted, stock in transit
  R->>I: POST /transfers/{id}/receive (hub scope)
  I-->>R: 200 received: TRANSFER_IN posted
```

`GET /api/v1/inventory/transfers/{id}` returns `allowedActions`: the steps the caller may take now. A step out of turn is
409 `SS300`; a keeper of another hub gets 403 `SS302`. A transfer that comes from an accepted recommendation is created
by Inventory from the `TransferRequested` event instead
([MODULE_INTEGRATION.md, section 1a](../../architecture/MODULE_INTEGRATION.md#1a-a-recommendation-decision-uc01-steps-10-11-us13-14)).

## A purchase order with four-eyes approval

```mermaid
sequenceDiagram
  autonumber
  actor A as Author (Procurement.PurchaseOrder.Create)
  actor B as Approver, not the author (Procurement.PurchaseOrder.Approve)
  participant P as Procurement API
  participant I as Inventory
  A->>P: POST /purchase-orders (supplier, hub, lines)
  P-->>A: 201 draft
  A->>P: POST /purchase-orders/{id}/submit
  alt at or below the currency's threshold
    P-->>A: 200 approved, releaseKind AUTO_BELOW_THRESHOLD
  else above it, or no threshold for the currency
    P-->>A: 200 pendingApproval
    B->>P: POST /purchase-orders/{id}/approve, If-Match
    P-->>B: 200 approved (403 SS301 if B is the author)
  end
  P-)I: PurchaseOrderReleased (revision, the order's open lines)
  A->>P: POST /purchase-orders/{id}/export, If-Match
  A->>P: GET /purchase-orders/{id}/export.csv
  Note over P,I: goods arrive: POST /goods-receipts, then GoodsReceiptPosted reaches Inventory's stock
```

The author can never approve the own order, the Superadministrator included; the database enforces it too. The
[integration tutorial](../guides/integration-tutorial.md) runs the author's part. The path from a released order to
stock is drawn in [MODULE_INTEGRATION.md, section 3](../../architecture/MODULE_INTEGRATION.md#3-purchase-order-to-goods-receipt).

## What clients see of the events

Modules change each other only through integration events (outbox, broker, inbox; [ADR 0003](../../adr/0003-module-boundaries-and-integration-events.md),
[ADR 0017](../../adr/0017-rabbitmq-integration-event-transport.md)). The events are internal: there is no public
subscription, and clients see their effects through the API:

- **Eventual consistency between modules.** A change becomes visible in another module a moment later (in the services
  topology, after the broker delivers it). Examples: an accepted purchase recommendation shows "awaiting fulfilment" until
  Procurement answers; a released order appears among Inventory's expected receipts; a receipt raises Inventory's stock.
- **Copies.** Modules keep event-fed copies of what they read from others (parts, warehouses, employees, demand): a
  catalogue change reaches the copies within seconds, and a refused event is parked and shown, never lost
  ([MODULE_INTEGRATION.md, section 4](../../architecture/MODULE_INTEGRATION.md#4-catalogue-changes-and-copies)).
- **Rights.** A change to positions, roles or assignments reaches the sessions within 30 seconds
  ([MODULE_INTEGRATION.md, section 2](../../architecture/MODULE_INTEGRATION.md#2-rights-from-the-organisation-to-the-session)).
- **Delivery guarantees:** at least once from the outbox, applied once by the inbox, newest state first by revision
  ([idempotency](idempotency.md#between-modules-at-least-once-delivery-applied-once)).

**The contract of an event:** a C# record in the publishing module's `Contracts` project (for example
[`ProcurementEvents.cs`](../../../src/Modules/Procurement/SmartSpare.Modules.Procurement.Contracts/ProcurementEvents.cs)),
routed as `<Event>.v<N>` on the publisher's exchange. An event caused by a person names that person for attribution only
([ADR 0024](../../adr/0024-acting-user-of-integration-events-and-jobs.md)). Events carry full state where order matters
([ADR 0031](../../adr/0031-goods-receipt-as-a-final-document.md)), and never personal data.
