# Session (BFF) API reference

Every operation of the `bff` OpenAPI document, one row per operation or group of related operations. The specification
itself is [`schemas/bff.json`](../schemas/bff.json) (OpenAPI 3.1, exported from the code and checked against it in CI);
the same document is served at `/openapi/bff.json` and rendered by Scalar at `/scalar` (entry "Session (BFF)"). How to
read this table, and the conventions every row relies on, are in the [API documentation's entry page](../README.md#how-to-read-the-reference).

Base path: `/bff`. These are the BFF's own endpoints, not a module's: they exist in the gateway and in the local `SmartSpare.Host`.

| Operation | Permission (ADR 0028) | Responses |
|---|---|---|
| `POST /bff/login`: sign in | anonymous, rate-limited | 204; 400 `SS-AUTH-001` or `SS-AUTH-002`; 429 `SS-AUTH-005` with `Retry-After` |
| `POST /bff/logout`: sign out | signed in | 204; 400 `SS-AUTH-002`; 401 `SS-AUTH-003` |
| `GET /bff/me`: the current user | anonymous | 200 (`isAuthenticated` false when anonymous) |
| `GET /bff/version`: the version this deployment runs, the release tag after a release deploy, otherwise the commit (ADR 0009 amendment 6; shown in the footer) | anonymous | 200 `AppVersionResponse` (`development` and null where no deploy set them) |
| `GET /bff/antiforgery`: a request token | anonymous | 200 |
