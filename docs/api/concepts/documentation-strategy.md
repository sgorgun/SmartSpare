# Documentation strategy

How the SmartSpare API is documented: the tools, the standards, where each kind of content lives and the checks that keep
it true. The entry page is [docs/api/README.md](../README.md).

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
