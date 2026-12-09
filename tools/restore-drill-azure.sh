#!/usr/bin/env bash
# =============================================================================
# The production restore drill (#310, docs/operations/BACKUP_RESTORE.md, STAGE_10_PLAN O8): restores the production
# PostgreSQL Flexible Server to a point in time into a TEMPORARY server, verifies the restore against production, and deletes
# the temporary server in the same run, also when a step fails. Production is only read: its firewall admits Azure services
# only, so the drill adds a rule for this machine's address (drill-operator) for the length of the run and removes it again.
#
#   tools/restore-drill-azure.sh <resource-group> --confirm [<restore-time UTC, yyyy-MM-ddTHH:mm:ssZ>]
#
# Runs in the owner's terminal only (`az login`, Contributor on the group, "Key Vault Secrets User" on the vault) and costs
# money: a B1ms server with 32 GiB for the length of the run, about EUR 0.023 an hour at the prices of ADR 0009, so about
# EUR 0.02-0.05 for a run of 30-45 minutes. Without --confirm it only prints what it would do.
#
# Checks, each of which fails the drill:
#   1. every module's migration history has the same latest migration as production;
#   2. the restored database has as many tables as production;
#   3. every stock balance equals the sum of its ledger movements (the ledger invariant);
#   4. the ledger is complete up to the restore point: production holds exactly as many movements with an id up to the
#      restored maximum as the restored server holds (the ledger is append-only and its ids only grow).
# The migrator login's password is read from Key Vault into a variable and reaches psql only through its environment;
# it is never printed or put on a command line. psql runs in the postgres:17 image (Docker).
# =============================================================================
set -euo pipefail

