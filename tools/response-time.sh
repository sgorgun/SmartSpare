#!/usr/bin/env bash
# =============================================================================
# NFR01 with k6: response times under 50 concurrent users (docs/operations/LOAD_TEST.md, #308):
#
#   DEMO_USER_PASSWORD=... tools/response-time.sh <gateway-url> [min-parts]
#
# Runs tools/k6/response-time.js in the k6 container and writes response-time.json and .md to $OUTPUT (default
# TestResults/response-time). With RESOURCE_GROUP and POSTGRES_SERVER set (production) it first reads the database's CPU
# credits and refuses to start below MIN_CREDITS (default 100 of at most 288), and afterwards records credits, CPU,
# connections and storage of the test's time.
#
# It writes engine-hour readings and changes part weights, so it needs CONFIRM_WRITES=yes: in production only between the
# load of 20,000 SKUs and the rebuild, which removes them. k6 exits with 99 when a threshold fails. The password reaches the container as
# an environment variable and is never printed; the results hold only the figures the script names.
# STEADY shortens the measured phase of a rehearsal (default 10m). K6_NETWORK joins a container network.
# =============================================================================
set -euo pipefail

if [ $# -lt 1 ]; then
  echo "usage: DEMO_USER_PASSWORD=... CONFIRM_WRITES=yes $0 <gateway-url> [min-parts]" >&2
  exit 2
fi
URL="${1%/}"
MIN_PARTS="${2:-20000}"
IMAGE="grafana/k6:2.4.0"
[ -n "${DEMO_USER_PASSWORD:-}" ] || { echo "DEMO_USER_PASSWORD is not set" >&2; exit 2; }
[ "${CONFIRM_WRITES:-}" = yes ] || { echo "this test writes readings and part changes: set CONFIRM_WRITES=yes" >&2; exit 2; }

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUTPUT="${OUTPUT:-$ROOT/TestResults/response-time}"
mkdir -p "$OUTPUT"
# Docker on Windows needs the drive form of a path.
host_path() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else echo "$1"; fi; }

metric() { # metric <name> <aggregation> <start> <end>: the series of one database metric, one value a minute.
  az monitor metrics list --resource "$RESOURCE_ID" --metric "$1" --aggregation "$2" --interval PT1M --start-time "$3" --end-time "$4" \
    --query "value[0].timeseries[0].data[].$(tr '[:upper:]' '[:lower:]' <<< "$2")" --output tsv | tr -d '\r' | grep -E '^[0-9.]+$' || true
}

azure=""
if [ -n "${RESOURCE_GROUP:-}" ] && [ -n "${POSTGRES_SERVER:-}" ]; then
  azure=yes
  RESOURCE_ID="$(az postgres flexible-server show --resource-group "$RESOURCE_GROUP" --name "$POSTGRES_SERVER" --query id --output tsv | tr -d '\r')"
  now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  credits="$(metric cpu_credits_remaining Average "$(date -u -d '-20 minutes' +%Y-%m-%dT%H:%M:%SZ)" "$now" | tail -1)"
  echo "== CPU credits of $POSTGRES_SERVER before the test: ${credits:-unknown} (at least ${MIN_CREDITS:-100} needed)"
  awk -v c="${credits:-0}" -v m="${MIN_CREDITS:-100}" 'BEGIN {exit !(c >= m)}' \
    || { echo "== too few CPU credits, or unknown: wait and start again" >&2; exit 3; }
fi

start="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
status=0
# MSYS_NO_PATHCONV: Git Bash must not rewrite the container's paths.
export DEMO_USER_PASSWORD
MSYS_NO_PATHCONV=1 docker run --rm --user "$(id -u):$(id -g)" ${K6_NETWORK:+--network "$K6_NETWORK"} \
  --add-host host.docker.internal:host-gateway \
  -e DEMO_USER_PASSWORD -e TARGET_URL="$URL" -e MIN_PARTS="$MIN_PARTS" -e STEADY="${STEADY:-10m}" \
  -e K6_INSECURE_SKIP_TLS_VERIFY="${INSECURE:-false}" -e K6_NO_USAGE_REPORT=true \
  -v "$(host_path "$ROOT/tools/k6")":/scripts:ro -v "$(host_path "$OUTPUT")":/results \
  "$IMAGE" run --quiet /scripts/response-time.js || status=$?
end="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

{
  echo
  echo "Started $start, ended $end (UTC). Target: at least $MIN_PARTS parts. k6 exit status: $status."
  if [ -n "$azure" ]; then
    # The credit metric arrives in five-minute batches.
    sleep "${METRICS_DELAY:-360}"
    peak() { metric "$1" Maximum "$start" "$end" | sort -g | tail -1; }
    echo
    echo "| Database during the test | Value |"
    echo "|---|---:|"
    echo "| CPU credits before | $credits |"
    echo "| CPU credits, lowest | $(metric cpu_credits_remaining Average "$start" "$end" | sort -g | head -1) |"
    echo "| CPU, highest % | $(peak cpu_percent) |"
    echo "| Connections, highest | $(peak active_connections) |"
    echo "| Storage, highest % | $(peak storage_percent) |"
  fi
} | tee "$OUTPUT/environment.md"
exit "$status"
