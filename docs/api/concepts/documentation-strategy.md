# Documentation strategy

How the SmartSpare API is documented: the tools, the standards, where each kind of content lives and the checks that keep
it true. The entry page is [docs/api/README.md](../README.md).

## At a glance

| Question | Answer |
|---|---|
| What is the source of truth? | The code: each endpoint declares its summary, description, parameters, responses, error codes and examples next to its mapping, and the request and response records describe every field. |
| Which standard? | OpenAPI 3.1 for the contract, RFC 9457 ProblemDetails for errors, RFC 9110 status codes, Markdown and Mermaid for the prose and diagrams. |
| Which tools? | `Microsoft.AspNetCore.OpenApi` (generation, no Swashbuckle), Scalar (interactive reference, served), Redocly CLI (lint and static pages, pinned in `tools/check.sh`), `tools/export-openapi.sh`, `tools/api_examples.py`, `tools/api_reference_check.py`. |
| Where does each kind of content live? | [README](../README.md): the entry and the contents. [guides/](../guides/): tasks, step by step. [reference/](../reference/): every operation. [examples/](../examples/README.md): recorded exchanges. [concepts/](./): how the API behaves as a whole. [schemas/](../schemas/): the machine-readable contract. |
| How is it kept true? | Every page that states a fact about the code is checked against it in CI ([checks](#tests)): the operations, the statuses and codes, the specification files, the examples and the tutorial. |
| When is it updated? | In the pull request that changes the endpoint (standing rule): the code annotations, the exported files, the reference row and, for a breaking change, the CHANGELOG. |

## Conventions

**Naming** (the API):

- Paths: `/api/v1/{module}/{resource}` with plural, kebab-case resources (`/purchase-orders`, `/warehouse-routes`), the
  id as a path segment (`/purchase-orders/{id}`), and actions that are state transitions as a POST to a verb
  (`.../approve`, `.../submit`, `.../archive`), never as a PUT of a status.
- Query parameters and JSON fields: camelCase (`pageSize`, `warehouseId`); dates and times in ISO 8601; ids as numbers
  or UUIDs as the record has them; enumerations as strings, whose values each field's description lists (they are not
  uniform: purchase-order statuses are camelCase, `pendingApproval`; forecasting states are PascalCase, `Running`).
- Error codes: `SS-AUTH-*` and `SS-SYS-*` for the platform, `SSnnn` for the database's rules, `<Module>.<Error>` for the
  modules ([errors](errors.md)).
- Permissions: `<Module>.<Resource>.<Action>` (ADR 0028).
- Operation ids (`operationId`): PascalCase verb and noun, unique per document (`CreatePurchaseOrder`); tags group
  operations by resource and each has a description.

**Writing** (the pages):

- Plain English, short sentences, the present tense, one fact per sentence; English only in the repository (ADR 0010).
- Every reference row names the operation as `METHOD /absolute/path` in backticks (the drift guard reads them), the
  permission, and every response as `status Type` or `status Code`, separated by semicolons.
- Every example is a recorded exchange; no response body in these pages is typed by hand. Placeholders are written as
  `<name>`; no real password, secret or personal data appears.
- Links are relative and checked (`tools/check.sh docs`); diagrams are Mermaid in the page, or linked from
  `docs/architecture` rather than copied.
- A limitation is written down where it applies, under "Known limitations", with its issue.

## How the documents are produced

```mermaid
flowchart LR
  subgraph service["Each service (and the single host, once per module)"]
    E["Minimal API endpoints<br/>/api/v1/{module}/..."] --> G["Microsoft.AspNetCore.OpenApi<br/>AddOpenApi(module)"]
    G --> F["ShouldInclude: only /api/v1/{module}/<br/>transformers: title, v1, no servers,<br/>examples, ProblemDetails code + traceId,<br/>security schemes, tag descriptions"]
    F --> D["/openapi/{module}.json<br/>OpenAPI 3.1, anonymous"]
  end
  subgraph gateway["Gateway (or the single host)"]
    BE["/bff endpoints"] --> BD["/openapi/bff.json<br/>generated in place"]
    W["/openapi/{module}.json"]
  end
  D -->|"route openapi-{module}, GET only,<br/>no token, cached 10 min"| W
  W --> S["Scalar at /scalar<br/>bff first, then one entry per module"]
  BD --> S
```

- **Generation:** ASP.NET Core 10's built-in `Microsoft.AspNetCore.OpenApi`, no Swashbuckle. [`ApiDocumentation.AddModuleDocuments`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ApiDocumentation.cs) registers one document per module, named after it. The single host registers all six, and a service only its own. [`BffEndpoints.AddBffDocument`](../../../src/BuildingBlocks/SmartSpare.Bff/BffEndpoints.cs) registers the `bff` document in the gateway and the single host, the two hosts that serve `/bff`.
- **What a document contains:** only the module's versioned business endpoints, `/api/v1/{module}/...` (`ShouldInclude`). Left out on purpose (ADR 0019 §3):
  - `/internal/*`, the service-to-service endpoints;
  - operational endpoints: module pings and the diagnostics probe, marked with `.AsOperational()`;
  - health probes;
  - server addresses.
- **Descriptions:** every endpoint declares them next to its mapping:
  - summary and description: `WithSummary`, `WithDescription`;
  - typed responses: `Produces<T>`, `ProducesProblem`, `ProducesValidationProblem`;
  - query and route parameters: `[Description]`;
  - examples: `WithRequestExample`, `WithResponseExample`.

  The request and response records in `SmartSpare.ApiContracts` describe each field with `[Description]`.
  XML documentation comments are not used for this: the documents are built in `SmartSpare.Infrastructure`, which references no module, so the XML-comment generator never sees module code (#97).
- **Shared conventions** ([`OpenApiConventions`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/OpenApiConventions.cs)), applied to every document:
  - the examples declared on the endpoint, serialized with the API's own JSON options;
  - the `code` and `traceId` members of ProblemDetails;
  - the `Retry-After` header of 429 responses;
  - numbers typed as JSON numbers;
  - how each operation authenticates: the `session` cookie scheme unless the endpoint is anonymous, and the `antiforgery`
    header scheme on every unsafe method ([authentication](authentication.md));
  - a description of every tag.

  Examples use the synthetic T001 personas and parts only (ADR 0019 §3).
- **Publication:**
  - Each service maps `/openapi/{module}.json` anonymously.
  - The gateway proxies it through the `openapi-{module}` route: GET only, without the user's token, cached for 10 minutes and rate-limited per client IP ([`GatewayRoutes.cs`](../../../src/Bootstrapper/SmartSpare.Gateway/GatewayRoutes.cs)).
  - The single host serves the same paths with the same cache and limit.
- **Scalar:** [`ApiReference.MapApiReference`](../../../src/BuildingBlocks/SmartSpare.Bff/ApiReference.cs) in both BFF hosts (`Scalar.AspNetCore` 3.2, MIT).
  - Its assets are served locally and its fonts aren't loaded from a CDN.
  - Telemetry, the AI agent, MCP and the hosted developer tools are switched off, so nothing is sent to Scalar's services.
  - Its page has its own CSP, `script-src 'self' 'nonce-…'`, with a fresh 144-bit nonce per response. Every other page keeps the stricter stage 3 policy.

## The specification files

The documents served at `/openapi/{name}.json` are also committed in [`docs/api/schemas/`](../schemas/), so a version of
the API can be read, diffed and loaded into a tool without running anything:

1. `tools/export-openapi.sh` runs `ApiSpecificationFileTests` with `SMARTSPARE_EXPORT_OPENAPI=1`: the single host starts
   in memory without a database and writes each document as JSON with two-space indents.
2. The same test without the variable is the drift check in CI's "Build and test": it fails on the first line that differs
   and names the command to run. A change to `docs/api/schemas/` alone also starts that job (`tools/ci_changes.py`).
3. `tools/check.sh api-lint` lints the committed files with Redocly CLI (version pinned in `tools/check.sh`) and
   [`redocly.yaml`](../redocly.yaml); CI's "Docs and repository checks" runs it and fails on any problem.
4. `tools/check.sh api-html` renders each file as a static Redoc page in `artifacts/api-reference/`; the same job uploads
   them as the `api-reference` artifact.

## Lint rules and their exceptions

The ruleset is Redocly's `recommended`; five rules are raised to errors, and `tools/check.sh api-lint` fails on any
warning as well, so the lint allows zero problems.
Changes to it, each with its reason:

| Rule | Setting | Reason |
|---|---|---|
| `no-empty-servers` | off | ADR 0019 §3: no document names a server address. OpenAPI 3.1 reads an empty `servers` as the single server `/`, the origin the document is served from, which is the intended meaning. |
| `info-license` | off | The repository has no licence file and grants no licence, so a document must not claim one. |
| `operation-4xx-response` | error, three exceptions in [`.redocly.lint-ignore.yaml`](../.redocly.lint-ignore.yaml) | `GET /bff/version`, `GET /bff/me` and `GET /bff/antiforgery` are anonymous, take no parameters and have no rate limit, so they answer 200 to every caller; a declared 4xx would be false. |

The first lint of the exported files (10 December 2026) found real gaps, fixed in the code that builds the documents
([`OpenApiConventions`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/OpenApiConventions.cs)), not silenced:
no operation said how it authenticates (272 operations; now the `session` and `antiforgery` security schemes), and no tag
had a description (20 tags).

## Tests

| Test | What it checks |
|---|---|
| `ApiDocumentationTests` (host integration) | Each module document is anonymous, OpenAPI 3.1, titled, without servers, and lists only that module's `/api/v1` paths; the path filter on business, operational, internal, other-module and health paths; the `inventory` document's operations, parameters, responses, examples and field descriptions; the `bff` document's operations, examples, error codes and `Retry-After`; `code` and `traceId` in the ProblemDetails schema; every `/api/v1` endpoint requires authorization; `/scalar` runs only its nonce script, with a fresh nonce per response and no CDN; other pages keep the stage 3 policy |
| `ApiDocumentationTests.The_reference_page_of_each_document_lists_exactly_its_operations` | Each [reference page](../reference/) names exactly the operations of its document, method and path |
| `ApiSpecificationFileTests` | The committed [specification files](../schemas/) are exactly the generated documents; the documented session cookie is the one the BFF sets |
| `InventoryApiTests` (host integration, PostgreSQL) | Search by part number or description, paging and `totalCount`, literal wildcards, deactivated parts, a part with its stock, 404 `Inventory.PartNotFound`, the warehouses, validation problems, every role allowed, 401 and 403 |
| `ServiceStartTests` | Each service publishes only its own document (404 for others) |
| `GatewayTests` | The gateway proxies module documents anonymously without a token, GET only, and generates the `bff` document itself; `/internal` is never forwarded; the route table can't match `/internal` |
| `TopologyTests` | The Inventory API through the real gateway and service, as the `smartspare_inventory` login, including a 404 ProblemDetails |
| `GatewayUnitTests.Every_unversioned_module_endpoint_is_marked_operational` | No business endpoint outside `/api/v1` |
| `ApiReferenceTest` (Playwright) | `/scalar` renders in Chromium with no CSP violation and no request to another origin |
| `tools/api_reference_check.py` (docs job) | Each reference row's statuses are exactly those its operations declare, and each module code is listed under the status the code gives it |
| `tools/api_examples.py check` (docs job) | Every operation has a recorded typical and error example, or a written reason; no example of an undeclared operation or status |
| `IntegrationTutorialTests` (host integration, demo data) | Every step of the integration tutorial, with its user, paths, bodies and the fields the guide reads |
| `UnauthenticatedOperationTests` | Every operation whose document requires the `session` scheme answers 401 `SS-AUTH-003` without one |
| `RecordLifecycleTests`, `OwnDatabaseLifecycleTests` (host integration) | The archive, restore, CSV dry-run, pin, prediction and override steps succeed as documented; their exchanges are recorded examples |

## Known gaps

What this documentation does not cover yet, on purpose or for lack of time before the code freeze; each with its issue
where work is planned:

- **No `Idempotency-Key`** on creating POSTs ([idempotency](idempotency.md#known-limitations), #566).
- **Rate limits differ by topology** in partition and `Retry-After` ([rate limits](rate-limits.md#known-limitations), #567).
- **`SS503` has two statuses, and gateway proxy failures carry no code** ([errors](errors.md#known-limitations), #568).
- **Three paged orders can tie** ([pagination](pagination.md#known-limitations), #569).
- **The examples are a snapshot** of one CI run: they are checked to name existing operations and declared statuses, not
  re-recorded on every change; refreshing them is a manual step ([examples](../examples/README.md#checks)).
- **The served documents carry the declared examples only**; the recorded examples are in the committed files and the
  example pages (ADR 0019 amendment 2).
- **No SDKs or client libraries** are generated; any OpenAPI 3.1 generator can use the files in [schemas/](../schemas/).
- **No mock server and no contract tests of the Pact kind.** The committed files can be loaded into an OpenAPI mock
  tool, but none is provided or tested here. The contracts are kept by other means: the drift checks above, the topology
  test through the real gateway and two services, and the events' C# records shared by publisher and consumer.
- **The sandbox is local:** the single host with the demo data (`dotnet run --project src/SmartSpare.AppHost`, then
  **Load demo data**; [getting started](../guides/getting-started.md)). The production demo is shared, and its data is
  rebuilt by the owner, not by clients.
- **No machine-to-machine credential**: integrations sign in as a user ([authentication](authentication.md#known-limitations)).
- **No localisation** of the documentation: English only (ADR 0010).