if [ $# -lt 1 ]; then
  echo "usage: $0 <resource-group> --confirm [<restore-time UTC, yyyy-MM-ddTHH:mm:ssZ>]" >&2
  exit 2
fi
GROUP="$1"
CONFIRM="${2:-}"
NAME=smartspare-prod
SOURCE="psql-$NAME"
VAULT="kv-$NAME"
DRILL="psql-$NAME-drill-$(date -u +%Y%m%d%H%M)"
# Default point: ten minutes ago, safely inside the transaction log that is already backed up.
RESTORE_TIME="${3:-$(date -u -d '10 minutes ago' +%Y-%m-%dT%H:%M:%SZ)}"
[[ "$RESTORE_TIME" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$ ]] || { echo "restore time must be yyyy-MM-ddTHH:mm:ssZ (UTC)" >&2; exit 2; }

for tool in az docker curl; do
  command -v "$tool" >/dev/null || { echo "missing: $tool" >&2; exit 2; }
done
# az on Windows ends every output line with CR (CLAUDE.md, F13); arguments starting with / must not be rewritten.
export MSYS_NO_PATHCONV=1
az() { command az "$@" | tr -d '\r'; }

echo "== production server $SOURCE in $GROUP; restore point $RESTORE_TIME; temporary server $DRILL"
if [ "$CONFIRM" != "--confirm" ]; then
  echo "   dry run: nothing was created. Add --confirm to run the drill (it costs about EUR 0.02-0.05)."
  exit 0
fi

START="$(date +%s)"
CREATED=false
OPENED=false
cleanup() {
  local status=$?
  if [ "$OPENED" = true ]; then
    echo "== removing this machine's firewall rule from $SOURCE"
    if ! command az postgres flexible-server firewall-rule delete --resource-group "$GROUP" --name "$SOURCE" \
        --rule-name drill-operator --yes >/dev/null; then
      echo "== WARNING: remove the firewall rule drill-operator from $SOURCE in the portal" >&2
      status=1
    fi
  fi
  if [ "$CREATED" = true ]; then
    echo "== deleting the temporary server $DRILL"
    if command az postgres flexible-server delete --resource-group "$GROUP" --name "$DRILL" --yes >/dev/null; then
      if command az postgres flexible-server show --resource-group "$GROUP" --name "$DRILL" >/dev/null 2>&1; then
        echo "== WARNING: $DRILL still exists; delete it in the portal, it costs money while it exists" >&2
        status=1
      else
        echo "   deleted"
      fi
    else
      echo "== WARNING: deleting $DRILL failed; delete it in the portal, it costs money while it exists" >&2
      status=1
    fi
  fi
  echo "== duration: $(( ($(date +%s) - START) / 60 )) min"
  exit "$status"
}
trap cleanup EXIT

PGPASSWORD="$(az keyvault secret show --vault-name "$VAULT" --name pwd-migrator --query value --output tsv)"
[ -n "$PGPASSWORD" ] || { echo "could not read pwd-migrator from $VAULT" >&2; exit 1; }
export PGPASSWORD
PROD_HOST="$(az postgres flexible-server show --resource-group "$GROUP" --name "$SOURCE" --query fullyQualifiedDomainName --output tsv)"
MY_IP="$(curl -fsS https://api.ipify.org)"
[[ "$MY_IP" =~ ^[0-9.]+$ ]] || { echo "could not read this machine's public IPv4 address" >&2; exit 1; }

echo "== opening $SOURCE to this machine ($MY_IP) for the run"
OPENED=true
az postgres flexible-server firewall-rule create --resource-group "$GROUP" --name "$SOURCE" --rule-name drill-operator \
  --start-ip-address "$MY_IP" --end-ip-address "$MY_IP" --output none

echo "== restoring (Azure creates a new server; this takes 10-20 minutes)"
CREATED=true
az postgres flexible-server restore --resource-group "$GROUP" --name "$DRILL" --source-server "$SOURCE" \
  --restore-time "$RESTORE_TIME" --output none
DRILL_HOST="$(az postgres flexible-server show --resource-group "$GROUP" --name "$DRILL" --query fullyQualifiedDomainName --output tsv)"
# Only this machine may connect to the temporary server; the rule goes with the server.
az postgres flexible-server firewall-rule create --resource-group "$GROUP" --name "$DRILL" --rule-name drill-operator \
  --start-ip-address "$MY_IP" --end-ip-address "$MY_IP" --output none

# q <host> <sql>: one value, as the migrator login, TLS required.
q() {
  docker run --rm -e PGPASSWORD postgres:17 psql -X -q -tA -v ON_ERROR_STOP=1 \
    "host=$1 port=5432 dbname=smartspare user=smartspare_migrator sslmode=require" -c "$2"
}
HISTORIES="SELECT string_agg(s || ':' || m, ',' ORDER BY s) FROM (
  SELECT table_schema AS s, (xpath('/row/m/text()', query_to_xml(format('SELECT max(migration_id) AS m FROM %I.%I', table_schema, table_name), false, true, '')))[1]::text AS m
  FROM information_schema.tables WHERE table_name = '__ef_migrations_history') h"
TABLES="SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')"
LEDGER="SELECT count(*) FROM inventory.stock_balance b
  WHERE b.on_hand_qty <> (SELECT coalesce(sum(m.quantity * t.balance_sign), 0)
                          FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code
                          WHERE m.warehouse_id = b.warehouse_id AND m.part_id = b.part_id)"

echo "== verifying"
failed=0
check() { if [ "$2" = "$3" ]; then echo "   ok      $1"; else echo "   FAILED  $1: restored '$2', expected '$3'"; failed=1; fi; }

check "migration histories" "$(q "$DRILL_HOST" "$HISTORIES")" "$(q "$PROD_HOST" "$HISTORIES")"
check "tables" "$(q "$DRILL_HOST" "$TABLES")" "$(q "$PROD_HOST" "$TABLES")"
check "stock balances that differ from their ledger" "$(q "$DRILL_HOST" "$LEDGER")" 0
read -r restored_rows restored_max < <(q "$DRILL_HOST" "SELECT count(*) || ' ' || coalesce(max(id), 0) FROM inventory.stock_movement" | tr '|' ' ')
check "ledger movements up to id $restored_max" "$restored_rows" \
  "$(q "$PROD_HOST" "SELECT count(*) FROM inventory.stock_movement WHERE id <= $restored_max")"

if [ "$failed" = 0 ]; then
  echo "== OK: the point-in-time restore of $RESTORE_TIME is complete ($restored_rows ledger movements)"
else
  echo "== FAILED: see above. A migration history that differs can mean a deploy ran after the restore point: run again." >&2
  exit 1
fi
