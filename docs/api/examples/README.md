# Examples

A recorded request and response for every operation of the API: one typical case and up to two error or edge cases, each
with its status, headers and body. One page per document; each page links its [reference](../README.md#reference-pages).

| Document | Examples | Machine-readable |
|---|---|---|
| Session (BFF) | [bff.md](bff.md) | [bff.json](bff.json) |
| Identity | [identity.md](identity.md) | [identity.json](identity.json) |
| Inventory | [inventory.md](inventory.md) | [inventory.json](inventory.json) |
| Fleet | [fleet.md](fleet.md) | [fleet.json](fleet.json) |
| Procurement | [procurement.md](procurement.md) | [procurement.json](procurement.json) |
| Forecasting | [forecasting.md](forecasting.md) | [forecasting.json](forecasting.json) |
| Reporting | [reporting.md](reporting.md) | [reporting.json](reporting.json) |

The same examples are in the [specification files](../schemas/) as named examples (`recorded-200`, `recorded-404`, ...)
beside the example each endpoint declares in the code (`declared`).

## Where they come from

No example here is typed by hand. They are real exchanges with the API:

1. While CI runs the tests, `ExchangeRecorder` (in the host's integration tests, switched on by
   `SMARTSPARE_CAPTURE_EXAMPLES`) records every request the local `SmartSpare.Host` answers. It keeps the method, the path, the route
   pattern, the request body and `If-Match`, the status, the response body, and `Location`, `ETag` and `Retry-After`. The
   records go up with the test results (artifacts `test-results` and `integration-test-results-N`, folder
   `api-exchanges`).
2. `python tools/api_examples.py pick <folders>` reads them. Per operation it keeps one typical exchange (2xx) and up to
   two error exchanges with different statuses, the most specific first (422, 409, 404, 400, 403, 413, 429, 401). Among
   candidates it prefers a body that is not empty, then the shortest.
3. `tools/export-openapi.sh` adds them to the specification files.

The data is the tests' synthetic data and the demo dataset (ADR 0019 §3: no real or personal data). Two edits, and only
these: a password field is replaced by `<password>` when it is recorded, and an array longer than three elements keeps its
first three (a text body keeps its first eight lines). Ids, times, versions and trace ids are those of the recorded run.

## Checks

`python tools/api_examples.py check` (CI's "Docs and repository checks" and `tools/check.sh quick`) fails when:

- an example names an operation that its document no longer has, or a status the operation does not declare;
- an operation has no typical or no error example, unless [gaps.json](gaps.json) gives the reason.

`ApiSpecificationFileTests` fails when the specification files lack the examples of this folder. To refresh the examples
after an API change, download the test-result artifacts of a green CI run on the branch, then run
`python tools/api_examples.py pick <the artifact folders>` and `tools/export-openapi.sh`, and commit both.
