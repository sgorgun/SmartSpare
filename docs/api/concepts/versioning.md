# Versioning strategy

How the API is versioned, what counts as a breaking change, how a change is introduced, deprecated and recorded. The
principle is [ADR 0012](../../adr/0012-evolvability-principles.md): the versioned HTTP API is a stable contract,
described by OpenAPI.

## What is versioned

| Surface | Version | Rule |
|---|---|---|
| Business endpoints | **in the path**: `/api/v1/{module}/...` | The contract this documentation describes. All six modules are at v1. |
| Session endpoints | none: `/bff/...` | The BFF's own plumbing (sign-in, antiforgery, the current user), not the business API ([ADR 0019](../../adr/0019-public-api-documentation.md), amendment 1). They change only together with the web client, in one release. |
| Operational endpoints | none: the diagnostics probe (`POST /api/identity/diagnostics/probe`); the stub `/api/{module}/ping` endpoints were removed (#55) | Must carry `.AsOperational()`; `Every_unversioned_module_endpoint_is_marked_operational` fails otherwise, so no business endpoint escapes versioning. Not in the documents. |
| Service-to-service | `/internal/v1/{module}/...` | Never routed by the gateway (route-table test) and never documented. |
| Integration events | in the routing key: `<Event>.v<N>` | Consumed only inside SmartSpare ([asynchronous operations](asynchronous-operations.md)). |

The version is in the path only: there is no version header or query parameter. Each OpenAPI document has
`info.version` `v1`. The gateway routes the versioned and the operational paths by literal module name:
`/api/v1/inventory/{**rest}` and `/api/inventory/{**rest}`.

## Breaking and non-breaking changes

**Breaking** (needs a new version, or an announced change before the release; see below):

- removing or renaming an endpoint, a field, a query parameter or an enum value;
- changing a field's type, format or meaning, or making an optional field or parameter required;
- a new required request field;
- a different status code or error `code` for the same situation;
- a stricter validation rule that refuses requests accepted before;
- a different default (for example a page size) or a different order of a list.

**Not breaking:**

- a new endpoint, a new optional parameter or a new response field (clients must ignore fields they do not know);
- a new error `code` for a situation that was not reachable before;
- a new enum value in a response, where the field's description says the list can grow;
- clearer summaries, descriptions and examples.

## How a breaking change is introduced

1. **A new version beside the old one:** the changed operations are published under `/api/v2/{module}/...`, and v1 stays
   until its clients have moved. Both are documented, each in its own document.
2. **Deprecation:** the old operation is marked deprecated in its OpenAPI description (`deprecated: true`), the CHANGELOG
   names it under "Deprecated" with the replacement, and it is removed in a later release, under "Removed".
3. **Before the first production release** (the current stage of SmartSpare, until the defence): there are no external
   clients, and the web client is released with the API. So a breaking change is made in place and recorded instead,
   under "Breaking changes" in the CHANGELOG's `[Unreleased]` section in the same pull request (standing rule; for
   example the brand-scope and purchase-order changes listed under 0.7.0).

No operation is deprecated and no v2 exists today.

## How changes are recorded

- **The specification files** in [`schemas/`](../schemas/) are exported from the code and checked against it in every
  build, so every contract change shows in the pull request's diff of `docs/api/schemas/*.json`, and the history of a
  file is the history of that document.
- **The CHANGELOG** ([CHANGELOG.md](../../../CHANGELOG.md)) lists each change by release in the
  [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) sections: Added, Changed, Deprecated, Removed, Fixed, and
  "Breaking changes" for the API and SQL changes a client must act on.
- **Releases** follow [Semantic Versioning](https://semver.org/) as `v0.<stage>.0` tags; every release's notes come from
  the CHANGELOG. During the 0.x series a minor release may contain breaking changes, always listed.
- **The reference pages** change in the same pull request as the endpoint (standing rule); their drift guard fails
  otherwise.

## Known limitations

- Deprecation is a documentation process only: no `Deprecation` or `Sunset` response header is sent.
