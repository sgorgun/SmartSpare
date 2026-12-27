#!/usr/bin/env bash
# =============================================================================
# The demo dataset is date-proof (STAGE_7_PLAN 12.1, product owner 1 December 2026).
#
#   tools/demo_dates.sh [parts]          parts = SKUs of the demo dataset, default 300
#
# T001 dates everything relative to the day it runs, and its guards (and mart.v_data_quality) check the result. On
# 1 December 2026 a guard failed only because the calendar moved on, and "Load demo data" broke for everyone. This
# script loads T001 "on" other days and requires every guard and every data-quality check to pass:
#   today + 1, 7, 30, 60 and 90 days, and the key dates 9 January 2027 (pre-defence) and 1 and 6 February 2027
#   (the first and the last day the defence can be on; owner, 27 December 2026).
# The server's clock is moved with libfaketime (tools/docker/postgres-faketime): the schema is built once at the real
# time, then for each date the clock is set, a copy of the database is made and T001 runs in it.
#
# Needs Docker, python3 and the .NET SDK. Used locally (tools/check.sh demo-dates) and by the CI integration job.
#   DATES="+1d +7d @2027-01-09"           other dates (libfaketime syntax: +Nd relative, @YYYY-MM-DD absolute)
#   SOURCE=<checkout>                     another checkout's db/ and MigrationRunner (e.g. a worktree of a tag)
#   RUNNER_ARGS="--no-build -c Release"   extra arguments for `dotnet run` (CI builds first)
#   KEEP=1                                keep the container and each date's database (smartspare_d1, ...) to look at
#   UPDATE_SEED=1                         rewrite db/demo/migration_seed.sql instead of failing when it differs
#
# It also checks the seed snapshot the demo refresh loads (db/demo/migration_seed.sql, ADR 0032): the data the
# migrations seed, dumped from the freshly built database. A migration that seeds or changes reference data makes the
# step fail until the snapshot is regenerated with UPDATE_SEED=1, so a refresh never restores stale seed data.
#   DECISIONS=1                           on the dates of PIPELINE_DATES, also run the forecasting pipeline
#                                         (SmartSpare.Host --demo-pipeline) and the demo decisions (MigrationRunner
#                                         demo-decisions, T002), as a refresh does in Azure: the full-size path of the demo
#                                         story (STAGE_8_PLAN 12.1 F30), with its claim of the UC01 transfer
#   STORY=1                               with DECISIONS, also the demo story's claims, the same tests on every date and
#                                         size (owner's decision of 11 December 2026, #558): DemoStoryTests' UC01 transfer,
#                                         the gate's verdict as reported, and "Try a series" showing the model rising into a
#                                         showcase part's season, run from the built test assembly against this database
#                                         (DemoDatabaseFixture's external mode), the host's clock at the database's date
#   DIAGNOSE=1                            with DECISIONS, also print (read only) the gate per demand class, the methods
#                                         served, those of the showcase series, and CP-4821's plan, proposals, stock and
#                                         recent demand at every hub (#558)
#   PIPELINE_DATES="+0d @2027-01-09"      dates of DATES that also run the pipeline (default +0d). Any other list builds the
#                                         host and the runner once at the real time and starts their assemblies directly
#                                         (dotnet run would start MSBuild, which hangs under a moved clock); on a date other
#                                         than +0d they run under libfaketime (FAKETIME_LIB, Linux), so the pipeline's clock
#                                         and the database's agree
# Two dates in one ISO week (1 and 6 February 2027 are both in 2027-W05) must give identical complete weeks of the demand
# the model trains on (sale + repair per hub, part and week, inventory.demand_week_lines): finding R10, #528, where the
# weekday changed those weeks and the model with them.
# Exit 0 = T001 and its checks pass on every date.
# =============================================================================
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SOURCE="${SOURCE:-$ROOT}"
PARTS="${1:-300}"
DATES="${DATES:-+1d +7d +30d +60d +90d @2027-01-09 @2027-02-01 @2027-02-06}"
IMAGE="smartspare/postgres-faketime:17"
NAME="ss-demo-dates-$$"
PORT="${PORT:-55436}"
PY="$(command -v python3 || command -v python)"
read -r -a RUNNER_ARGS <<<"${RUNNER_ARGS:-}"
PIPELINE_DATES="${PIPELINE_DATES:-+0d}"
FAKETIME_LIB="${FAKETIME_LIB:-/usr/lib/x86_64-linux-gnu/faketime/libfaketime.so.1}"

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
POSTGRES_PASSWORD="$(secret)"; MIGRATOR="$(secret)"; API="$(secret)"; JOBS="$(secret)"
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
Migrations__Passwords__Migrator="$MIGRATOR" Migrations__Passwords__Api="$API" \
Migrations__Passwords__Jobs="$JOBS" Migrations__Passwords__Reporting="$(secret)" \
  dotnet run --project "$RUNNER" "${RUNNER_ARGS[@]}" > /tmp/ss-demo-dates-runner.log 2>&1 || { tail -20 /tmp/ss-demo-dates-runner.log; exit 1; }
