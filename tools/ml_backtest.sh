#!/usr/bin/env bash
# =============================================================================
# The full forecasting backtest (STAGE_8_PLAN 4.2, ADR 0034 amendment 4): its own CI job, never a developer's machine.
#   tools/ml_backtest.sh [parts]          parts = SKUs of the demo dataset, default 2000
# Builds a database with the MigrationRunner, loads T001 at the given size, fills Forecasting's demand and key copies from
# the ledger with the same functions the consumers call (inventory.demand_week_lines -> forecast.apply_demand_week,
# inventory.demand_keys -> forecast.apply_demand_keys), then runs the FullBacktest test: the real training job with the
# default settings (8 origins, every baseline and the model), which writes its results to $OUTPUT (default
# TestResults/ml-backtest) as backtest.md, backtest.csv and the feature ablation in ablation.csv.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PARTS="${1:-2000}"
NAME="ss-ml-backtest-$$"
PORT="${PORT:-55437}"
CATEGORY="${CATEGORY:-FullBacktest}"   # FullBacktest (training, backtest, ablation) or HyperparameterSearch (8f2b1)
OUTPUT="${OUTPUT:-$ROOT/TestResults/ml-backtest}"
PY="$(command -v python3 || command -v python)"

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

echo "== loading T001 at $PARTS SKUs"
psql_as smartspare_migrator -v parts="$PARTS" -f /db/testdata/T001__demo_dataset.sql >/tmp/ss-ml-backtest-t001.log 2>&1 \
  || { tail -20 /tmp/ss-ml-backtest-t001.log; exit 1; }

echo "== filling Forecasting's copies from the ledger"
psql_as smartspare_migrator -c "
DO \$\$
DECLARE
    r record;
BEGIN
    FOR r IN SELECT DISTINCT m.warehouse_id, inventory.demand_week_of(m.occurred_at) AS week_start
             FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code AND t.is_demand
             ORDER BY 1, 2 LOOP
        PERFORM forecast.apply_demand_week(r.warehouse_id, r.week_start, 1,
            coalesce(array_agg(l.part_id ORDER BY l.part_id), '{}'), coalesce(array_agg(l.sale_qty ORDER BY l.part_id), '{}'),
            coalesce(array_agg(l.repair_qty ORDER BY l.part_id), '{}'), coalesce(array_agg(l.planned_kit_qty ORDER BY l.part_id), '{}'))
        FROM inventory.demand_week_lines(r.warehouse_id, r.week_start) l;
    END LOOP;
END \$\$;
SELECT forecast.apply_demand_keys(1, coalesce(array_agg(part_id ORDER BY part_id), '{}'), coalesce(array_agg(current_part_id ORDER BY part_id), '{}'),
                                  coalesce(array_agg(group_id ORDER BY part_id), '{}'), coalesce(array_agg(factor ORDER BY part_id), '{}'))
FROM inventory.demand_keys();"
psql_as smartspare_migrator -tA -c "SELECT 'demand copy: ' || count(*) || ' rows, ' || count(DISTINCT (warehouse_id, part_id)) || ' hub x part' FROM forecast.demand_week_copy"

echo "== the $CATEGORY test"
mkdir -p "$OUTPUT"
FULL_BACKTEST_CONNECTION="Host=localhost;Port=$PORT;Database=smartspare;Username=smartspare_migrator;Password=$MIGRATOR" \
FULL_BACKTEST_OUTPUT="$OUTPUT" \
  dotnet test "$ROOT/tests/SmartSpare.Modules.Forecasting.IntegrationTests" -c Release --filter "Category=$CATEGORY" \
    --logger "console;verbosity=normal"
echo "== results in $OUTPUT"
