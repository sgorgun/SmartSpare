#!/usr/bin/env bash
# =============================================================================
# The real-data check on Car Parts (STAGE_8_PLAN 15.10, ADR 0034 amendment 10), in the CI backtest job:
#   tools/carparts_backtest.sh              verifies the committed archive, runs the CarParts test and requires its results to
#                                           equal db/evaluation/CarParts/results exactly
#   tools/carparts_backtest.sh --download   fetches the archive again from Zenodo and checks it against the manifest
# A missing recorded result is written to the artefact (results-to-commit) and the run fails asking for it to be committed:
# that is how the results of the protocol's single first run are recorded. No database is needed.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DATA="$ROOT/db/evaluation/CarParts"
ARCHIVE="car_parts_dataset_with_missing_values.zip"
URL="https://zenodo.org/records/4656022/files/$ARCHIVE?download=1"
OUTPUT="${OUTPUT:-$ROOT/TestResults/ml-backtest/carparts}"

if [[ "${1:-}" == --download ]]; then
  tmp="$(mktemp -d)"
  trap 'rm -rf "$tmp"' EXIT
  echo "== fetching $ARCHIVE from Zenodo (doi:10.5281/zenodo.4656022, CC BY 4.0)"
  curl -fsSL -o "$tmp/$ARCHIVE" "$URL"
  cp "$DATA/MANIFEST.sha256" "$tmp/"
  (cd "$tmp" && sha256sum --check --strict MANIFEST.sha256) || { echo "== FAILED: the archive on Zenodo differs from the committed one"; exit 1; }
  echo "== the archive on Zenodo equals the committed one"
  exit 0
fi

echo "== verifying the Car Parts archive against its manifest"
(cd "$DATA" && sha256sum --check --strict MANIFEST.sha256) || { echo "== FAILED: the Car Parts archive changed"; exit 1; }

echo "== the CarParts test"
mkdir -p "$OUTPUT"
CARPARTS_ARCHIVE="$DATA/$ARCHIVE" CARPARTS_OUTPUT="$OUTPUT" \
  dotnet test "$ROOT/tests/SmartSpare.Modules.Forecasting.IntegrationTests" -c Release --filter "Category=CarParts" \
    --logger "console;verbosity=normal"

# Every figure the report quotes reproduces exactly (ADR 0034 amendment 10: after the first run nothing changes).
files="classes.csv backtest.csv selection.csv policy.csv choices.csv bias.csv cleaning.csv cleaning-removed.csv"
recorded="$DATA/results"
different=0
missing=""
for f in $files; do
  if [[ ! -f "$recorded/$f" ]]; then missing="$missing $f"; continue; fi
  if ! diff -u "$recorded/$f" "$OUTPUT/$f"; then different=1; echo "== DIFFERS: $f"; fi
done
[[ "$different" == 0 ]] || { echo "== FAILED: a reported Car Parts figure does not reproduce"; exit 1; }
if [[ -n "$missing" ]]; then
  mkdir -p "$OUTPUT/results-to-commit"
  for f in $missing; do cp "$OUTPUT/$f" "$OUTPUT/results-to-commit/"; done
  echo "== FAILED:$missing not recorded yet; commit the artefact's carparts/results-to-commit to db/evaluation/CarParts/results"
  exit 3
fi
echo "== every recorded Car Parts figure reproduced exactly"