echo "== seed snapshot of the migrations (db/demo/migration_seed.sql)"
seeded="$(psql_as postgres smartspare -tA -c "
  CREATE FUNCTION pg_temp.n(t regclass) RETURNS bigint LANGUAGE plpgsql AS \$f\$
    DECLARE c bigint; BEGIN EXECUTE format('SELECT count(*) FROM %s', t) INTO c; RETURN c; END \$f\$;
  SELECT string_agg('-t ' || quote_ident(n.nspname) || '.' || quote_ident(c.relname), ' ' ORDER BY 1)
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'public')
    AND n.nspname NOT LIKE 'pg\\_%' AND c.relname <> '__ef_migrations_history'
    AND (n.nspname || '.' || c.relname) NOT IN ('audit.audit_log', 'iam.data_protection_keys', 'util.demo_refresh_log')
    AND pg_temp.n(c.oid) > 0" | tail -1)"
fresh="$(mktemp)"
{
  echo "-- GENERATED FILE - DO NOT EDIT. The data the migrations seed, loaded by the demo refresh after it truncates every"
  echo "-- table (ADR 0032). Regenerate with: UPDATE_SEED=1 tools/demo_dates.sh (timestamps are fixed for a stable file)."
  # shellcheck disable=SC2086
  docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" "$NAME" pg_dump -h localhost -U postgres -d smartspare --data-only --inserts \
      --no-owner --no-privileges $seeded \
    | grep -vE '^(SET |SELECT pg_catalog\.set_config|\\restrict|\\unrestrict|--|$)' \
    | sed -E "s/'[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(\+[0-9]{2}(:[0-9]{2})?)?'/'2026-12-01 00:00:00+00'/g"
} > "$fresh"
SEED_FILE="$ROOT/db/demo/migration_seed.sql"
if [[ "$SOURCE" == "$ROOT" ]]; then
  if ! cmp -s "$fresh" "$SEED_FILE"; then
    if [[ "${UPDATE_SEED:-0}" == 1 ]]; then
      mkdir -p "$(dirname "$SEED_FILE")"; cp "$fresh" "$SEED_FILE"
      echo "   rewrote db/demo/migration_seed.sql ($(grep -c '^INSERT' "$SEED_FILE") rows)"
    else
      diff "$SEED_FILE" "$fresh" | head -20 || true
      echo "== FAILED: db/demo/migration_seed.sql differs from what the migrations seed; regenerate it with UPDATE_SEED=1 tools/demo_dates.sh"
      exit 1
    fi
  else
    echo "   unchanged ($(grep -c '^INSERT' "$SEED_FILE") rows)"
  fi
fi
rm -f "$fresh"

# The host (--demo-pipeline) and the runner (demo-decisions). With the default PIPELINE_DATES through dotnet run, as
# before; otherwise built once at the real time and their assemblies started directly, because the pipeline on another
# date runs under libfaketime and MSBuild hangs under a moved clock. Each starts in its output folder (its content root,
# with its appsettings) and the host in Development, as dotnet run starts them.
HOST_CMD=(dotnet run --project "$SOURCE/src/Bootstrapper/SmartSpare.Host" "${RUNNER_ARGS[@]}" --)
# The demo story's claims (STORY=1): the integration test assembly, built once at the real time inside the repository
# (WebApplicationFactory finds the host's content root from the solution) and started directly, as the host is.
STORY_DIR="$SOURCE/TestResults/demo-story-bin"
STORY_TESTS=(CP_4821_yields_a_transfer_to_Panevezys_from_Klaipeda_at_the_production_size
             The_gate_verdict_is_reported_as_its_rule_decides_and_only_a_promoted_class_serves_the_model
             Try_a_series_shows_the_model_higher_in_season_for_most_showcase_series_labelled_by_the_gate)
STORY_FILTER=()
for t in "${STORY_TESTS[@]}"; do STORY_FILTER+=(-method "SmartSpare.Host.IntegrationTests.DemoStoryTests.$t"); done
if [[ "${DECISIONS:-0}" == 1 && "${STORY:-0}" == 1 ]]; then
  echo "== building the demo story's tests"
  story_args=()
  for arg in "${RUNNER_ARGS[@]}"; do [[ "$arg" == --no-build ]] || story_args+=("$arg"); done
  dotnet build "$SOURCE/tests/SmartSpare.Host.IntegrationTests" "${story_args[@]}" -o "$STORY_DIR" -v q > /tmp/ss-demo-dates-story-build.log 2>&1 \
    || { tail -20 /tmp/ss-demo-dates-story-build.log; exit 1; }
