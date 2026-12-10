#!/usr/bin/env bash
# =============================================================================
# A mock of one SmartSpare API document, served from the committed specification (docs/api/guides/mock-server.md):
# Prism answers every documented operation with the document's examples, the recorded ones included, and validates
# requests against the schemas. Nothing of SmartSpare runs; no database, no sign-in.
#
#   tools/api-mock.sh inventory          # http://127.0.0.1:4010/api/v1/inventory/...
#   tools/api-mock.sh fleet 4020         # another document on another port
#
# Needs Node.js 24.18 or later (Prism's requirement). CI checks it with tools/check.sh api-mock.
# =============================================================================
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PRISM_VERSION=5.16.0
DOCUMENT="${1:?usage: tools/api-mock.sh <bff|identity|inventory|fleet|procurement|forecasting|reporting> [port]}"
PORT="${2:-4010}"
SPEC="$ROOT/docs/api/schemas/$DOCUMENT.json"
[ -f "$SPEC" ] || { echo "no such document: $SPEC" >&2; exit 2; }

exec npx --yes "@stoplight/prism-cli@$PRISM_VERSION" mock --host 127.0.0.1 --port "$PORT" "$SPEC"
