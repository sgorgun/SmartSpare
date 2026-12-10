# Contract tests

SmartSpare has two kinds of contract: the **public HTTP API**, between the API and its clients, and the **internal
contracts** between its services (integration events over RabbitMQ, and the gateway's calls to Identity). These tests
pin them. None is a Pact test; the last section says what Pact-style consumer-driven tests would add.

## The public HTTP API

| Test or check | What it guarantees | Runs in |
|---|---|---|
| `ApiSpecificationFileTests` | The committed OpenAPI files ([schemas/](../schemas/)) are exactly what the code serves: a contract change is visible in the pull request's diff, never silent. | "Build and test" |
| Redocly lint with example validation (`tools/check.sh api-lint`) | The documents are valid OpenAPI 3.1, and every example in them, the recorded responses of the real API included, conforms to its schema: what the API answers matches what the contract says it answers. | "Docs and repository checks" |
| `tools/api_examples.py check` | Every operation has a recorded typical and error exchange, and no recording shows a status its document does not declare. | "Docs and repository checks" |
| `tools/api_reference_check.py` | The reference pages state the statuses the documents declare, and each error code under the status the code gives it. | "Docs and repository checks" |
| `ApiDocumentationTests` | Each document lists only its module's versioned paths, never `/internal`; the reference pages name exactly the documented operations; every `/api/v1` endpoint requires authorization. | "Build and test" |
| `UnauthenticatedOperationTests` | The documents' security requirement holds: every operation that needs a session answers 401 `SS-AUTH-003` without one. | "Build and test" |
| `IntegrationTutorialTests`, `RecordLifecycleTests`, `OwnDatabaseLifecycleTests` | The documented workflows and lifecycle steps work end to end on real data. | "Integration tests" |
| `tools/check.sh api-mock` | A client can develop against the contract alone: the mock served from the committed files answers the recorded examples ([mock server](../guides/mock-server.md)). | "Docs and repository checks" |
| `ContractValidatorTests` and the validators in `SmartSpare.ApiContracts` | The web client and the server apply the same validation rules to the same request records ([ADR 0006](../../adr/0006-frontend-blazor-wasm-mudblazor-bff.md)). | "Build and test" |

## Between the services

| Test | What it guarantees | Runs in |
|---|---|---|
| `EventContractTests`, `KitIssueContractTests` (Inventory unit tests) | Each integration event Inventory publishes keeps its wire format: the outbox type name and the JSON of the payload, with a round trip through the outbox. | "Build and test" |
| `TopologyNamingTests` | Exchanges, routing keys (`<Event>.v<N>`) and queue names follow [ADR 0017](../../adr/0017-rabbitmq-integration-event-transport.md) §2, so a publisher and its consumers meet on the broker. | "Build and test" |
| `RabbitMqTransportTests` | Through a real RabbitMQ: an event is consumed once and acknowledged, an unrouted one stays in the outbox, a failing consumer is dead-lettered after the delivery limit, declarations survive restarts, and the trace continues to the consumer. | "Integration tests" |
| The topology tests (`TopologyTests`, `FleetTopologyTests`, `GoodsReceiptTopologyTests`, `RecommendationTopologyTests`, `ResponsibilityTopologyTests`) | Real flows across separately hosted services over RabbitMQ and through the real gateway: sign-in, a reading drafting a kit reservation, a goods receipt moving stock exactly once, a recommendation's transfer and its answer, an assignment reaching Identity; `/internal` and health never reachable through the gateway. | "Topology test" |
| The architecture tests | A module references only other modules' `Contracts` projects, so the event records and query interfaces in `Contracts` are the only coupling ([ADR 0003](../../adr/0003-module-boundaries-and-integration-events.md)). | "Build and test" |

The event records themselves are the shared contract: publisher and consumer compile against the same C# record in the
publisher's `Contracts` project, so a field renamed on one side fails the build of the other.

## What Pact-style consumer-driven tests would add

Pact turns the direction around: each **consumer** records the requests it makes and the parts of the responses it
reads, and the **provider** replays those expectations in its own build. Compared with the tests above, that would add:

- **Knowing what clients use.** The tests above prove the API matches its own description; Pact would prove a change
  keeps working for each named client, and show which fields nobody reads before one is removed.
- **Contracts for separately released clients.** Today the only client, the web app, is built and released with the
  API from one repository and one shared `ApiContracts` project, so it cannot fall out of step; an external integration
  could, and Pact would catch it before release.
- **Events checked from the consumer's side** across repositories, which matters once a consumer lives outside this
  solution (today every consumer compiles against the publisher's record).

It is not built: with one client released together with the API, the shared records and the checks above cover the
same risk (owner, 10 December 2026, decision 16). It becomes worth adding with the first external client.
