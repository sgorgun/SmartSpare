# SmartSpare — API documentation (moved)

The API documentation moved to **[docs/api/](../api/README.md)** on 10 December 2026, split by topic after the expert
review. This page stays so that existing links keep working. Where each section of the former page went:

| Former section | Now |
|---|---|
| 1. Where to find it | [docs/api/README.md, "Where to find the documentation"](../api/README.md#where-to-find-the-documentation) |
| 2. How the documents are produced | [concepts/documentation-strategy.md](../api/concepts/documentation-strategy.md) |
| The endpoint table | one page per document in [docs/api/reference/](../api/reference/), for example [inventory.md](../api/reference/inventory.md) |
| 3. Conventions: versioning | [concepts/versioning.md](../api/concepts/versioning.md) |
| 3. Conventions: errors and status codes | [concepts/errors.md](../api/concepts/errors.md) |
| 3. Conventions: lists and paging | [concepts/pagination.md](../api/concepts/pagination.md) |
| 4. Authentication, and the permission rules | [concepts/authentication.md](../api/concepts/authentication.md) |
| 5. Tests | [concepts/documentation-strategy.md, "Tests"](../api/concepts/documentation-strategy.md#tests) |

New since the move: the version-controlled OpenAPI files in [docs/api/schemas/](../api/schemas/), checked against the
code and linted in CI.
