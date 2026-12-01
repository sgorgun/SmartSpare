#!/usr/bin/env bash
# =============================================================================
# The demo dataset is date-proof (STAGE_7_PLAN 12.1, product owner 1 December 2026).
#
#   tools/demo_dates.sh [parts]          parts = SKUs of the demo dataset, default 300
#
# T001 dates everything relative to the day it runs, and its guards (and mart.v_data_quality) check the result. On
# 1 December 2026 a guard failed only because the calendar moved on, and "Load demo data" broke for everyone. This
# script loads T001 "on" other days and requires every guard and every data-quality check to pass:
#   today + 1, 7, 30, 60 and 90 days, and the key dates 2 January 2027 (reserve), 3 January 2027 (pre-defence) and
#   16 February 2027 (defence).
# The server's clock is moved with libfaketime (tools/docker/postgres-faketime): the schema is built once at the real
# time, then for each date the clock is set, a copy of the database is made and T001 runs in it.
#
# Needs Docker, python3 and the .NET SDK. Used locally (tools/check.sh demo-dates) and by the CI integration job.
#   DATES="+1d +7d @2027-01-02"           other dates (libfaketime syntax: +Nd relative, @YYYY-MM-DD absolute)
#   SOURCE=<checkout>                     another checkout's db/ and MigrationRunner (e.g. a worktree of a tag)
#   RUNNER_ARGS="--no-build -c Release"   extra arguments for `dotnet run` (CI builds first)
#   KEEP=1                                keep the container and each date's database (smartspare_d1, ...) to look at
# Exit 0 = T001 and its checks pass on every date.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SOURCE="${SOURCE:-$ROOT}"
PARTS="${1:-300}"
DATES="${DATES:-+1d +7d +30d +60d +90d @2027-01-02 @2027-01-03 @2027-02-16}"
IMAGE="smartspare/postgres-faketime:17"
NAME="ss-demo-dates-$$"
PORT="${PORT:-55436}"
PY="$(command -v python3 || command -v python)"
read -r -a RUNNER_ARGS <<<"${RUNNER_ARGS:-}"

cleanup() {
  if [[ "${KEEP:-0}" == 1 ]]; then
    echo "== kept container $NAME on port $PORT with its databases (docker rm -f $NAME to remove)"
  else
    docker rm -f "$NAME" >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

export MSYS_NO_PATHCONV=1
DB_DIR="$SOURCE/db"
RUNNER="$SOURCE/src/Bootstrapper/SmartSpare.MigrationRunner"
DOCKER_DIR="$ROOT/tools/docker/postgres-faketime"
if command -v cygpath >/dev/null; then DB_DIR="$(cygpath -w "$DB_DIR")"; RUNNER="$(cygpath -w "$RUNNER")"; DOCKER_DIR="$(cygpath -w "$DOCKER_DIR")"; fi

secret() { "$PY" -c 'import secrets; print(secrets.token_hex(16))'; }
POSTGRES_PASSWORD="$(secret)"; MIGRATOR="$(secret)"
export POSTGRES_PASSWORD

psql_as() {   # psql_as USER DATABASE ARGS...: psql in the container
  local user="$1" db="$2"; shift 2
  local password="$POSTGRES_PASSWORD"; [[ "$user" == smartspare_migrator ]] && password="$MIGRATOR"
  docker exec -e PGPASSWORD="$password" "$NAME" psql -X -q -v ON_ERROR_STOP=1 -h localhost -U "$user" -d "$db" "$@"
}

echo "== building $IMAGE"
docker build -q -t "$IMAGE" "$DOCKER_DIR" >/dev/null

echo "== starting $NAME"
docker run -d --name "$NAME" -e POSTGRES_PASSWORD -p "$PORT:5432" -v "$DB_DIR:/db:ro" "$IMAGE" \
  -c password_encryption=scram-sha-256 -c shared_preload_libraries=pg_stat_statements >/dev/null
for _ in $(seq 1 60); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done
sleep 2
for _ in $(seq 1 30); do docker exec "$NAME" pg_isready -U postgres -h localhost >/dev/null 2>&1 && break; sleep 1; done

echo "== building the database at the real time ($(basename "$SOURCE"))"
Migrations__AdminConnectionString="Host=localhost;Port=$PORT;Username=postgres;Password=$POSTGRES_PASSWORD" \
Migrations__Passwords__Migrator="$MIGRATOR" Migrations__Passwords__Api="$(secret)" \
Migrations__Passwords__Jobs="$(secret)" Migrations__Passwords__Reporting="$(secret)" \
  dotnet run --project "$RUNNER" "${RUNNER_ARGS[@]}" > /tmp/ss-demo-dates-runner.log 2>&1 || { tail -20 /tmp/ss-demo-dates-runner.log; exit 1; }
# The template must have no connections while it is copied.
psql_as postgres postgres -c "ALTER DATABASE smartspare WITH ALLOW_CONNECTIONS false" \
  -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = 'smartspare' AND pid <> pg_backend_pid()" >/dev/null

failures=0
n=0
for when in $DATES; do
  n=$((n + 1))
  db="smartspare_d$n"
  case "$when" in
    @*) expected="${when#@}"; expected="${expected%% *}"; spec="${expected} 10:00:00" ;;
    +*d) expected="$(date -u -d "${when%d} days" +%F)"; spec="$when" ;;
    *) echo "== unknown date '$when' (use +Nd or @YYYY-MM-DD)"; exit 2 ;;
  esac
  [[ "$spec" == +* ]] || spec="@$spec"
  docker exec "$NAME" bash -c "echo '$spec' > /tmp/faketime"
  sleep 2   # libfaketime caches the offset for a second
  today="$(psql_as postgres postgres -tA -c "SELECT current_date")"
  if [[ "$today" != "$expected" ]]; then
    echo "== FAILED: the database clock shows $today, expected $expected for '$when'; nothing would be proven"
    exit 1
  fi
  psql_as postgres postgres -c "CREATE DATABASE $db TEMPLATE smartspare" >/dev/null
  if out="$(psql_as smartspare_migrator "$db" -v parts="$PARTS" -f /db/testdata/T001__demo_dataset.sql 2>&1)"; then
    failed="$(psql_as postgres "$db" -tA -c "SELECT coalesce(sum(failed_rows), 0) FROM mart.v_data_quality")"
    if [[ "$failed" == 0 ]]; then
      echo "   PASS  $when (database date $today)"
    else
      failures=$((failures + 1))
      echo "   FAIL  $when (database date $today): mart.v_data_quality reports $failed failed rows"
      psql_as postgres "$db" -tA -c "SELECT check_name || ': ' || failed_rows FROM mart.v_data_quality WHERE failed_rows > 0" | sed 's/^/         /'
    fi
  else
    failures=$((failures + 1))
    echo "   FAIL  $when (database date $today): $(grep -E 'ERROR' <<<"$out" | head -1)"
  fi
  [[ "${KEEP:-0}" == 1 ]] || psql_as postgres postgres -c "DROP DATABASE $db" >/dev/null
done

if [[ "$failures" -gt 0 ]]; then
  echo "== FAILED: the demo dataset breaks on $failures of $n dates"
  exit 1
fi
echo "== OK: the demo dataset and its checks pass on all $n dates"