fi
DECIDE_CMD=(dotnet run --project "$RUNNER" "${RUNNER_ARGS[@]}" --)
if [[ "${DECISIONS:-0}" == 1 && " $PIPELINE_DATES " != " +0d " ]]; then
  [[ -f "$FAKETIME_LIB" ]] || { echo "== FAILED: PIPELINE_DATES needs libfaketime at $FAKETIME_LIB (apt-get install libfaketime)"; exit 1; }
  OUT="$(mktemp -d)"
  echo "== building the host and the runner for the pipeline on other dates"
  build_args=()
  for arg in "${RUNNER_ARGS[@]}"; do [[ "$arg" == --no-build ]] || build_args+=("$arg"); done
  dotnet build "$SOURCE/src/Bootstrapper/SmartSpare.Host" "${build_args[@]}" -o "$OUT/host" -v q > /tmp/ss-demo-dates-build.log 2>&1 \
    && dotnet build "$RUNNER" "${build_args[@]}" -o "$OUT/runner" -v q >> /tmp/ss-demo-dates-build.log 2>&1 \
    || { tail -20 /tmp/ss-demo-dates-build.log; exit 1; }
  HOST_CMD=(env --chdir="$OUT/host" ASPNETCORE_ENVIRONMENT=Development DOTNET_ENVIRONMENT=Development dotnet SmartSpare.Host.dll)
  DECIDE_CMD=(env --chdir="$OUT/runner" dotnet SmartSpare.MigrationRunner.dll)
fi

# The template must have no connections while it is copied.
psql_as postgres postgres -c "ALTER DATABASE smartspare WITH ALLOW_CONNECTIONS false" \
  -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = 'smartspare' AND pid <> pg_backend_pid()" >/dev/null

