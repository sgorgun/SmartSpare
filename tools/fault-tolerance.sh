#!/usr/bin/env bash
# =============================================================================
# Fault-tolerance test against the deployed environment (README "Cloud (Azure)", maximum requirement 4 and the penalty
# "application fails after restart or deployment"; STAGE_8_PLAN 15.32 item 4a). Four scenarios, each timed and checked:
#
#   1. restart  the active revisions of the gateway and Inventory are restarted; the session signed in before and the
#               data must answer again.
#   2. liveness Reporting's liveness probe is pointed at a missing path; Container Apps must restart the container (its
#               restart count rises); the original configuration is restored.
#   3. broker   Forecasting is pointed at an unreachable broker (its readiness turns Degraded, it keeps serving), a forecast
#               run is started; after BROKER_OUTAGE seconds the broker is restored, and the run must succeed: the events
#               waited in the outbox and were delivered afterwards.
#   4. redeploy new revisions of Identity and the gateway; the session signed in before and the data must survive (key
#               ring in Blob Storage, data in PostgreSQL).
#
#   DEMO_USER_PASSWORD=... tools/fault-tolerance.sh <resource-group> <gateway-url> [scenario ...]
#
# Signs in as the inventory planner (ignas.zukauskas, who may start a forecast run); the password comes from the
# environment and is never printed. Prints a Markdown table of the results and exits 1 if any scenario failed. Each
# scenario restores what it changed, also when it fails. It disturbs the apps it touches for a few minutes: run it outside
# a review session.
# =============================================================================
# The wait checks are passed to wait_until by name and the undo commands run through eval, which shellcheck cannot follow.
# shellcheck disable=SC2329
set -euo pipefail

