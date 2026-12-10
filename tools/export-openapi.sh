#!/usr/bin/env bash
# =============================================================================
# Exports the OpenAPI documents of the six modules and of the session endpoints into docs/api/schemas/*.json
# (docs/api/README.md, "The specification files"): the single host generates them in memory, without a database,
# exactly as it serves them at /openapi/{name}.json, and ApiSpecificationFileTests writes them with two-space indents.
#
#   tools/export-openapi.sh            # build the host test project and export
#   tools/export-openapi.sh --no-build # export from the last Release build
#
# CI runs the same test without the variable: it fails when a committed file differs from the generated document
# (the drift check, in "Build and test"). Lint the result with: tools/check.sh api-lint
# =============================================================================
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

PROJECT=tests/SmartSpare.Host.IntegrationTests
BUILD=()
if [ "${1:-}" = "--no-build" ]; then
  BUILD=(--no-build)
fi

mkdir -p docs/api/schemas
SMARTSPARE_EXPORT_OPENAPI=1 dotnet test "$PROJECT" "${BUILD[@]}" --configuration Release \
  --filter "FullyQualifiedName~ApiSpecificationFileTests"
echo "Exported:"
ls -l docs/api/schemas/*.json
