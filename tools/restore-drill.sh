#!/usr/bin/env bash
# =============================================================================
# The restore drill (stage 10, docs/operations/BACKUP_RESTORE.md): proves on a scratch database that a logical backup of
# SmartSpare restores completely. A freshly migrated database with the demo dataset is dumped (pg_dump, custom format),
# restored into an empty database, and every table's row count, the migration histories and the ledger invariant
# (stock_balance = SUM(ledger)) are compared. Local Docker only; nothing in Azure is touched. Removes everything after.
#   tools/restore-drill.sh [parts]     (demo dataset size, default 200)
# =============================================================================
set -euo pipefail
ROOT="${REPO_ROOT:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)}"
PARTS="${1:-200}"
NAME="ss-restore-drill-$$"
PORT="${PORT:-55454}"
PY="$(command -v python3 || command -v python)"
secret() { "$PY" -c 'import secrets; print(secrets.token_hex(16))'; }
POSTGRES_PASSWORD="$(secret)"
export POSTGRES_PASSWORD
MIGRATOR="$(secret)"
cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
export MSYS_NO_PATHCONV=1
DB_DIR="$ROOT/db"; RUNNER="$ROOT/src/Bootstrapper/SmartSpare.MigrationRunner"
command -v cygpath >/dev/null && { DB_DIR="$(cygpath -w "$DB_DIR")"; RUNNER="$(cygpath -w "$RUNNER")"; }
LOG="${TMPDIR:-/tmp}/ss-restore-drill-$$"

pg() { docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" "$NAME" "$@"; }
sql() { local db="$1"; shift; pg psql -X -q -tA -v ON_ERROR_STOP=1 -h localhost -U postgres -d "$db" -c "$*"; }

echo "== starting PostgreSQL 17 ($NAME)"
docker run -d --name "$NAME" -e POSTGRES_PASSWORD -p "$PORT:5432" -v "$DB_DIR:/db:ro" postgres:17 -c password_encryption=scram-sha-256 >/dev/null
for _ in $(seq 1 60); do pg pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done
sleep 3

echo "== building the source database and loading T001 at $PARTS SKUs"
Migrations__AdminConnectionString="Host=localhost;Port=$PORT;Username=postgres;Password=$POSTGRES_PASSWORD" \
Migrations__Passwords__Migrator="$MIGRATOR" Migrations__Passwords__Api="$(secret)" \
Migrations__Passwords__Jobs="$(secret)" Migrations__Passwords__Reporting="$(secret)" \
  dotnet run --project "$RUNNER" > "$LOG.runner" 2>&1 || { tail -20 "$LOG.runner"; exit 1; }
docker exec -e PGPASSWORD="$MIGRATOR" "$NAME" psql -X -q -v ON_ERROR_STOP=1 -v parts="$PARTS" -h localhost -U smartspare_migrator \
  -d smartspare -f /db/testdata/T001__demo_dataset.sql > "$LOG.t001" 2>&1 || { tail -20 "$LOG.t001"; exit 1; }

COUNTS="SELECT string_agg(n.nspname || '.' || c.relname || '=' || (xpath('/row/c/text()',
          query_to_xml(format('SELECT count(*) AS c FROM %I.%I', n.nspname, c.relname), false, true, '')))[1]::text, ','
          ORDER BY n.nspname, c.relname)
        FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition
          AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')"

echo "== backup: pg_dump --format=custom"
before="$(sql smartspare "$COUNTS")"
pg pg_dump -h localhost -U postgres --format=custom --file=/tmp/smartspare.dump smartspare
size="$(pg stat -c %s /tmp/smartspare.dump)"

echo "== restore into an empty database"
sql postgres "CREATE DATABASE smartspare_restored"
pg pg_restore -h localhost -U postgres --dbname=smartspare_restored --exit-on-error /tmp/smartspare.dump
after="$(sql smartspare_restored "$COUNTS")"

tables="$(tr ',' '\n' <<< "$before" | grep -c .)"
rows="$(tr ',' '\n' <<< "$before" | awk -F= '{s += $2} END {print s}')"
[ "$before" = "$after" ] || { echo "== FAILED: row counts differ after the restore"; diff <(tr ',' '\n' <<< "$before") <(tr ',' '\n' <<< "$after") | head -20; exit 1; }
ledger="$(sql smartspare_restored "SELECT count(*) FROM inventory.stock_balance b
  WHERE b.on_hand_qty <> (SELECT coalesce(sum(m.quantity * t.balance_sign), 0)
                          FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code
                          WHERE m.warehouse_id = b.warehouse_id AND m.part_id = b.part_id)")"
[ "$ledger" = 0 ] || { echo "== FAILED: $ledger stock balances differ from their ledger after the restore"; exit 1; }
histories="$(sql smartspare_restored "SELECT count(*) FROM information_schema.tables WHERE table_name = '__ef_migrations_history'")"

echo "== OK: the dump ($((size / 1024)) KiB) restored $tables tables and $rows rows identically; $histories migration histories;"
echo "   every stock balance equals its ledger"
