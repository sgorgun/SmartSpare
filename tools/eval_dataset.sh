#!/usr/bin/env bash
# =============================================================================
# Generates an evaluation dataset (ADR 0034 amendment 5): what the forecasting training reads, exported once.
#   tools/eval_dataset.sh <output-dir> [as-of] [parts]      as-of default 2026-12-04, parts default 2000
# Builds a database with the MigrationRunner at the real time, moves the database clock to the as-of date with libfaketime
# (the date check's image, tools/docker/postgres-faketime), loads T001 at the given size, fills Forecasting's demand and key
# copies as the consumers do (the same statements as tools/ml_backtest.sh), and exports Forecasting's demand_week_copy,
# demand_key_copy (with its revision), warehouse_copy and part_snapshot: sorted, without volatile columns, gzipped without
# timestamps, with MANIFEST.sha256 and the dataset card README.md. Run once per dataset version, in CI (the bootstrap of
# tools/ml_backtest.sh); a committed dataset is never regenerated.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:?output directory}"
AS_OF="${2:-2026-12-04}"
PARTS="${3:-2000}"
NAME="ss-eval-dataset-$$"
PORT="${PORT:-55438}"
IMAGE="smartspare/postgres-faketime:17"
PY="$(command -v python3 || command -v python)"

cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT

export MSYS_NO_PATHCONV=1
DB_DIR="$ROOT/db"
RUNNER="$ROOT/src/Bootstrapper/SmartSpare.MigrationRunner"
DOCKER_DIR="$ROOT/tools/docker/postgres-faketime"
if command -v cygpath >/dev/null; then DB_DIR="$(cygpath -w "$DB_DIR")"; RUNNER="$(cygpath -w "$RUNNER")"; DOCKER_DIR="$(cygpath -w "$DOCKER_DIR")"; fi

secret() { "$PY" -c 'import secrets; print(secrets.token_hex(16))'; }
POSTGRES_PASSWORD="$(secret)"; MIGRATOR="$(secret)"
export POSTGRES_PASSWORD

psql_as() {   # psql_as USER ARGS...: psql in the container on database smartspare
  local user="$1"; shift
  local password="$POSTGRES_PASSWORD"; [[ "$user" == smartspare_migrator ]] && password="$MIGRATOR"
  docker exec -e PGPASSWORD="$password" "$NAME" psql -X -q -v ON_ERROR_STOP=1 -h localhost -U "$user" -d smartspare "$@"
}

echo "== building $IMAGE"
docker build -q -t "$IMAGE" "$DOCKER_DIR" >/dev/null

echo "== starting $NAME"
docker run -d --name "$NAME" -e POSTGRES_PASSWORD -p "$PORT:5432" -v "$DB_DIR:/db:ro" "$IMAGE" \
  -c password_encryption=scram-sha-256 >/dev/null
for _ in $(seq 1 60); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done
sleep 2
for _ in $(seq 1 30); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done

echo "== building the database at the real time"
Migrations__AdminConnectionString="Host=localhost;Port=$PORT;Username=postgres;Password=$POSTGRES_PASSWORD" \
Migrations__Passwords__Migrator="$MIGRATOR" Migrations__Passwords__Api="$(secret)" \
Migrations__Passwords__Jobs="$(secret)" Migrations__Passwords__Reporting="$(secret)" \
  dotnet run ${RUNNER_ARGS:-} --project "$RUNNER" > /tmp/ss-eval-runner.log 2>&1 || { tail -20 /tmp/ss-eval-runner.log; exit 1; }

echo "== moving the database clock to $AS_OF"
docker exec "$NAME" bash -c "echo '@$AS_OF 10:00:00' > /tmp/faketime"
sleep 2   # libfaketime caches the offset for a second
today="$(psql_as postgres -tA -c "SELECT current_date")"
[[ "$today" == "$AS_OF" ]] || { echo "== FAILED: the database clock shows $today, expected $AS_OF"; exit 1; }

echo "== loading T001 at $PARTS SKUs as of $AS_OF"
psql_as smartspare_migrator -v parts="$PARTS" -f /db/testdata/T001__demo_dataset.sql >/tmp/ss-eval-t001.log 2>&1 \
  || { tail -20 /tmp/ss-eval-t001.log; exit 1; }