if [ $# -lt 2 ]; then
  echo "usage: DEMO_USER_PASSWORD=... $0 <resource-group> <gateway-url> [restart] [liveness] [broker] [redeploy]" >&2
  exit 2
fi
GROUP="$1"
URL="${2%/}"
shift 2
SCENARIOS=("$@")
[ ${#SCENARIOS[@]} -gt 0 ] || SCENARIOS=(restart liveness broker redeploy)
USER_NAME="${FT_USER:-ignas.zukauskas}"
BROKER_OUTAGE="${BROKER_OUTAGE:-180}"
[ -n "${DEMO_USER_PASSWORD:-}" ] || { echo "DEMO_USER_PASSWORD is not set" >&2; exit 2; }

work="$(mktemp -d)"
# Commands that undo a scenario's change; run at exit too, so an interrupted run never leaves an app broken.
UNDO=()
undo() {
  local command
  for command in "${UNDO[@]}"; do
    eval "$command" || echo "undo failed: $command" >&2
  done
  UNDO=()
}
trap 'undo; rm -rf "$work"' EXIT
jar="$work/cookies"
results="$work/results"
: > "$results"
failed=0

log() { echo "   $(date -u +%H:%M:%S) $*" >&2; }
record() { printf '| %s | %s | %s |\n' "$1" "$2" "$3" >> "$results"; [ "$2" = passed ] || failed=1; }

# get <path>: HTTP status of an authenticated GET with the session cookie.
get() { curl --silent --output "$work/body" --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' "$URL$1" || echo 000; }

sign_in() {
  local token login status
  rm -f "$jar"
  curl --silent --output /dev/null --cookie-jar "$jar" --max-time 120 "$URL/" || true
  token="$(curl --silent --cookie "$jar" --cookie-jar "$jar" --max-time 120 "$URL/bff/antiforgery" | jq -r .requestToken)"
  login="$(jq -n --arg u "$USER_NAME" --arg p "$DEMO_USER_PASSWORD" '{userName: $u, password: $p, rememberMe: false}')"
  status="$(curl --silent --output /dev/null --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' \
    -X POST -H "Content-Type: application/json" -H "X-XSRF-TOKEN: $token" --data "$login" "$URL/bff/login")"
  [ "$status" = 204 ] || { echo "sign-in failed with $status" >&2; exit 1; }
}

# signed_in: the session cookie still authenticates (GET /bff/me says so).
signed_in() { [ "$(get /bff/me)" = 200 ] && [ "$(jq -r .isAuthenticated "$work/body")" = true ]; }

# parts_total: the catalogue's total, as the Parts page reads it.
parts_total() { [ "$(get '/api/v1/inventory/parts?pageSize=1')" = 200 ] && jq -r .totalCount "$work/body"; }

# wait_until <seconds> <function>: calls the check every 5 s until it holds; sets TOOK to the seconds it took, or fails.
TOOK=0
wait_until() {
  local limit="$1" check="$2" start="$SECONDS"
  until "$check"; do
    [ $((SECONDS - start)) -lt "$limit" ] || return 1
    sleep 5
  done
  TOOK=$((SECONDS - start))
}

active_revision() { az containerapp show --name "$1" --resource-group "$GROUP" --query properties.latestReadyRevisionName --output tsv; }
restarts() {
  local count
  count="$(az containerapp replica list --name "$1" --resource-group "$GROUP" --query "sum([].properties.containers[].restartCount)" --output tsv)"
  echo "${count:-0}"
}
ready_revision() { [ "$(active_revision "$1")" = "$1--$2" ]; }
replica_names() { az containerapp replica list --name "$1" --resource-group "$GROUP" --query "sort([].name)" --output tsv | tr '\n' ' '; }
# only_active <app> <revision>: the revision is the only active one, so every request reaches it.
only_active() {
  [ "$(az containerapp revision list --name "$1" --resource-group "$GROUP" --query "[?properties.active].name" --output tsv)" = "$2" ]
}

# The checks the scenarios wait for; they read the scenario's BEFORE, RUN, APP and SUFFIX.
session_and_data_back() { signed_in && [ "$(parts_total)" = "$BEFORE" ]; }
replicas_replaced() { [ "$(replica_names gateway)" != "$GATEWAY_REPLICAS" ] && [ "$(replica_names inventory)" != "$INVENTORY_REPLICAS" ]; }
outage_in_effect() {
  local revision
  revision="$(active_revision "$APP")"
  { [ "$revision" != "$OLD_REVISION" ] && only_active "$APP" "$revision"; } || return 1
  local broker
  broker="$(az containerapp revision show --name "$APP" --resource-group "$GROUP" --revision "$revision" \
    --query "properties.template.containers[0].env[?name=='ConnectionStrings__messaging'].value" --output tsv)"
  [[ "$broker" == *broker.invalid* ]]
}
restarted() { [ "$(restarts "$APP")" -gt "$BEFORE" ]; }
run_succeeded() { [ "$(get "/api/v1/forecasting/runs/$RUN")" = 200 ] && [ "$(jq -r .status "$work/body")" = Succeeded ]; }
redeployed() { ready_revision identity "$SUFFIX" && ready_revision gateway "$SUFFIX"; }

scenario_restart() {
  log "restart: signing in, then restarting the gateway's and Inventory's revisions"
  sign_in
  BEFORE="$(parts_total)"   # also wakes the gateway and Inventory, so there are replicas to restart
  GATEWAY_REPLICAS="$(replica_names gateway)"
  INVENTORY_REPLICAS="$(replica_names inventory)"
  log "restart: replicas before: gateway $GATEWAY_REPLICAS/ inventory $INVENTORY_REPLICAS"
  for app in gateway inventory; do
    az containerapp revision restart --name "$app" --resource-group "$GROUP" --revision "$(active_revision "$app")" --output none
  done
  local replaced=0
  if wait_until 300 replicas_replaced; then
    replaced="$TOOK"
    log "restart: replicas after: gateway $(replica_names gateway)/ inventory $(replica_names inventory)"
  fi
  if [ "$replaced" = 0 ] && ! replicas_replaced; then
    record "1. Restart the gateway's and Inventory's revisions" failed "the replicas were not replaced within 300 s"
  elif wait_until 300 session_and_data_back; then
    record "1. Restart the gateway's and Inventory's revisions" passed "new replicas after ${replaced} s; the session signed in before and the data answered ${TOOK} s later (parts: $BEFORE)"
  else
    record "1. Restart the gateway's and Inventory's revisions" failed "session or data not back within 300 s"
  fi
}

scenario_liveness() {
  APP=reporting
  local original="$work/reporting.yaml" broken="$work/reporting-broken.yaml"
  log "liveness: pointing $APP's liveness probe at a missing path"
  az containerapp show --name "$APP" --resource-group "$GROUP" --output yaml > "$original"
  yq '(.properties.template.containers[0].probes[] | select(.type == "Liveness") | .httpGet.path) = "/health/missing"' "$original" > "$broken"
  UNDO+=("az containerapp update --name $APP --resource-group $GROUP --yaml $original --output none")
  az containerapp update --name "$APP" --resource-group "$GROUP" --yaml "$broken" --output none
  # The warm-up starts a replica of the new revision; its liveness probe then fails three times and Container Apps restarts it.
  curl --silent --output /dev/null --max-time 120 "$URL/warmup" || true
  BEFORE="$(restarts "$APP")"
  if wait_until 420 restarted; then
    record "2. Failing liveness probe (Reporting)" passed "Container Apps restarted the container after ${TOOK} s (restarts: $BEFORE → $(restarts "$APP"))"
  else
    record "2. Failing liveness probe (Reporting)" failed "no restart within 420 s"
  fi
  log "liveness: restoring $APP"
  undo
}

scenario_broker() {
  APP=forecasting
  local status token during
  OLD_REVISION="$(active_revision "$APP")"
  log "broker: pointing $APP at an unreachable broker"
  UNDO+=("az containerapp update --name $APP --resource-group $GROUP --set-env-vars ConnectionStrings__messaging=secretref:messaging --output none")
  az containerapp update --name "$APP" --resource-group "$GROUP" \
    --set-env-vars "ConnectionStrings__messaging=amqps://outage:outage@broker.invalid:5671/outage" --output none
  if ! wait_until 600 outage_in_effect; then
    undo
    record "3. Broker unreachable for $((BROKER_OUTAGE / 60)) minutes (Forecasting)" failed "the revision without a broker did not become the only active one"
    return
  fi
  log "broker: revision $(active_revision "$APP") without a broker is the only active one"
  sign_in
  token="$(curl --silent --cookie "$jar" --cookie-jar "$jar" --max-time 120 "$URL/bff/antiforgery" | jq -r .requestToken)"
  status="$(curl --silent --output "$work/body" --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' \
    -X POST -H "X-XSRF-TOKEN: $token" "$URL/api/v1/forecasting/runs")"
  if [ "$status" != 202 ] && [ "$status" != 200 ]; then
    undo
    record "3. Broker unreachable for $((BROKER_OUTAGE / 60)) minutes (Forecasting)" failed "the run could not be started ($status)"
    return
  fi
  RUN="$(jq -r .id "$work/body")"
  log "broker: run $RUN started; outage for ${BROKER_OUTAGE} s"
  sleep "$BROKER_OUTAGE"
  during="$( [ "$(get "/api/v1/forecasting/runs/$RUN")" = 200 ] && jq -r .status "$work/body" || echo unknown)"
  log "broker: run $RUN is $during; restoring the broker"
  undo
  if [ "$during" = Succeeded ]; then
    record "3. Broker unreachable for $((BROKER_OUTAGE / 60)) minutes (Forecasting)" failed "invalid: run $RUN finished during the outage, so it did not depend on the broker"
  elif wait_until 1200 run_succeeded; then
    record "3. Broker unreachable for $((BROKER_OUTAGE / 60)) minutes (Forecasting)" passed "run $during during the outage (its events waiting in the outbox), Succeeded ${TOOK} s after the broker returned"
  else
    record "3. Broker unreachable for $((BROKER_OUTAGE / 60)) minutes (Forecasting)" failed "run $RUN not Succeeded within 1200 s after the outage"
  fi
}

scenario_redeploy() {
  log "redeploy: signing in, then new revisions of Identity and the gateway"
  sign_in
  BEFORE="$(parts_total)"
  SUFFIX="ft$(date -u +%m%d%H%M)"
  for app in identity gateway; do
    az containerapp update --name "$app" --resource-group "$GROUP" --revision-suffix "$SUFFIX" --output none
  done
  if ! wait_until 600 redeployed; then
    record "4. Redeploy Identity and the gateway" failed "new revisions not ready within 600 s (latest ready: $(active_revision identity), $(active_revision gateway); expected suffix $SUFFIX)"
  elif ! wait_until 300 signed_in; then
    record "4. Redeploy Identity and the gateway" failed "the session signed in before no longer authenticates"
  elif [ "$(parts_total)" != "$BEFORE" ]; then
    record "4. Redeploy Identity and the gateway" failed "the data changed (parts: $BEFORE before, $(parts_total) after)"
  else
    record "4. Redeploy Identity and the gateway" passed "new revisions $(active_revision identity) and $(active_revision gateway) ready; the session signed in before still works and the data is unchanged (parts: $BEFORE)"
  fi
}

for scenario in "${SCENARIOS[@]}"; do
  case "$scenario" in
    restart) scenario_restart ;;
    liveness) scenario_liveness ;;
    broker) scenario_broker ;;
    redeploy) scenario_redeploy ;;
    *) echo "unknown scenario: $scenario" >&2; exit 2 ;;
  esac
done

echo "| Scenario | Result | Evidence |"
echo "|---|---|---|"
cat "$results"
exit "$failed"
