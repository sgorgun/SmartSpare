# Errors

Errors follow RFC 9457 ProblemDetails (`application/problem+json`). Every error response carries:

- `status`, `title` and `detail`;
- `traceId`, the W3C trace id, shown to users as "Reference" ([TRACING.md](../../operations/TRACING.md));
- a stable `code`:

| Code | Status | Meaning |
|---|---|---|
| `SS-AUTH-001` | 400 | Sign-in failed (the same for every cause) |
| `SS-AUTH-002` | 400 | Missing or invalid antiforgery token on an unsafe request |
| `SS-AUTH-003` | 401 | No valid session |
| `SS-AUTH-004` | 403 | Signed in, but the policy or brand scope doesn't allow it |
| `SS-AUTH-005` | 429 | Too many attempts; see `Retry-After` |
| `SS-SYS-001` | 503 | A service the request needs didn't answer (gateway topology) |
| `SS100`–`SS402` | 400–422 | Business rules enforced by the database, mapped by `DatabaseErrorMapper`; the full list is in [DATABASE_DESIGN.md §6.3](../../database/DATABASE_DESIGN.md#63-triggers-functions-and-procedures-business-logic) (SS104, a reading in the future, since stage 6) |
| `<Module>.<Error>` | 400–422 | Module errors from `Result<T>`, for example `Identity.InvalidCredentials` |

The codes are defined in [`ProblemCodes`](../../../src/Web/SmartSpare.ApiContracts/ProblemCodes.cs) and the module error
classes; `ProducesProblem` declares them per endpoint, and each [reference page](../README.md#reference-pages) lists them
per operation.

## Status codes

`Result<T>` maps to 200 with a body or 204 without one; its errors to 400 (validation), 403, 404, 409 (conflict) and 422
(business rule) ([`ResultHttpExtensions`](../../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ResultHttpExtensions.cs));
authentication gives 401, the rate limiter 429, an unreachable service 503. Creating endpoints (stages 5–9) answer 201
with `Location`.
