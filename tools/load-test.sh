#!/usr/bin/env bash
# =============================================================================
# Load test of the gateway's HTTP scale rule (ADR 0009 amendment 2, item 6; README "Cloud (Azure)"):
#
#   tools/load-test.sh <resource-group> <gateway-url> [seconds] [concurrency]
#
# Sends `concurrency` parallel streams of anonymous GET / (the sign-in page; no rate limit, no database) for `seconds`
# (default 180 s, 60 streams), while sampling the gateway's replica count every 10 s, and keeps sampling for 15 minutes after
# the load so the scale-in after the cool-down (300 s) shows too. The rule adds a replica per 10 concurrent requests, up to 3. Prints the samples, the
# load tool's summary, the highest replica count and the vCPU-seconds the replicas used (0.25 vCPU each), against the
# monthly free grant of 180,000 vCPU-seconds. Exits 1 when the gateway did not scale out beyond one replica.
# =============================================================================
set -euo pipefail

if [ $# -lt 2 ]; then
  echo "usage: $0 <resource-group> <gateway-url> [seconds] [concurrency]" >&2
  exit 2
fi
GROUP="$1"
URL="${2%/}/"
SECONDS_LOAD="${3:-180}"
CONCURRENCY="${4:-60}"
INTERVAL=10
COOLDOWN=900
command -v hey >/dev/null || { echo "missing: hey" >&2; exit 2; }

samples="$(mktemp)"
trap 'rm -f "$samples"' EXIT

sample() {
  local end=$((SECONDS + $1))
  while [ "$SECONDS" -lt "$end" ]; do
    count="$(az containerapp replica list --name gateway --resource-group "$GROUP" --query "length(@)" --output tsv 2>/dev/null || echo "?")"
    printf '%s %s %s\n' "$(date -u +%H:%M:%S)" "$2" "$count" | tee -a "$samples"
    sleep "$INTERVAL"
  done
}

echo "== warming the gateway (one request), then ${SECONDS_LOAD}s at $CONCURRENCY parallel streams"
curl --silent --output /dev/null --max-time 120 "$URL" || true
sample "$SECONDS_LOAD" load &
sampler=$!
hey -z "${SECONDS_LOAD}s" -c "$CONCURRENCY" "$URL"
wait "$sampler"
echo "== after the load (scale-in)"
sample "$COOLDOWN" idle

max="$(awk '$3 ~ /^[0-9]+$/ && $3 > m {m = $3} END {print m + 0}' "$samples")"
used="$(awk -v i="$INTERVAL" '$3 ~ /^[0-9]+$/ {s += $3 * 0.25 * i} END {printf "%.0f", s}' "$samples")"
echo "== highest replica count: $max"
echo "== replica vCPU-seconds during the test: about $used of the monthly free grant of 180000"
if [ "$max" -le 1 ]; then
  echo "== the gateway did not scale out" >&2
  exit 1
fi