failures=0
n=0
declare -A week_print week_date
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
    if [[ "$failed" == 0 && "${DECISIONS:-0}" == 1 && " $PIPELINE_DATES " == *" $when "* ]]; then
      # The pipeline and the decisions, as the refresh's jobs run them in Azure (DEMO_REFRESH.md). On another date than
      # today the .NET clock moves with the database's (monotonic time stays real, so timers behave).
      CLOCK=()
      [[ "$when" == "+0d" ]] || CLOCK=("LD_PRELOAD=$FAKETIME_LIB" "FAKETIME=$spec" FAKETIME_DONT_FAKE_MONOTONIC=1)
      cs="Host=localhost;Port=$PORT;Database=$db"
      if ! env "${CLOCK[@]}" "ConnectionStrings__smartspare=$cs;Username=smartspare_api;Password=$API" \
               "ConnectionStrings__smartspare-jobs=$cs;Username=smartspare_jobs;Password=$JOBS" \
             "${HOST_CMD[@]}" --demo-pipeline \
             > /tmp/ss-demo-dates-pipeline.log 2>&1; then
        failures=$((failures + 1)); failed=pipeline
        echo "   FAIL  $when: the forecasting pipeline"; grep -E 'fail|error|Exception' /tmp/ss-demo-dates-pipeline.log | head -20 | sed 's/^/         /' || true
      elif ! env "${CLOCK[@]}" SMARTSPARE_DEMO_ENVIRONMENT=true "Migrations__ConnectionString=$cs;Username=smartspare_migrator;Password=$MIGRATOR" \
             "${DECIDE_CMD[@]}" demo-decisions --confirm > /tmp/ss-demo-dates-decisions.log 2>&1; then
        failures=$((failures + 1)); failed=decisions
        echo "   FAIL  $when: the demo decisions (T002)"; grep -vE '^\s*$' /tmp/ss-demo-dates-decisions.log | tail -25 | sed 's/^/         /' || true
      else
        echo "   decisions: $(psql_as postgres "$db" -tA -F ' ' -c "SELECT string_agg(status::text || ' ' || n, ', ' ORDER BY status::text) FROM (SELECT status, count(*) n FROM forecast.recommendation WHERE forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded') GROUP BY 1) s")"
        # The UC01 showcase at this size (finding R14): a CP-4821 transfer to PNV, from KLP at the size production loads
        # (2,000) and from any donor below it (owner's decision of 12 December 2026, #558: a nearer hub may hold the shortfall).
        if (( PARTS >= 2000 )); then uc01_donor="AND d.code = 'KLP'"; uc01_from="from KLP"; else uc01_donor=""; uc01_from="from any hub"; fi
        uc01="$(psql_as postgres "$db" -tA -c "SELECT count(*) FROM forecast.recommendation r JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821' JOIN inventory.warehouse d ON d.id = r.donor_warehouse_id $uc01_donor JOIN inventory.warehouse h ON h.id = r.warehouse_id AND h.code = 'PNV' WHERE r.kind = 'transfer' AND r.forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded')")"
        if [[ "$uc01" != 1 ]]; then
          failures=$((failures + 1)); failed=decisions
          echo "   FAIL  $when: $uc01 CP-4821 transfer(s) to PNV $uc01_from at $PARTS parts, expected 1 (UC01); CP-4821's proposals:"
          psql_as postgres "$db" -tA -c "SELECT r.kind || ' to ' || h.code || coalesce(' from ' || d.code, '') || ': ' || r.recommended_qty FROM forecast.recommendation r JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821' JOIN inventory.warehouse h ON h.id = r.warehouse_id LEFT JOIN inventory.warehouse d ON d.id = r.donor_warehouse_id WHERE r.forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded') ORDER BY r.id" | sed 's/^/         /'
        else
          echo "   UC01: the CP-4821 transfer to PNV $uc01_from is proposed at $PARTS parts"
        fi
        if [[ "${DIAGNOSE:-0}" == 1 ]]; then
          # Read only (#558, the owner's investigation of 11 December): what the gate promoted, how the showcase series are
          # served, and CP-4821 at every hub.
          echo "   -- diagnose $when at $PARTS parts"
          psql_as postgres "$db" -tA -F ' | ' -c "
            SELECT 'gate', v.id, coalesce(v.demand_class_code, '*'), v.algorithm, v.status, g.series_count, g.served_share,
                   g.policy_rmsse, g.benchmark_method, g.benchmark_rmsse, g.passed, g.model_passed
            FROM forecast.ml_model_version v LEFT JOIN forecast.policy_gate g ON g.model_version_id = v.id ORDER BY v.id" | sed 's/^/         /'
          psql_as postgres "$db" -tA -F ' | ' -c "
            WITH latest AS (SELECT max(id) id FROM forecast.forecast_run WHERE status = 'succeeded')
            SELECT 'methods', p.demand_class_code, p.method, count(*) FROM forecast.series_plan p, latest
            WHERE p.forecast_run_id = latest.id GROUP BY 2, 3 ORDER BY 2, 3" | sed 's/^/         /'
          psql_as postgres "$db" -tA -F ' | ' -c "
            WITH latest AS (SELECT max(id) id FROM forecast.forecast_run WHERE status = 'succeeded')
            SELECT 'showcase-methods', s.category_code, p.demand_class_code, p.method, count(*) FROM forecast.series_plan p
            JOIN forecast.part_snapshot s ON s.part_id = p.part_id, latest
            WHERE p.forecast_run_id = latest.id AND p.part_id % 8 = 0 AND s.category_code IN
              ('BELTS','BEARINGS','SEALS','TINES','COULTERS','METERING','CHOPPER_BLADES','KNIVES','RASP_BARS','SHARES','DISCS')
            GROUP BY 2, 3, 4 ORDER BY 2, 3, 4" | sed 's/^/         /'
          psql_as postgres "$db" -tA -F ' | ' -c "
            WITH latest AS (SELECT max(id) id FROM forecast.forecast_run WHERE status = 'succeeded')
            SELECT 'cp4821-plan', h.code, p.method, p.demand_class_code, p.mean_weekly_demand, p.sigma, p.lead_time_weeks,
                   p.safety_stock_qty, p.reorder_point_qty, p.base_over_review, p.maintenance_over_cover
            FROM forecast.series_plan p JOIN forecast.part_snapshot s ON s.part_id = p.part_id AND s.oem_part_number = 'CP-4821'
            JOIN inventory.warehouse h ON h.id = p.warehouse_id, latest WHERE p.forecast_run_id = latest.id ORDER BY h.code" | sed 's/^/         /'
          psql_as postgres "$db" -tA -F ' | ' -c "
            WITH latest AS (SELECT max(id) id FROM forecast.forecast_run WHERE status = 'succeeded')
            SELECT 'cp4821-rec', r.kind, h.code, d.code, r.recommended_qty, r.available_qty, r.in_transit_qty, r.net_position_qty,
                   r.base_demand_qty, r.maintenance_demand_qty, r.safety_stock_qty, r.shortage_qty, r.status
            FROM forecast.recommendation r JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821'
            JOIN inventory.warehouse h ON h.id = r.warehouse_id LEFT JOIN inventory.warehouse d ON d.id = r.donor_warehouse_id, latest
            WHERE r.forecast_run_id = latest.id ORDER BY r.id" | sed 's/^/         /'
          psql_as postgres "$db" -tA -c "
            SELECT 'cp4821-stock ' || h.code || ' ' || to_jsonb(b)::text FROM inventory.stock_balance b
            JOIN catalog.part c ON c.id = b.part_id AND c.oem_part_number = 'CP-4821' JOIN inventory.warehouse h ON h.id = b.warehouse_id
            ORDER BY h.code" | sed 's/^/         /' || true
          psql_as postgres "$db" -tA -c "
            SELECT 'cp4821-demand ' || h.code || ' ' || string_agg(to_char(l.wk, 'IYYY-IW') || '=' || (l.sale_qty + l.repair_qty), ' ' ORDER BY l.wk)
            FROM inventory.warehouse h
            CROSS JOIN LATERAL (SELECT (date_trunc('week', current_date)::date - 7 * k) AS wk FROM generate_series(1, 16) k) g
            CROSS JOIN LATERAL (SELECT g.wk, x.* FROM inventory.demand_week_lines(h.id, g.wk) x) l
            JOIN catalog.part c ON c.id = l.part_id AND c.oem_part_number = 'CP-4821'
            GROUP BY h.code ORDER BY h.code" | sed 's/^/         /' || true
        fi
        if [[ "${STORY:-0}" == 1 ]]; then
          # The demo story's claims on this database (#558). The tests run at the real time (WebApplicationFactory does
          # not start under libfaketime) and set their host's clock to the database's date themselves.
          if env "SMARTSPARE_DEMO_STORY_API=$cs;Username=smartspare_api;Password=$API" \
                 "SMARTSPARE_DEMO_STORY_MIGRATOR=$cs;Username=smartspare_migrator;Password=$MIGRATOR" \
                 "SMARTSPARE_DEMO_STORY_PARTS=$PARTS" \
                 env --chdir="$STORY_DIR" dotnet SmartSpare.Host.IntegrationTests.dll "${STORY_FILTER[@]}" \
                 > /tmp/ss-demo-dates-story.log 2>&1; then
            echo "   story: $(grep -E 'Total: ' /tmp/ss-demo-dates-story.log | tail -1 | sed 's/^ *//')"
          else
            failures=$((failures + 1)); failed=story
            echo "   FAIL  $when: the demo story's claims at $PARTS parts"
            grep -vE '^\s*$' /tmp/ss-demo-dates-story.log | grep -vE '^\s+at ' | tail -40 | sed 's/^/         /' || true
          fi
        fi
      fi
    fi
    if [[ "$failed" == 0 ]]; then
      # The complete weeks before this one, as the training reads them; the same on every day of a week. Kept per date, so a
      # difference prints the hub, week, part and quantity lines that moved (R30).
      week="$(psql_as postgres "$db" -tA -c "SELECT to_char(current_date, 'IYYY-IW')")"
      psql_as postgres "$db" -tA -F ':' -c "
        SELECT w.id, g.wk, l.part_id, l.sale_qty + l.repair_qty
        FROM inventory.warehouse w
        CROSS JOIN LATERAL (SELECT (date_trunc('week', current_date)::date - 7 * k) AS wk FROM generate_series(1, 106) k) g
        CROSS JOIN LATERAL inventory.demand_week_lines(w.id, g.wk) l
        WHERE l.sale_qty + l.repair_qty <> 0
        ORDER BY w.id, g.wk, l.part_id" > "/tmp/ss-demo-weeks-$today.txt"
      print="$(md5sum < "/tmp/ss-demo-weeks-$today.txt" | cut -d' ' -f1)"
      if [[ -n "${week_print[$week]:-}" && "${week_print[$week]}" != "$print" ]]; then
        failures=$((failures + 1)); failed=weekday
        echo "   FAIL  $when (database date $today): the complete weeks the model trains on differ from ${week_date[$week]}, a day of the same week $week (R10, #528)"
        { diff "/tmp/ss-demo-weeks-${week_date[$week]}.txt" "/tmp/ss-demo-weeks-$today.txt" | head -20 | sed 's/^/         /'; } || true
      fi
      week_print[$week]="$print"; week_date[$week]="$today"
    fi
    if [[ "$failed" == 0 ]]; then
      echo "   PASS  $when (database date $today)"
    elif [[ "$failed" == pipeline || "$failed" == decisions || "$failed" == story || "$failed" == weekday ]]; then
      :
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
