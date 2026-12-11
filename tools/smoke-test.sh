#!/usr/bin/env bash
# =============================================================================
# Smoke test after a deploy workflow's new revision (STAGE_4_PLAN 8.7, #85), run by every deploy-<app>.yml:
#
#   tools/smoke-test.sh <resource-group> <app> <gateway-url>
#
# 1. Waits until the app's latest revision is provisioned and is the latest ready one.
# 2. Calls the gateway's /warmup, as a user would reach the app, until it answers 200 and, for a service, the service's own
#    entry in the answer is 200 (/warmup itself always answers 200 and lists each service's readiness). The apps scale to
#    zero, so the first calls may wait for a cold start; /warmup allows two calls a minute in total, so several deploys at
#    once see 429 and wait their turn.
# 3. Requires the revision's health state to be Healthy once the warm-up has started a replica.
# 4. For the gateway: tools/static-assets-check.sh (the web client's files compressed, fingerprinted ones immutable).
#
# Every wait is bounded (DEADLINE seconds in all, default 600); on failure the revision's state and the last answer are
# printed, so the workflow log shows which of the three failed.
# =============================================================================
set -euo pipefail

if [ $# -ne 3 ]; then
  echo "usage: $0 <resource-group> <app> <gateway-url>" >&2
  exit 2
fi
GROUP="$1"
APP="$2"
GATEWAY="${3%/}"
DEADLINE="${DEADLINE:-600}"
END=$((SECONDS + DEADLINE))

fail() {
  echo "== smoke test failed: $1" >&2
  az containerapp revision list --name "$APP" --resource-group "$GROUP" \
    --query "[].{revision:name, active:properties.active, provisioning:properties.provisioningState, health:properties.healthState, running:properties.runningState, replicas:properties.replicas}" \
    --output table >&2 || true
  exit 1
}
left() { [ "$SECONDS" -lt "$END" ]; }

# 1. The new revision is provisioned and ready.
while :; do
  latest="$(az containerapp show --name "$APP" --resource-group "$GROUP" --query properties.latestRevisionName --output tsv)"
  ready="$(az containerapp show --name "$APP" --resource-group "$GROUP" --query properties.latestReadyRevisionName --output tsv)"
  if [ -n "$latest" ] && [ "$latest" = "${ready:-}" ]; then
    echo "== $APP: revision $latest is ready"
    break
  fi
  left || fail "revision $latest did not become ready within ${DEADLINE}s (latest ready: ${ready:-none})"
  echo "   waiting for $latest (latest ready: ${ready:-none})"
  sleep 10
done

# 2. The warm-up through the gateway reaches the app.
body="$(mktemp)"
trap 'rm -f "$body"' EXIT
while :; do
  status="$(curl --silent --output "$body" --write-out '%{http_code}' --max-time 120 "$GATEWAY/warmup" || echo 000)"
  if [ "$status" = 200 ]; then
    if [ "$APP" = gateway ]; then
      service=200
    else
      service="$(jq -r --arg app "$APP" '.[] | select(.service == $app) | .status' "$body")"
    fi
    if [ "$service" = 200 ]; then
      echo "== warm-up: $(jq -c . "$body")"
      break
    fi
    echo "   warm-up answered, $APP not ready yet (${service:-missing})"
    pause=15
  elif [ "$status" = 429 ]; then
    echo "   warm-up rate-limited (two calls a minute in total); waiting"
    pause=$((20 + RANDOM % 20))
  else
    echo "   warm-up answered $status; retrying"
    pause=15
  fi
  left || fail "the warm-up did not reach $APP within ${DEADLINE}s (last: HTTP $status $(head -c 500 "$body"))"
  sleep "$pause"
done

# 3. The revision that answered reports healthy.
while :; do
  health="$(az containerapp revision show --name "$APP" --resource-group "$GROUP" --revision "$latest" \
    --query properties.healthState --output tsv)"
  if [ "$health" = Healthy ]; then
    echo "== $APP: revision $latest is Healthy"
    # 4. The gateway serves the web client's files compressed, fingerprinted ones immutable (#584, FRONTEND.md 9.4).
    if [ "$APP" = gateway ]; then
      bash "$(dirname "$0")/static-assets-check.sh" "$GATEWAY" || fail "the web client's static files (tools/static-assets-check.sh)"
    fi
    exit 0
  fi
  left || fail "revision $latest reports $health"
  echo "   revision $latest reports $health"
  sleep 10
done
