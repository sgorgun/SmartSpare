# Versioning

The versioned HTTP API is a stable contract ([ADR 0012](../../adr/0012-evolvability-principles.md)):

- Business endpoints live under `/api/v1/{module}/...`. A breaking change gets `/api/v2/...` beside v1.
- Operational endpoints (`/api/{module}/ping`, diagnostics) are unversioned and must carry `.AsOperational()`. The test
  `Every_unversioned_module_endpoint_is_marked_operational` fails otherwise, so no business endpoint escapes versioning.
- The gateway routes both with literal module names: `/api/v1/inventory/{**rest}` and `/api/inventory/{**rest}`.
- `/internal/v1/{module}/...` is for service-to-service calls only. It is never routed by the gateway (route-table test)
  and never documented.

Breaking changes merged before the expert review are listed in the [CHANGELOG](../../../CHANGELOG.md) under
"Breaking changes", and every change of a document shows in the diff of its [specification file](../schemas/).
