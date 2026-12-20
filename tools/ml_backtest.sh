#!/usr/bin/env bash
# =============================================================================
# The full forecasting backtest (STAGE_8_PLAN 4.2, ADR 0034 amendments 4 and 5): its own CI job, never a developer's machine.
#   tools/ml_backtest.sh [parts]          parts = SKUs of the demo dataset (DATASET=demo), default 2000
#   DATASET=E1 (default)                  the frozen evaluation dataset db/evaluation/E1: verified against its manifest,
#                                         loaded into a freshly migrated database, the training clock at its as-of date;
#                                         the results must equal db/evaluation/E1/results/<category> exactly
#   DATASET=demo                          T001 loaded today and the copies filled from the ledger: a smoke check only
# Runs the $CATEGORY test (FullBacktest: training, backtest, ablation, importance; HyperparameterSearch: the search), which
# writes its results to $OUTPUT (default TestResults/ml-backtest). A missing E1 is generated and a missing recorded result
# written to the artefact, and the run fails asking for them to be committed: that is how they are produced once, in CI.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PARTS="${1:-2000}"
NAME="ss-ml-backtest-$$"
PORT="${PORT:-55437}"
CATEGORY="${CATEGORY:-FullBacktest}"   # FullBacktest (training, backtest, ablation), HyperparameterSearch (8f2b1) or ScaleRun (#488, demo data only)
OUTPUT="${OUTPUT:-$ROOT/TestResults/ml-backtest}"
DATASET="${DATASET:-E1}"
# ABLATION=false (a PR without feature or preprocessing changes, CI's changes job) skips the ablation and the tree-stop
# diagnostics; training, baselines, the gate and the exact reproduction of every other recorded figure still run.
ABLATION="${ABLATION:-true}"
# FINAL_TEST=open opens the test origins 7-8 for the pre-registered final test (STAGE_8_PLAN 15.17): E1 only, set by CI only for
# a manual run from main with the input final_test (the owner's go, run once); every other run reads validation only.
FINAL_TEST="${FINAL_TEST:-}"
if [[ -n "$FINAL_TEST" && ( "$FINAL_TEST" != open || "$DATASET" != E1 || "$CATEGORY" != FullBacktest ) ]]; then
  echo "== FAILED: FINAL_TEST=open is for DATASET=E1 and CATEGORY=FullBacktest only"; exit 2
fi
if [[ "$CATEGORY" == ScaleRun && "$DATASET" != demo ]]; then
  echo "== FAILED: CATEGORY=ScaleRun is for DATASET=demo only (T001 at the given size)"; exit 2
fi
PY="$(command -v python3 || command -v python)"

if [[ "$DATASET" != demo ]]; then
  EVAL_DIR="$ROOT/db/evaluation/$DATASET"
  if [[ ! -f "$EVAL_DIR/MANIFEST.sha256" ]]; then
    echo "== no evaluation dataset $DATASET yet: generating it once into the artefact"
    "$ROOT/tools/eval_dataset.sh" "$OUTPUT/$DATASET" 2026-12-04 "$PARTS"
    echo "== FAILED: commit the artefact's $DATASET to db/evaluation/$DATASET, then run again"
    exit 3
  fi
  echo "== verifying $DATASET against its manifest"
  (cd "$EVAL_DIR" && sha256sum --check --strict MANIFEST.sha256) || { echo "== FAILED: $DATASET changed; it is never regenerated (ADR 0034 amendment 5)"; exit 1; }
  AS_OF="$(sed -n 's/^| As-of date | \([0-9-]*\).*/\1/p' "$EVAL_DIR/README.md")"
  [[ -n "$AS_OF" ]] || { echo "== FAILED: no as-of date in $EVAL_DIR/README.md"; exit 1; }
fi

cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT

export MSYS_NO_PATHCONV=1
DB_DIR="$ROOT/db"
RUNNER="$ROOT/src/Bootstrapper/SmartSpare.MigrationRunner"
if command -v cygpath >/dev/null; then DB_DIR="$(cygpath -w "$DB_DIR")"; RUNNER="$(cygpath -w "$RUNNER")"; fi

secret() { "$PY" -c 'import secrets; print(secrets.token_hex(16))'; }
POSTGRES_PASSWORD="$(secret)"; MIGRATOR="$(secret)"
export POSTGRES_PASSWORD

