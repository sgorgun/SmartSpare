# Architecture overview for API clients

SmartSpare is a microservice system: a gateway and six services, each service with its own schema, database login, image and
deploy workflow, communicating by events through RabbitMQ and by internal HTTP.

How the API fits into SmartSpare: who uses it, what stands behind it, what a request goes through, and which module owns
which resources. The full architecture is in [ARCHITECTURE_DECISIONS.md](../../architecture/ARCHITECTURE_DECISIONS.md);
this page is the part a client needs, and links the rest.

## System context

SmartSpare plans spare parts for agricultural machinery dealers: it forecasts demand per part and hub and recommends
transfers between hubs and purchases from suppliers.

```mermaid
flowchart LR
  subgraph people["People (browser, one session each)"]
    P["Planners, brand managers"]
    K["Warehouse keepers"]
    E["Service engineers"]
    A["Administrators"]
  end
  C["Integrations<br/>(curl, scripts; sign in as a user)"]
  subgraph smartspare["SmartSpare"]
    G["Gateway (BFF)<br/>web app, /bff, /api, /scalar, /openapi"]
    S["Six module services<br/>Identity · Inventory · Fleet<br/>Procurement · Forecasting · Reporting"]
    DB[("PostgreSQL<br/>a schema per module")]
    MQ[["RabbitMQ<br/>integration events"]]
  end
  O["Grafana Cloud<br/>logs, metrics, traces"]
  people -->|HTTPS, cookie| G
  C -->|HTTPS, cookie| G
  G -->|internal token| S
  S --> DB
  S <--> MQ
  G -. OpenTelemetry .-> O
  S -. OpenTelemetry .-> O
```

- **One public entry:** the gateway, which is also the BFF: it serves the web app, signs users in, and forwards `/api`
  calls to the services. Nothing else is reachable from outside ([ADR 0015](../../adr/0015-deployment-topology-microservices-behind-yarp-gateway.md)).
- **Locally** the full system starts with `--topology services`. For fast development and tests the services' modules can
  also run in one process (`SmartSpare.Host`) with the same API; it is never deployed.
- **Component diagram** of the deployment: [architecture.svg](../../architecture/diagrams/architecture.svg) (editable as
  [architecture.drawio](../../architecture/diagrams/architecture.drawio)); the Azure resources are in
  [ARCHITECTURE_DECISIONS.md, section 8](../../architecture/ARCHITECTURE_DECISIONS.md#8-azure-and-delivery).

## Modules and their resources

Each module owns its data and its part of the API, under `/api/v1/{module}/`, and publishes its own OpenAPI document.

| Module | Owns | Main resources | Reference |
|---|---|---|---|
| Session (the BFF, not a module) | the sign-in and the session | `/bff/login`, `/bff/logout`, `/bff/me`, `/bff/antiforgery`, `/bff/version` | [bff](../reference/bff.md) |
| Identity | employees, positions, roles and permissions, accounts | `/users`, `/employees`, `/positions`, `/roles`, `/permissions`, `/me/password` | [identity](../reference/identity.md) |
| Inventory | the parts catalogue, hubs and routes, the stock ledger, transfers, imports | `/parts`, `/brands`, `/manufacturers`, `/warehouses`, `/warehouse-routes`, `/stock`, `/movements`, `/stock-adjustments`, `/sales`, `/transfers`, `/imports`, `/part-analogues`, `/exceptional-demand` | [inventory](../reference/inventory.md) |
| Fleet | customers, machines, maintenance plans, service orders | `/customers`, `/machines`, `/machine-models`, `/service-works`, `/maintenance/due`, `/maintenance-plans`, `/service-orders` | [fleet](../reference/fleet.md) |
| Procurement | suppliers and prices, purchase orders, goods receipts | `/suppliers`, `/supplier-parts`, `/purchase-orders`, `/goods-receipts`, `/approval-thresholds`, `/lead-time-policy` | [procurement](../reference/procurement.md) |
| Forecasting | models, forecast runs, recommendations and their decisions | `/models`, `/runs`, `/recommendations`, `/series`, `/policy`, `/predictions` | [forecasting](../reference/forecasting.md) |
| Reporting | the KPI dashboard and the audit ledger (read-only) | `/kpis`, `/audit` | [reporting](../reference/reporting.md) |

**How the modules depend on each other:** a module never calls another's database; it reads its own copies, kept
current by integration events. The dependency map, every arrow labelled with its events, is
[MODULE_INTEGRATION.md, section 1](../../architecture/MODULE_INTEGRATION.md#1-module-context); what that means for a
client is in [asynchronous operations](asynchronous-operations.md).

## The life of a request

What one write, for example `POST /api/v1/procurement/purchase-orders`, goes through behind the gateway:

```mermaid
sequenceDiagram
  autonumber
  participant C as Client
  participant G as Gateway (BFF)
  participant S as Procurement service
  participant H as Handler and decorators
  participant DB as PostgreSQL
  C->>G: POST /api/v1/procurement/purchase-orders<br/>cookie, X-XSRF-TOKEN, JSON body
  G->>G: forwarded headers from the platform's proxy only
  G->>G: session cookie (401 SS-AUTH-003) and the 30-second session check
  G->>G: antiforgery check (400 SS-AUTH-002)
  G->>S: forward with a 2-minute internal token (cookie removed)
  S->>S: validate the token; policy = the permission (403 SS-AUTH-004)
  S->>S: rate limit, where the endpoint has one (429 SS-AUTH-005)
  S->>H: command
  H->>H: validation (400 Validation, with the fields)
  H->>DB: one transaction: session context (user, roles, hub),<br/>the change, the outbox row
  DB->>DB: triggers check the permission again (SS301),<br/>constraints and business rules (SS1xx-SS5xx)
  DB-->>H: committed, or a refusal mapped to its code
  H-->>S: Result
  S-->>G: 201 + Location, or a ProblemDetails with code and traceId
  G-->>C: the same answer
  Note over S,DB: after the commit the outbox dispatcher publishes the event to RabbitMQ
```

- A **read** takes the same path without antiforgery, validation of a body, or the outbox.
- In the local `SmartSpare.Host` the steps are the same, in one process: the cookie authenticates the module endpoint directly,
  and the antiforgery check is an endpoint filter.
- The **trace id** of the request runs through every step, the database commands included, and comes back in every
  error as `traceId` ([TRACING.md](../../operations/TRACING.md)).

## Where to go next

- [Authentication and authorization](authentication.md): the first two steps above in depth.
- [Errors](errors.md): every answer the steps above can give.
- [Asynchronous operations](asynchronous-operations.md): what happens after the commit, and the multi-step workflows.
- [Best practices](../guides/best-practices.md): how a client should use all of this.
