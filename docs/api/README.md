# SmartSpare API documentation

The SmartSpare HTTP API: six module APIs under `/api/v1/{module}/` and the session endpoints under `/bff/`. Start here.
Every page below is written against the code, and the checks in [Checks that keep it true](#checks-that-keep-it-true)
fail the build when they drift apart.

## Contents

| Folder | What it holds | Read it when |
|---|---|---|
| [`guides/`](guides/) | [Getting started](guides/getting-started.md) (run it, get a session, first call), the [integration tutorial](guides/integration-tutorial.md) (one workflow end to end with `curl`) the [best practices](guides/best-practices.md) for clients, the [mock server](guides/mock-server.md) and the [sandbox](guides/sandbox.md) | you are new to the API |
| [`reference/`](reference/) | One page per OpenAPI document: every operation with its permission, responses and error codes | you need the exact contract of an endpoint |
| [`examples/`](examples/README.md) | A recorded request and response for every operation, typical and error cases | you want to see a real exchange before you write one |
| [`schemas/`](schemas/) | The OpenAPI 3.1 specification files, exported from the code and version-controlled | you generate a client, diff two versions or load the API into a tool |
| [`concepts/`](concepts/) | How the API behaves as a whole: authentication, errors, pagination, versioning, how this documentation is made | you design a client or review the API |

**Reference pages**, one per document:

| Document | Base path | Reference | Examples | Specification |
|---|---|---|---|---|
| Session (BFF) | `/bff` | [reference/bff.md](reference/bff.md) | [examples/bff.md](examples/bff.md) | [schemas/bff.json](schemas/bff.json) |
| Identity | `/api/v1/identity` | [reference/identity.md](reference/identity.md) | [examples/identity.md](examples/identity.md) | [schemas/identity.json](schemas/identity.json) |
| Inventory | `/api/v1/inventory` | [reference/inventory.md](reference/inventory.md) | [examples/inventory.md](examples/inventory.md) | [schemas/inventory.json](schemas/inventory.json) |
| Fleet | `/api/v1/fleet` | [reference/fleet.md](reference/fleet.md) | [examples/fleet.md](examples/fleet.md) | [schemas/fleet.json](schemas/fleet.json) |
| Procurement | `/api/v1/procurement` | [reference/procurement.md](reference/procurement.md) | [examples/procurement.md](examples/procurement.md) | [schemas/procurement.json](schemas/procurement.json) |
| Forecasting | `/api/v1/forecasting` | [reference/forecasting.md](reference/forecasting.md) | [examples/forecasting.md](examples/forecasting.md) | [schemas/forecasting.json](schemas/forecasting.json) |
| Reporting | `/api/v1/reporting` | [reference/reporting.md](reference/reporting.md) | [examples/reporting.md](examples/reporting.md) | [schemas/reporting.json](schemas/reporting.json) |

**New to the API?** Read [getting started](guides/getting-started.md), then the
[integration tutorial](guides/integration-tutorial.md). Try calls in the [sandbox](guides/sandbox.md), or against the
[mock server](guides/mock-server.md) without running anything.

**Concepts:**

- [Architecture overview](concepts/architecture-overview.md): the system context, the modules and their resources, the
  life of a request through the gateway and a service.
- [Authentication and authorization](concepts/authentication.md): the BFF session cookie, the antiforgery token, the
  internal token behind the gateway, permissions and scopes, security notes for clients.
- [Errors](concepts/errors.md): the ProblemDetails body, every code and its HTTP status, and what to do about it.
- [Pagination, sorting and lists](concepts/pagination.md): `page` and `pageSize`, `PagedResponse<T>`, sorting, the
  keyset-paged audit ledger, `take` and `limit`.
- [Versioning strategy](concepts/versioning.md): `/api/v1`, what is breaking, deprecation, how changes are recorded.
- [Rate limits](concepts/rate-limits.md): every limiter, its limit and window, the 429 answer, and what has none.
- [Caching and freshness](concepts/caching.md): `ETag`, `If-None-Match` and 304, the static files' `Cache-Control`, the
  server-side cache and how stale each cached read can be.
- [Idempotency, concurrency and safe retries](concepts/idempotency.md): `ETag`/`If-Match`, what is safe to repeat, the
  delivery guarantees between modules.
- [Asynchronous operations, workflows and events](concepts/asynchronous-operations.md): the forecast run as
  request-reply, transfers and purchase orders step by step, what clients see of the events.
- [Contract tests](concepts/contract-tests.md): the tests that pin the public API and the contracts between services,
  and what Pact-style tests would add.
- [Documentation strategy](concepts/documentation-strategy.md): tools, standards, naming and writing conventions, the
  checks that keep the pages true, and the known gaps.

**Release notes:** every change by release in the [CHANGELOG](../../CHANGELOG.md) (with "Breaking changes" for the API),
and the [GitHub releases](https://github.com/sgorgun/SmartSpare/releases); how versions are kept in
[versioning](concepts/versioning.md).

## How to read the reference

Each reference page has one table. A row is one operation, or a group of operations on the same resource:

- **Operation**: the method and the absolute path, for example `GET /api/v1/inventory/parts/{id}`. `GET/PUT` means both
  methods on the path. A query string lists the query parameters, for example `?search&page&pageSize`; it is not part of
  the path. The prose after the colon says what the operation does and the rules it enforces.
- **Permission**: the permission of the code catalogue (`<Module>.<Resource>.<Action>`, ADR 0028) the caller needs. "Hub
  scope" or "brand scope" means the permission applies only to the caller's own hubs or brands. "DB twin" names the
  database function or trigger that checks the same permission again ([authentication](concepts/authentication.md)).
- **Responses**: every status the operation answers, separated by semicolons. A type after a status is the body
  (`200 PartDto`); a code after it is the `code` of the ProblemDetails body (`404 Inventory.PartNotFound`; see
  [errors](concepts/errors.md)). `ETag` means the response carries the record's version, which a later write sends back
  in `If-Match`.

The specification file of the document has the full detail the table summarises: every parameter, every field of every
request and response with its description, and examples.

## Where to find the documentation

| | Gateway (production, `--topology services`) | `SmartSpare.Host` (local development) |
|---|---|---|
| Scalar reference | `https://localhost:7090/scalar` locally; `<gateway>/scalar` in Azure | `https://localhost:7080/scalar` |
| Session document | `/openapi/bff.json`, generated by the gateway itself | the same path |
| Module documents | `/openapi/identity.json`, `/openapi/inventory.json`, `/openapi/fleet.json`, `/openapi/procurement.json`, `/openapi/forecasting.json`, `/openapi/reporting.json`, proxied to each service | the same paths |
| Specification files | [`docs/api/schemas/*.json`](schemas/) in this repository | the same files |
| Static reference pages | the `api-reference` artifact of CI's "Docs and repository checks" job, or `tools/check.sh api-html` | the same |

**Open it locally:**

```bash
dotnet run --project src/SmartSpare.AppHost -- --topology services  # the gateway and the six services
# or
dotnet run --project src/SmartSpare.AppHost                         # fast development start: SmartSpare.Host
```

Then open `/scalar` on the host or the gateway (the Aspire dashboard lists the URL). No sign-in is needed to read the
documentation. To try a request from Scalar, sign in to the web app in the same browser first
([authentication](concepts/authentication.md)). The document of one module can also be fetched directly, for example
`curl -k https://localhost:7080/openapi/identity.json`.

**Without running anything:** the files in [`schemas/`](schemas/) are the same documents. Any OpenAPI 3.1 tool reads
them. To render them as static pages, run `tools/check.sh api-html` (Node.js 22 or later): it writes one Redoc page per document
to `artifacts/api-reference/`. Every CI run on a pull request that touches the API or the docs uploads the same pages as
the `api-reference` artifact.

## The specification files

[`schemas/`](schemas/) holds one OpenAPI 3.1 document per module and one for the session endpoints, as JSON with
two-space indents:

- **Generated, never edited by hand.** `tools/export-openapi.sh` builds `SmartSpare.Host` in memory (no database) and writes
  exactly what it serves at `/openapi/{name}.json`. Run it after any change to an endpoint, its examples or its
  descriptions, and commit the result in the same pull request.
- **Drift check.** `ApiSpecificationFileTests` (in CI's "Build and test") generates the documents again, adds the
  [recorded examples](examples/README.md), and fails when a committed file differs, with the first differing line and the
  command to run.
- **Lint.** Redocly CLI checks the files against [`redocly.yaml`](redocly.yaml) (`tools/check.sh api-lint`, CI's "Docs
  and repository checks"), with zero problems allowed. Each rule that is changed, and each problem accepted in
  [`.redocly.lint-ignore.yaml`](.redocly.lint-ignore.yaml), carries its reason in the file
  ([documentation strategy](concepts/documentation-strategy.md#lint-rules-and-their-exceptions)).

## Conventions in brief

- **Versioning:** business endpoints live under `/api/v1/{module}/`; a breaking change would get `/api/v2/` beside it
  ([versioning](concepts/versioning.md)).
- **Authentication:** a browser session through the BFF: the HttpOnly cookie `__Host-SmartSpare`, and the antiforgery
  header `X-XSRF-TOKEN` on every unsafe request. No API keys, no bearer tokens for clients
  ([authentication](concepts/authentication.md)).
- **Errors:** RFC 9457 ProblemDetails with a stable `code` and the `traceId` ([errors](concepts/errors.md)).
- **Lists:** `page` from 1, `pageSize` 25 by default and at most 100 for most lists, answered as `PagedResponse<T>`
  ([pagination](concepts/pagination.md)).
- **Rate limits:** sign-in, the file imports, "try a series" and the documentation only; no API-wide limit
  ([rate limits](concepts/rate-limits.md)).
- **Retries:** reads are safe, updates use `If-Match`, actions refuse a repeat, creates have no idempotency key yet
  ([idempotency](concepts/idempotency.md)).
- **JSON:** the ASP.NET Core web defaults (camelCase properties, ISO 8601 dates); request and response types are the
  records of `SmartSpare.ApiContracts`, shared with the web client.
- **Optimistic concurrency:** catalogue reads return an `ETag`; writes send it back in `If-Match` and get 409 when the
  record changed in between.

## Checks that keep it true

| Check | Where it runs | What it fails on |
|---|---|---|
| `ApiDocumentationTests.The_reference_page_of_each_document_lists_exactly_its_operations` | "Build and test" | a generated operation missing from its reference page, or a page naming an operation that does not exist |
| `ApiSpecificationFileTests` | "Build and test" | a committed specification file that differs from the generated document |
| `tools/check.sh api-lint` (Redocly CLI) | "Docs and repository checks" | any lint problem in the committed specification files, the recorded examples included |
| `tools/api_examples.py check` | "Docs and repository checks", `tools/check.sh quick` | an example of an operation or status the documents do not declare, or an operation without a typical or an error example and no reason in [`examples/gaps.json`](examples/gaps.json) |
| `IntegrationTutorialTests` | "Integration tests" | any step of the [integration tutorial](guides/integration-tutorial.md) that no longer works as written |
| `tools/check.sh docs` | "Docs and repository checks" | a broken relative link in these pages |

The other tests of the documents (anonymous access, no internal paths, examples, the Scalar page's CSP) are listed in
[documentation strategy](concepts/documentation-strategy.md#tests).