psql_as() {   # psql_as USER ARGS...: psql in the container on database smartspare
  local user="$1"; shift
  local password="$POSTGRES_PASSWORD"; [[ "$user" == smartspare_migrator ]] && password="$MIGRATOR"
  docker exec -e PGPASSWORD="$password" "$NAME" psql -X -q -v ON_ERROR_STOP=1 -h localhost -U "$user" -d smartspare "$@"
}

echo "== starting $NAME"
docker run -d --name "$NAME" -e POSTGRES_PASSWORD -p "$PORT:5432" -v "$DB_DIR:/db:ro" postgres:17 \
  -c password_encryption=scram-sha-256 >/dev/null
for _ in $(seq 1 60); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done
sleep 2
for _ in $(seq 1 30); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done

echo "== building the database"
Migrations__AdminConnectionString="Host=localhost;Port=$PORT;Username=postgres;Password=$POSTGRES_PASSWORD" \
Migrations__Passwords__Migrator="$MIGRATOR" Migrations__Passwords__Api="$(secret)" \
Migrations__Passwords__Jobs="$(secret)" Migrations__Passwords__Reporting="$(secret)" \
  dotnet run --project "$RUNNER" > /tmp/ss-ml-backtest-runner.log 2>&1 || { tail -20 /tmp/ss-ml-backtest-runner.log; exit 1; }

if [[ "$DATASET" == demo ]]; then
  echo "== loading T001 at $PARTS SKUs (demo data, relative to today: a smoke check, never a reported figure)"
  psql_as smartspare_migrator -v parts="$PARTS" -f /db/testdata/T001__demo_dataset.sql >/tmp/ss-ml-backtest-t001.log 2>&1 \
    || { tail -20 /tmp/ss-ml-backtest-t001.log; exit 1; }
  echo "== filling Forecasting's copies from the ledger"
  psql_as smartspare_migrator -f /db/testdata/fill_forecasting_copies.sql
else
  echo "== loading the evaluation dataset $DATASET (as of $AS_OF)"
  e="/db/evaluation/$DATASET"
  load() { psql_as smartspare_migrator -c "\\copy $1 FROM PROGRAM 'gzip -dc $e/$2.csv.gz' WITH (FORMAT csv, HEADER)"; }
  load "forecast.demand_week_copy (warehouse_id, week_start, part_id, sale_qty, repair_qty, planned_kit_qty)" demand_week_copy
  psql_as smartspare_migrator \
    -c "CREATE TABLE public.e_keys (part_id bigint, current_part_id bigint, group_id bigint, factor numeric)" \
    -c "CREATE TABLE public.e_revision (revision bigint)" \
    -c "CREATE TABLE public.e_warehouses (warehouse_id smallint, code text, name text, is_central_hub boolean, is_archived boolean)" \
    -c "CREATE TABLE public.e_parts (part_id bigint, brand_id smallint, brand_code text, oem_part_number text, description text, unit_of_measure text, is_active boolean, category_code text)"
  load "public.e_keys" demand_key_copy
  load "public.e_revision" demand_key_revision
  load "public.e_warehouses" warehouse_copy
  load "public.e_parts" part_snapshot
  psql_as smartspare_migrator \
    -c "SELECT forecast.apply_demand_keys((SELECT max(revision) FROM public.e_revision), coalesce(array_agg(part_id ORDER BY part_id), '{}'),
          coalesce(array_agg(current_part_id ORDER BY part_id), '{}'), coalesce(array_agg(group_id ORDER BY part_id), '{}'),
          coalesce(array_agg(factor ORDER BY part_id), '{}')) FROM public.e_keys" \
    -c "DELETE FROM forecast.warehouse_copy" \
    -c "INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
        SELECT warehouse_id, code, name, is_central_hub, is_archived, 'epoch' FROM public.e_warehouses ORDER BY warehouse_id" \
    -c "DELETE FROM forecast.part_snapshot" \
    -c "INSERT INTO forecast.part_snapshot (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code, source_occurred_at)
        SELECT part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code, 'epoch' FROM public.e_parts ORDER BY part_id" \
    -c "DROP TABLE public.e_keys, public.e_revision, public.e_warehouses, public.e_parts" >/dev/null
fi
psql_as smartspare_migrator -tA -c "SELECT 'demand copy: ' || count(*) || ' rows, ' || count(DISTINCT (warehouse_id, part_id)) || ' hub x part' FROM forecast.demand_week_copy"