echo "== filling Forecasting's copies from the ledger"
psql_as smartspare_migrator -f /db/testdata/fill_forecasting_copies.sql

echo "== exporting to $OUT"
mkdir -p "$OUT"
export_table() {   # export_table NAME QUERY: a sorted CSV with a header, gzipped without name or timestamp
  local name="$1" query="$2"
  psql_as smartspare_migrator -c "\\copy ($query) TO STDOUT WITH (FORMAT csv, HEADER)" | gzip -n -9 > "$OUT/$name.csv.gz"
}
export_table demand_week_copy "SELECT warehouse_id, week_start, part_id, sale_qty, repair_qty, planned_kit_qty FROM forecast.demand_week_copy ORDER BY warehouse_id, week_start, part_id"
export_table demand_key_copy "SELECT part_id, current_part_id, group_id, factor FROM forecast.demand_key_copy ORDER BY part_id"
export_table demand_key_revision "SELECT revision FROM forecast.demand_key_revision ORDER BY revision"
export_table warehouse_copy "SELECT warehouse_id, code, name, is_central_hub, is_archived FROM forecast.warehouse_copy ORDER BY warehouse_id"
export_table part_snapshot "SELECT part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code FROM forecast.part_snapshot ORDER BY part_id"
(cd "$OUT" && sha256sum ./*.csv.gz | sed 's| \./| |' > MANIFEST.sha256)

counts="$(psql_as smartspare_migrator -tA -F ' ' -c "
SELECT (SELECT count(*) FROM forecast.demand_week_copy), (SELECT count(DISTINCT (warehouse_id, part_id)) FROM forecast.demand_week_copy),
       (SELECT min(week_start) FROM forecast.demand_week_copy), (SELECT max(week_start) FROM forecast.demand_week_copy),
       (SELECT count(*) FROM forecast.demand_key_copy), (SELECT count(*) FROM forecast.warehouse_copy),
       (SELECT count(*) FROM forecast.part_snapshot)")"
read -r weeks hubparts first last keys hubs parts <<< "$counts"
commit="$(git -C "$ROOT" rev-parse HEAD 2>/dev/null || echo unknown)"
cat > "$OUT/README.md" <<CARD
# Evaluation dataset $(basename "$OUT")

The frozen dataset behind every figure of \`docs/ml/ML_REPORT.md\` and the thesis (ADR 0034 amendment 5). Never regenerated:
another dataset gets another name.

| | |
|---|---|
| What | What the forecasting training reads: Forecasting's weekly demand, demand keys (with their revision), warehouses and parts |
| As-of date | $AS_OF (the database clock when the demo data was generated) |
| Generator | \`tools/eval_dataset.sh\` at commit \`$commit\`: T001 at $PARTS SKUs, the copies filled as the consumers fill them |
| Demand rows | $weeks (hub x ISO week x part with demand), $hubparts hub x part series, weeks $first to $last |
| Demand keys | $keys non-trivial keys |
| Warehouses | $hubs |
| Parts | $parts |
| Integrity | \`MANIFEST.sha256\` (SHA-256 of every file); \`tools/ml_backtest.sh\` refuses a changed file |
| Licence and privacy | Synthetic data generated by the repository's own script: no personal data, no third-party licence |

Files (CSV with a header row, UTF-8, comma-separated, gzipped; dates ISO 8601, quantities in the part's unit of measure):

| File | Columns |
|---|---|
| \`demand_week_copy.csv.gz\` | warehouse_id, week_start (Monday), part_id, sale_qty, repair_qty, planned_kit_qty |
| \`demand_key_copy.csv.gz\` | part_id, current_part_id, group_id, factor |
| \`demand_key_revision.csv.gz\` | revision |
| \`warehouse_copy.csv.gz\` | warehouse_id, code, name, is_central_hub, is_archived |
| \`part_snapshot.csv.gz\` | part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code |

The recorded results the CI job reproduces exactly are in \`results/\`.
CARD
echo "== done: $OUT"
cat "$OUT/MANIFEST.sha256"