echo "== the $CATEGORY test"
mkdir -p "$OUTPUT"
FILTER="Category=$CATEGORY"
if [[ "$ABLATION" == false ]]; then FILTER="$FILTER&FullyQualifiedName!~TreeStopDiagnosticsTests"; fi
if [[ "$CATEGORY" == ScaleRun ]]; then
  # NFR02 at 20,000 SKUs (#488): the training and the forecast run each in their own process, so the run's peak memory is its own.
  for step in Training ForecastRun; do
    FULL_BACKTEST_CONNECTION="Host=localhost;Port=$PORT;Database=smartspare;Username=smartspare_migrator;Password=$MIGRATOR" FULL_BACKTEST_OUTPUT="$OUTPUT" FULL_BACKTEST_DATASET="$DATASET" \
      dotnet test "$ROOT/tests/SmartSpare.Modules.Forecasting.IntegrationTests" -c Release --filter "$FILTER&FullyQualifiedName~ScaleRunTests.$step" \
        --logger "console;verbosity=normal"
  done
  echo "== results in $OUTPUT"
  exit 0
fi
FULL_BACKTEST_CONNECTION="Host=localhost;Port=$PORT;Database=smartspare;Username=smartspare_migrator;Password=$MIGRATOR" \
FULL_BACKTEST_OUTPUT="$OUTPUT" FULL_BACKTEST_DATASET="$DATASET" FULL_BACKTEST_AS_OF="${AS_OF:-}" FULL_BACKTEST_ABLATION="$ABLATION" FULL_BACKTEST_FINAL_TEST="$FINAL_TEST" \
  dotnet test "$ROOT/tests/SmartSpare.Modules.Forecasting.IntegrationTests" -c Release --filter "$FILTER" \
    --logger "console;verbosity=normal"
echo "== results in $OUTPUT"

[[ "$DATASET" == demo ]] && exit 0

# Every figure the report quotes reproduces exactly (ADR 0034 amendment 5): compare with the recorded results.
case "$CATEGORY" in
  FullBacktest)
    # The model hash too: the same commit, data and seed give the same model file (ADR 0034 amendment 4; STAGE_8_PLAN 15.42).
    files="backtest.csv choices.csv importance.csv importance-groups.csv contributions.csv contributions-summary.csv policy.csv occurrence.csv residuals.csv weekly-totals.csv data.sha256 model.sha256"
    [[ "$ABLATION" == false ]] || files="$files ablation.csv preprocessing.csv" ;;
  HyperparameterSearch) files="trials.csv curve.csv" ;;
  *) echo "== no recorded results for $CATEGORY"; exit 0 ;;
esac
recorded="$EVAL_DIR/results/$CATEGORY"
if [[ ! -d "$recorded" ]]; then
  mkdir -p "$OUTPUT/results-to-commit/$CATEGORY"
  for f in $files; do cp "$OUTPUT/$f" "$OUTPUT/results-to-commit/$CATEGORY/"; done
  echo "== FAILED: no recorded results for $DATASET/$CATEGORY yet; commit the artefact's results-to-commit/$CATEGORY to db/evaluation/$DATASET/results/$CATEGORY"
  exit 3
fi
different=0
missing=""
for f in $files; do
  # A table added to the report after E1 was recorded (e.g. policy.csv, ADR 0034 amendment 6) is recorded once, like the rest.
  if [[ ! -f "$recorded/$f" ]]; then missing="$missing $f"; continue; fi
  if ! diff -u "$recorded/$f" "$OUTPUT/$f"; then different=1; echo "== DIFFERS: $f"; fi
done
if [[ -n "$missing" && "$different" == 0 ]]; then
  mkdir -p "$OUTPUT/results-to-commit/$CATEGORY"
  for f in $missing; do cp "$OUTPUT/$f" "$OUTPUT/results-to-commit/$CATEGORY/"; done
  echo "== FAILED: every recorded figure reproduces, but$missing is not recorded yet; commit the artefact's results-to-commit/$CATEGORY to db/evaluation/$DATASET/results/$CATEGORY"
  exit 3
fi
[[ "$different" == 0 ]] || { echo "== FAILED: a reported figure does not reproduce on $DATASET"; exit 1; }
echo "== every recorded figure of $DATASET/$CATEGORY reproduced exactly"
